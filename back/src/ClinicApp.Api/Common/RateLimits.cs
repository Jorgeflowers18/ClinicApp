using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace ClinicApp.Api.Common;

/// <summary>
/// Límites de peticiones por IP para los endpoints que se pueden atacar por fuerza bruta
/// (inicio de sesión, recuperación de contraseña, solicitudes de acceso). Al superarlo: 429.
/// La IP real del cliente llega de nginx gracias a UseForwardedHeaders.
/// </summary>
public static class RateLimits
{
    public const string Auth = "auth";

    /// <summary>Lecturas públicas sin sesión (logo de la pantalla de inicio de sesión): más holgado.</summary>
    public const string Public = "public";

    /// <summary>Envío de prueba de la mensajería (<c>POST /messaging/test</c>): 5 por minuto por cuenta.</summary>
    public const string MessagingTest = "messaging-test";

    /// <summary>
    /// Intentos por minuto de los endpoints de <see cref="Auth"/>: 20, o <c>RateLimits:AuthPerMinute</c>. Solo las
    /// pruebas E2E lo suben (la suite inicia sesión desde la pantalla decenas de veces por minuto).
    /// </summary>
    public static IServiceCollection AddClinicRateLimits(this IServiceCollection services, IConfiguration configuration)
    {
        var authPerMinute = configuration.GetValue("RateLimits:AuthPerMinute", 20);
        // Envíos de prueba por minuto por cuenta: 5, o RateLimits:MessagingTestPerMinute (solo las pruebas lo suben).
        var messagingTestPerMinute = configuration.GetValue("RateLimits:MessagingTestPerMinute", 5);
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            // 20 intentos por minuto por IP y por endpoint. Es holgado porque todo el personal de la clínica
            // sale a internet con la misma IP pública. Por endpoint: equivocarse al iniciar sesión no bloquea
            // la recuperación de contraseña.
            options.AddPolicy(Auth, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: $"{context.Connection.RemoteIpAddress}|{context.Request.Path}",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = authPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            // 120 por minuto por IP: cada carga de la pantalla de inicio de sesión pide el logo.
            options.AddPolicy(Public, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: $"{context.Connection.RemoteIpAddress}|{context.Request.Path}",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            // Cada prueba envía un correo o un WhatsApp real (que se cobra): 5 por minuto por cuenta.
            options.AddPolicy(MessagingTest, context => RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = messagingTestPerMinute,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                }));

            // Avisa cuántos segundos esperar. El cuerpo ProblemDetails lo pone UseStatusCodePages.
            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)retryAfter.TotalSeconds).ToString();
                }
                return ValueTask.CompletedTask;
            };
        });
    }
}
