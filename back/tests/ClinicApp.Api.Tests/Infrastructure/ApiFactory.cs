using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>
/// Levanta la API completa en memoria contra una base de PostgreSQL <b>solo para pruebas</b>
/// (<c>clinicapp_test</c>, en el mismo contenedor de desarrollo). Al empezar la borra y la vuelve a crear
/// con todas las migraciones, así cada ejecución parte de cero y nunca toca la base de desarrollo.
///
/// La cadena de conexión se puede cambiar con la variable de entorno <c>CLINICAPP_TEST_DB</c>.
/// </summary>
public class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string DefaultConnection =
        "Host=localhost;Port=5433;Database=clinicapp_test;Username=clinicapp;Password=clinicapp_dev;Include Error Detail=true";

    public static string ConnectionString =>
        Environment.GetEnvironmentVariable("CLINICAPP_TEST_DB") is { Length: > 0 } value ? value : DefaultConnection;

    /// <summary>Carpeta temporal para los adjuntos de las pruebas (se borra al terminar).</summary>
    public string AttachmentsRoot { get; } = Path.Combine(Path.GetTempPath(), "clinicapp-tests", Guid.NewGuid().ToString("N"));

    /// <summary>El canal de correo de las pruebas: lo enviado y las fallas a pedido.</summary>
    public FakeMessageChannel Messages { get; } = new();

    /// <summary>La API de Meta de las pruebas (MSG-03): el canal de WhatsApp es el real, contra este manejador.</summary>
    public FakeMetaHandler Meta { get; } = new();

    public const string WhatsAppAppSecret = "test-app-secret";
    public const string WhatsAppVerifyToken = "test-verify-token";

    private readonly Dictionary<string, string> _tokens = [];
    private readonly SemaphoreSlim _loginLock = new(1, 1);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Development: crea las cuentas de prueba (admin@clinica.com, recepcion@clinica.com, medico@clinica.com)
        // y usa la clave de firma de appsettings.Development.json.
        builder.UseEnvironment("Development");

        // UseSetting (y no ConfigureAppConfiguration): Program.cs lee la cadena de conexión antes de
        // construir la app, y solo estos valores ya están disponibles en ese momento.
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Attachments:RootPath", AttachmentsRoot);
        // Mensajería con correo y WhatsApp encendidos, pero el despachador no corre solo: cada prueba llama a
        // RunOnceAsync cuando lo necesita. El correo se cambia por un canal en memoria (FakeMessageChannel); WhatsApp
        // es el canal real (cloud) contra una API de Meta en memoria (FakeMetaHandler).
        builder.UseSetting("Messaging:Email:Provider", "log");
        builder.UseSetting("Messaging:WhatsApp:Provider", "cloud");
        builder.UseSetting("Messaging:WhatsApp:ApiVersion", "v23.0");
        builder.UseSetting("Messaging:WhatsApp:PhoneNumberId", "111");
        builder.UseSetting("Messaging:WhatsApp:BusinessAccountId", "222");
        builder.UseSetting("Messaging:WhatsApp:AccessToken", "test-token");
        builder.UseSetting("Messaging:WhatsApp:AppSecret", WhatsAppAppSecret);
        builder.UseSetting("Messaging:WhatsApp:VerifyToken", WhatsAppVerifyToken);
        builder.UseSetting("Messaging:RunDispatcher", "false");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IMessageChannel>();
            services.AddSingleton<IMessageChannel>(Messages);
            services.AddSingleton<IMessageChannel, WhatsAppChannel>();
            // Sin rotar el manejador: es el mismo durante toda la ejecución.
            services.AddHttpClient(WhatsAppClient.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => Meta)
                .SetHandlerLifetime(Timeout.InfiniteTimeSpan);
        });
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        // Las pruebas inician sesión decenas de veces por minuto desde la misma IP: sin esto chocarían con el
        // límite de 20 intentos por minuto (RateLimits.Auth) y fallarían con 429 según el orden de ejecución.
        builder.UseSetting("RateLimits:AuthPerMinute", "1000");
        builder.UseSetting("RateLimits:MessagingTestPerMinute", "1000");
    }

    public async Task InitializeAsync()
    {
        // La base se prepara antes de arrancar la API, porque al arrancar se crean las cuentas de prueba.
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(ConnectionString)
            .UseSnakeCaseNamingConvention()
            .Options;

        await using var db = new AppDbContext(options);
        await db.Database.EnsureDeletedAsync();
        await db.Database.MigrateAsync();

        _ = Server; // arranca la API

        // PL-00: la base recién migrada no tiene clínicas. Al arrancar en Development, InstitutionSeeder crea la de las
        // pruebas ("ClinicApp Odontología", demo) con InstitutionProvisioning, con ids nuevos en cada corrida.
        await using var seeded = new AppDbContext(options);
        ClinicId = await seeded.Institutions.Where(institution => institution.Slug == InstitutionSeeder.DevelopmentSlug)
            .Select(institution => institution.Id).SingleAsync();
        RoleIds = await seeded.AccessRoles.IgnoreQueryFilters()
            .Where(role => role.InstitutionId == ClinicId && role.Builtin != null)
            .ToDictionaryAsync(role => role.Builtin!, role => role.Id);
        var templates = await seeded.MessageTemplates.IgnoreQueryFilters()
            .Where(template => template.InstitutionId == ClinicId)
            .ToDictionaryAsync(template => (template.Type, template.Channel), template => template.Id);
        TemplateIds = MessageTemplateSeed.Templates.ToDictionary(seed => seed.Id, seed => templates[(seed.Type, seed.Channel)]);
    }

    /// <summary>La clínica de las pruebas (<c>demo</c>): la primera, donde están las cuentas de prueba.</summary>
    public static Guid ClinicId { get; private set; }

    private static Dictionary<string, Guid> RoleIds { get; set; } = [];
    private static Dictionary<Guid, Guid> TemplateIds { get; set; } = [];

    /// <summary>El id del rol de sistema (<c>Roles.Admin</c>, …) en la clínica de las pruebas.</summary>
    public static Guid RoleId(string builtin) => RoleIds[builtin];

    /// <summary>
    /// El id, en la clínica de las pruebas, de la plantilla de la semilla (<see cref="MessageTemplateSeed"/>): cada clínica
    /// tiene su copia con ids propios (PL-00).
    /// </summary>
    public static Guid TemplateId(Guid seedId) => TemplateIds[seedId];

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        if (Directory.Exists(AttachmentsRoot)) Directory.Delete(AttachmentsRoot, recursive: true);
    }

    /// <summary>El reloj de la primera clínica (MC-01: ClinicClock es por petición; las dos clínicas de prueba están en Guayaquil).</summary>
    public Common.ClinicClock Clock => Common.ClinicClock.For(Common.ClinicClock.DefaultTimeZone, Services.GetRequiredService<TimeProvider>());

    /// <summary>Cliente sin sesión.</summary>
    public HttpClient Anonymous() => CreateClient();

    /// <summary>Cliente con la sesión del rol pedido ("admin", "recepcion" o "medico").</summary>
    public async Task<HttpClient> As(string role)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(role));
        return client;
    }

    /// <summary>
    /// Inicia sesión una sola vez por rol y reutiliza el token (dura 15 minutos), para no chocar con el
    /// límite de intentos de login por minuto.
    /// </summary>
    private async Task<string> TokenAsync(string role)
    {
        await _loginLock.WaitAsync();
        try
        {
            if (_tokens.TryGetValue(role, out var cached)) return cached;

            using var client = CreateClient();
            var response = await client.PostAsJsonAsync("/api/auth/login", new { email = $"{role}@clinica.com", password = $"{role}123" });
            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadFromJsonAsync<LoginBody>();
            // MC-01: medico@clinica.com trabaja en dos clínicas; las pruebas entran a la primera.
            if (body!.RequiresInstitution)
            {
                response = await client.PostAsJsonAsync("/api/auth/select-institution",
                    new { institutionId = ApiFactory.ClinicId, selectionToken = body.SelectionToken });
                response.EnsureSuccessStatusCode();
                body = await response.Content.ReadFromJsonAsync<LoginBody>();
            }
            return _tokens[role] = body!.AccessToken!;
        }
        finally
        {
            _loginLock.Release();
        }
    }

    /// <summary>
    /// Contexto de base de datos para preparar o revisar datos directamente, en la primera clínica (MC-01) o en la
    /// pedida.
    /// </summary>
    public AsyncServiceScopeDb Db(Guid? institutionId = null) => new(Services.CreateAsyncScope(), institutionId ?? ApiFactory.ClinicId);

    private sealed record LoginBody(string? AccessToken, bool RequiresInstitution, string? SelectionToken);
}

/// <summary>Un AppDbContext con su scope y su clínica: <c>await using var scope = factory.Db();</c>.</summary>
public sealed class AsyncServiceScopeDb : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;

    public AsyncServiceScopeDb(AsyncServiceScope scope, Guid institutionId)
    {
        _scope = scope;
        scope.ServiceProvider.GetRequiredService<TenantContext>().Use(institutionId);
        Context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }

    public AppDbContext Context { get; }

    public IServiceProvider Services => _scope.ServiceProvider;

    public ValueTask DisposeAsync() => _scope.DisposeAsync();
}

/// <summary>Todas las pruebas de integración comparten la misma API y la misma base.</summary>
[CollectionDefinition(Name)]
public class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
