using Microsoft.AspNetCore.DataProtection;
using ClinicApp.Api.Common;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.ClinicalHistory;
using ClinicApp.Api.Modules.Finance;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Modules.Inventory;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Messaging.Channels;
using ClinicApp.Api.Modules.Platform;
using ClinicApp.Api.Modules.Reports;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;

// PL-01 § 4.1: `platform-admin …` es un comando del servidor (crear la primera cuenta de plataforma y sus enlaces). Sus
// argumentos no son configuración, y el comando no escribe en el log: el enlace sale solo por la terminal.
var isPlatformCommand = PlatformCommands.IsCommand(args);
var builder = WebApplication.CreateBuilder(isPlatformCommand ? [] : args);
if (isPlatformCommand) builder.Logging.ClearProviders();

// ───────────────────────── 1. SERVICIOS ─────────────────────────

// Base de datos: la cadena de conexión sale de appsettings.Development.json en desarrollo
// y de la variable de entorno ConnectionStrings__Default en producción.
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("Falta la cadena de conexión 'ConnectionStrings:Default'.");

// MC-01: la clínica de cada petición sale del token (claim institution_id). El AppDbContext la usa para que cada
// clínica vea solo lo suyo (Common/Tenancy).
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<TenantContext>();

builder.Services.AddDbContext<AppDbContext>((services, options) =>
    options
        .UseNpgsql(connectionString)
        .UseSnakeCaseNamingConvention() // Treatments → treatments, DurationMinutes → duration_minutes
        .AddInterceptors(services.GetRequiredService<MessagingCommitInterceptor>()));

builder.Services
    .AddControllers(options =>
    {
        // Los errores de validación usan los nombres del JSON ("name", no "Name"),
        // que son los nombres de los campos en los formularios del frontend.
        options.ModelMetadataDetailsProviders.Add(new SystemTextJsonValidationMetadataProvider());
        // MC-03 D6: carga "sus pacientes" antes de cada petición de una sesión con la historia limitada.
        options.Filters.Add<ClinicalHistoryAccessFilter>();
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Respuesta 400 cuando falla la validación: ValidationProblemDetails con el título en español.
        // El frontend (shared/lib/http.ts) muestra el título y marca cada campo de "errors".
        options.InvalidModelStateResponseFactory = context =>
            new BadRequestObjectResult(new ValidationProblemDetails(context.ModelState)
            {
                Title = Validation.Title,
                Status = StatusCodes.Status400BadRequest,
            });
    });

// Todas las respuestas de error en formato ProblemDetails, con títulos en español
// y sin detalles internos en producción (ver Common/ProblemDetailsSetup.cs).
builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = ProblemDetailsSetup.Customize);

// CORS: el navegador solo deja que el frontend (otro origen: localhost:5173) llame a la API
// si la API lo autoriza explícitamente. Los orígenes permitidos se leen de la configuración.
const string FrontendCorsPolicy = "Frontend";
// La plataforma (PL-01, PLATFORM_URL) es otro origen y se suma sola.
var platformOptions = PlatformOptions.Load(builder.Configuration, builder.Environment.IsDevelopment());
builder.Services.AddSingleton(platformOptions);
builder.Services.AddScoped<SurfaceContext>();
builder.Services.AddScoped<SecondFactorService>();
var allowedOrigins = (builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .Concat(platformOptions.Origin is { } platformOrigin ? [platformOrigin] : [])
    .Where(origin => !string.IsNullOrWhiteSpace(origin)).Distinct().ToArray();

builder.Services.AddCors(options =>
    options.AddPolicy(FrontendCorsPolicy, policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()
            .AllowCredentials())); // deja que el navegador mande y guarde la cookie de refresh

// Autenticación con JWT. La configuración (clave de firma, vida de los tokens) está en la sección "Auth".
var authOptions = AuthOptions.Load(builder.Configuration);
builder.Services.AddSingleton(authOptions);
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // conserva los nombres cortos: "sub", "role", "name"
        options.TokenValidationParameters = new()
        {
            ValidIssuer = authOptions.Issuer,
            ValidAudience = authOptions.Audience,
            IssuerSigningKey = authOptions.GetSigningKey(),
            NameClaimType = AuthClaims.Name,
            RoleClaimType = AuthClaims.Role,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
        // MC-01 D11: un token sin clínica (emitido antes de la multi-clínica) no vale: 401, y el frontend renueva la
        // sesión, que sí sabe su clínica. La excepción es la sesión de plataforma (PL-01), que no tiene clínica.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                if (TenantContext.FromClaims(context.Principal) is null && context.Principal?.IsPlatformSession() != true)
                {
                    context.Fail("El token no trae la clínica de la sesión.");
                }
                return Task.CompletedTask;
            },
        };
    });

// Por defecto TODOS los endpoints piden sesión. Los públicos lo dicen con [AllowAnonymous].
// Cada endpoint indica además qué módulo pide ([RequireModule], ADM-03) o que basta con la sesión
// ([AnyAuthenticated]). Las restricciones finas por rol base siguen con [Authorize(Roles = …)] de método.
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddModuleAuthorization();

builder.Services.AddClinicRateLimits(builder.Configuration);

// "Hoy" y conversión de horas en la zona horaria de la clínica de la sesión (MC-01 D5: institutions.time_zone;
// sin clínica, Clinic:DefaultTimeZone). TimeProvider permite que las pruebas simulen otra fecha.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<InstitutionTimeZones>();
builder.Services.AddScoped<ClinicClock>();

// Inventario: la única pieza que cambia el stock (entradas, salidas FEFO).
// Scoped = una por petición, igual que el AppDbContext que usa.
builder.Services.AddScoped<StockService>();

// Agenda: candados y choques de horario. Crear, reprogramar o cancelar una cita deja su aviso pendiente.
builder.Services.AddScoped<AvailabilityService>();
builder.Services.AddScoped<IAppointmentEvents, AppointmentMessages>();

// Servicio de mensajería (docs/estructura-base.md § 13): una sola cola para todos los mensajes. Desde MC-04 el correo
// y el WhatsApp de los pacientes son de cada clínica (en la base, con los secretos cifrados): los canales envían con
// los datos de la clínica de cada mensaje. El servidor solo tiene el correo de la plataforma (Messaging:Email:*) y el
// modo "log" de desarrollo (D10), en el que ningún mensaje sale de verdad. La tarea en segundo plano envía las
// pendientes, crea los recordatorios y sincroniza las plantillas de WhatsApp una vez al día, clínica por clínica.
var messagingSettings = new MessagingSettings(builder.Configuration);
messagingSettings.Validate();
builder.Services.AddSingleton(messagingSettings);
if (messagingSettings.Email.Provider == EmailSettings.Log) builder.Services.AddSingleton<IMessageChannel, LogEmailChannel>();
else builder.Services.AddSingleton<IMessageChannel, EmailChannel>();
if (messagingSettings.WhatsApp.IsLog) builder.Services.AddSingleton<IMessageChannel, LogWhatsAppChannel>();
else builder.Services.AddSingleton<IMessageChannel, WhatsAppChannel>();

// MC-04 D8: las llaves que cifran los secretos de cada clínica. En producción, en una carpeta del servidor incluida en
// los respaldos (DataProtection:KeysPath). Si se pierden, hay que volver a cargar los secretos.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("ClinicApp");
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}
builder.Services.AddSingleton<SecretProtector>();
builder.Services.AddScoped<ChannelSettingsProvider>();
// API Cloud de Meta: tiempo máximo 15 s por petición (MSG-03).
builder.Services.AddHttpClient(WhatsAppClient.HttpClientName, client =>
{
    client.BaseAddress = new Uri(messagingSettings.WhatsApp.GraphUrl);
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.AddSingleton<WhatsAppClient>();
builder.Services.AddScoped<WhatsAppTemplateSync>();
builder.Services.AddScoped<WhatsAppWebhookHandler>();
builder.Services.AddScoped<MessagingService>();
builder.Services.AddScoped<IMessagingService>(services => services.GetRequiredService<MessagingService>());
builder.Services.AddSingleton<MessageDispatcher>();
builder.Services.AddSingleton<MessagingCommitInterceptor>();
builder.Services.AddHostedService(services => services.GetRequiredService<MessageDispatcher>());

// Finanzas: totales de la cartera calculados en la base.
builder.Services.AddScoped<FinanceCalculator>();

// Reportes: consultas agrupadas en la base.
builder.Services.AddScoped<ReportQueries>();

// Historia clínica: archivos en disco (Attachments:RootPath), nombres del catálogo para mostrar e imprimir,
// y la tarea que borra los adjuntos nunca guardados (y el protocolo de conservación, apagado por defecto).
builder.Services.AddSingleton<AttachmentStorage>();
builder.Services.AddScoped<ReferenceResolver>();
builder.Services.AddScoped<ClinicalHistoryLoader>();
builder.Services.AddSingleton<AttachmentCleanupService>();
builder.Services.AddHostedService(services => services.GetRequiredService<AttachmentCleanupService>());

// En producción la API está detrás de nginx, que atiende el HTTPS y le pasa la petición por HTTP.
// nginx avisa en encabezados cuál era el esquema original (https) y la IP del cliente.
// Solo se confía en esos encabezados si vienen de la misma máquina (127.0.0.1), que es donde está nginx, o de las
// redes de ForwardedHeaders:KnownNetworks. En Docker hacen falta: nginx (en el servidor) llega a la API por el
// puerto publicado y la API ve como origen la puerta de enlace de la red de Docker, no 127.0.0.1. Sin esto, todos
// los usuarios tendrían la misma IP (compartirían el límite de intentos de inicio de sesión).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var network in builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() ?? [])
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

// Chequeo de salud: GET /api/health responde "Healthy" (200) si la API llega a la base,
// o "Unhealthy" (503) si no.
builder.Services.AddHealthChecks().AddDbContextCheck<AppDbContext>("database");

// Descripción OpenAPI de todos los endpoints (/openapi/v1.json).
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
    options.AddSchemaTransformer<NumericSchemaTransformer>(); // números solo como números (no "integer | string")
});

var app = builder.Build();

if (isPlatformCommand)
{
    Environment.ExitCode = await PlatformCommands.RunAsync(app.Services, args, Console.Out);
    return;
}

// Una zona horaria por defecto mal escrita detiene la API de inmediato.
ClinicClock.Find(app.Services.GetRequiredService<InstitutionTimeZones>().Default);

// ───────────────────────── 2. PIPELINE ─────────────────────────
// El orden importa: cada petición pasa por estas piezas de arriba abajo.

app.UseForwardedHeaders();      // primero, para que todo lo demás vea el esquema y la IP reales
app.UseExceptionHandler();      // atrapa cualquier excepción y responde 500 en formato ProblemDetails
app.UseStatusCodePages();       // da cuerpo ProblemDetails a los errores vacíos (ruta inexistente, 405...)

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous(); // página para probar los endpoints: http://localhost:5000/scalar
}

// Sin UseHttpsRedirection: en producción nginx redirige http → https y en desarrollo se usa http.

app.UseCors(FrontendCorsPolicy);

app.UseRateLimiter();
app.UseAuthentication();   // lee el JWT del encabezado Authorization y arma el usuario (User)
app.UseMiddleware<PlatformBoundaryMiddleware>(); // PL-01: la plataforma responde 404 fuera de su superficie; su sesión, 403 en las clínicas
app.UseAuthorization();    // decide si ese usuario puede usar el endpoint: 401 sin sesión, 403 sin el rol

app.MapHealthChecks("/api/health").AllowAnonymous();
app.MapControllers();

// Primero las clínicas (MC-01), después las cuentas con sus fichas y por último los catálogos de desarrollo.
await app.SeedInstitutionAsync();
await app.SeedUsersAsync();
await app.SeedCatalogsAsync();
await app.ImportChannelSettingsAsync(); // MC-04 D7: el WhatsApp del .env, una sola vez, a la clínica existente

app.Run();

/// <summary>Visible para el proyecto de pruebas (WebApplicationFactory&lt;Program&gt;).</summary>
public partial class Program;
