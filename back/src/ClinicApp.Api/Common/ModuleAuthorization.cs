using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace ClinicApp.Api.Common;

/// <summary>
/// Pide uno o varios módulos (<see cref="AccessModules"/>): basta con tener <b>uno</b> de ellos. Los módulos de la
/// cuenta viajan en el claim <c>modules</c> del token. Se combina con los <c>[Authorize(Roles = …)]</c> de método,
/// que siguen pidiendo además el rol base para las restricciones finas (por ejemplo, borrar pacientes).
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequireModuleAttribute(params string[] modules)
    : AuthorizeAttribute(ModuleAuthorization.PolicyPrefix + string.Join(',', modules))
{
    public IReadOnlyList<string> Modules { get; } = modules;
}

/// <summary>
/// Marca explícita: el endpoint es para cualquier sesión, sin módulo (catálogos de apoyo, "Mi perfil", alertas).
/// La prueba de cobertura exige que cada endpoint tenga <see cref="RequireModuleAttribute"/>, esta marca o
/// <c>[AllowAnonymous]</c>, para que ninguno quede sin decidir.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AnyAuthenticatedAttribute : AuthorizeAttribute;

/// <summary>Requisito "tener al menos uno de estos módulos".</summary>
public sealed class ModuleRequirement(IReadOnlyList<string> modules) : IAuthorizationRequirement
{
    public IReadOnlyList<string> Modules { get; } = modules;
}

public static class ModuleAuthorization
{
    public const string PolicyPrefix = "module:";

    /// <summary>Claim con los módulos de la cuenta, separados por espacios (como el <c>scope</c> de OAuth).</summary>
    public const string Claim = "modules";

    /// <summary>
    /// Los módulos del token. Un token emitido antes de ADM-03 no trae el claim: se usan los del rol base, que es lo
    /// que permitía entonces (dura como máximo 15 minutos). Un claim vacío es una cuenta sin módulos.
    /// </summary>
    public static IReadOnlySet<string> ModulesOf(System.Security.Claims.ClaimsPrincipal user)
    {
        var claim = user.FindFirst(Claim);
        if (claim is not null) return claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet();

        var role = user.FindFirst(AuthClaims.Role)?.Value;
        return role is not null && AccessModules.BuiltinGrants.TryGetValue(role, out var grants) ? grants.ToHashSet() : new HashSet<string>();
    }

    public static IServiceCollection AddModuleAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationPolicyProvider, ModulePolicyProvider>();
        services.AddSingleton<IAuthorizationHandler, ModuleHandler>();
        return services;
    }
}

/// <summary>Arma la política "module:a,b" al vuelo; las demás políticas siguen por el proveedor normal.</summary>
public sealed class ModulePolicyProvider(IOptions<AuthorizationOptions> options) : IAuthorizationPolicyProvider
{
    private readonly DefaultAuthorizationPolicyProvider _fallback = new(options);

    public Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (!policyName.StartsWith(ModuleAuthorization.PolicyPrefix, StringComparison.Ordinal)) return _fallback.GetPolicyAsync(policyName);

        var modules = policyName[ModuleAuthorization.PolicyPrefix.Length..].Split(',', StringSplitOptions.RemoveEmptyEntries);
        var unknown = modules.Where(module => !AccessModules.Ids.Contains(module)).ToList();
        if (modules.Length == 0 || unknown.Count > 0)
        {
            throw new InvalidOperationException($"[RequireModule] con un módulo inexistente: {string.Join(", ", unknown)}");
        }

        return Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new ModuleRequirement(modules))
            .Build());
    }

    public Task<AuthorizationPolicy> GetDefaultPolicyAsync() => _fallback.GetDefaultPolicyAsync();

    public Task<AuthorizationPolicy?> GetFallbackPolicyAsync() => _fallback.GetFallbackPolicyAsync();
}

public sealed class ModuleHandler : AuthorizationHandler<ModuleRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ModuleRequirement requirement)
    {
        var modules = ModuleAuthorization.ModulesOf(context.User);
        if (requirement.Modules.Any(modules.Contains)) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}
