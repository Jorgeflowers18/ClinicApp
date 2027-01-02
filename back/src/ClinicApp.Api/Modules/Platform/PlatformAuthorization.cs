using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>El claim que distingue una sesión de plataforma (PL-01 § 3). No lleva clínica, rol, módulos ni sedes.</summary>
public static class PlatformClaims
{
    public const string Platform = "platform";

    public static bool IsPlatformSession(this ClaimsPrincipal user) => user.HasClaim(Platform, "1");
}

/// <summary>
/// Endpoint de la plataforma: exige una sesión de plataforma que llegue por la superficie <c>plataforma</c>, con
/// <c>Platform:Enabled</c>. Si falta cualquiera, <see cref="PlatformBoundaryMiddleware"/> responde <b>404</b> (no 403 ni
/// 401), para no revelar que la ruta existe.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class RequirePlatformAttribute : AuthorizeAttribute;

/// <summary>
/// Endpoint de sesión que también usa una cuenta de plataforma ("Mi perfil", <c>/auth/me</c>). Sin esta marca, una
/// sesión de plataforma recibe 403 en cualquier endpoint que no sea de la plataforma.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowPlatformSessionAttribute : Attribute;

/// <summary>
/// La frontera entre la plataforma y las clínicas (PL-01 § 2 y § 3). Va después de <c>UseAuthentication</c> y antes
/// de <c>UseAuthorization</c>:
/// <list type="bullet">
/// <item>un endpoint <see cref="RequirePlatformAttribute"/> responde 404 sin sesión de plataforma, por otra superficie o
/// con la plataforma apagada;</item>
/// <item>una sesión de plataforma recibe 403 en cualquier otro endpoint con sesión, salvo los
/// <see cref="AllowPlatformSessionAttribute"/>: no tiene clínica ni módulos.</item>
/// </list>
/// </summary>
public sealed class PlatformBoundaryMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, PlatformOptions options, SurfaceContext surface, Data.AppDbContext db)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null)
        {
            await next(context);
            return;
        }

        var isPlatformSession = context.User.Identity?.IsAuthenticated == true && context.User.IsPlatformSession();
        if (endpoint.Metadata.GetMetadata<RequirePlatformAttribute>() is not null)
        {
            // Además del token, la cuenta tiene que seguir activa en la plataforma: el token de una cuenta recién
            // desactivada vale hasta 15 minutos, y aquí no debe servir ni uno.
            if (!options.Enabled || !surface.IsPlatform || !isPlatformSession
                || Modules.Auth.AuthClaims.GetUserId(context.User) is not { } userId
                || !await PlatformAccounts.IsActiveAdminAsync(db, userId, context.RequestAborted))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }
        }
        else if (isPlatformSession
            && endpoint.Metadata.GetMetadata<AllowPlatformSessionAttribute>() is null
            && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        await next(context);
    }
}
