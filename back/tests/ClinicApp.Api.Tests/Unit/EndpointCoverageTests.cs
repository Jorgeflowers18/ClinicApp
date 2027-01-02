using System.Reflection;
using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>
/// ADM-03, P9: cada endpoint de cada controlador decide quién lo usa, con <c>[RequireModule]</c>,
/// <c>[AnyAuthenticated]</c> o <c>[AllowAnonymous]</c> (en el método o en la clase). Un endpoint nuevo sin decisión
/// hace fallar esta prueba, en vez de quedar abierto a cualquier sesión sin que nadie lo note.
/// </summary>
public class EndpointCoverageTests
{
    private static readonly Type[] Controllers = typeof(Program).Assembly.GetTypes()
        .Where(type => typeof(ControllerBase).IsAssignableFrom(type) && !type.IsAbstract)
        .ToArray();

    private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() =>
        Controllers.SelectMany(controller => controller
            .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Select(method => (controller, method)));

    [Fact]
    public void Cada_endpoint_tiene_una_decision_de_acceso()
    {
        var missing = Actions()
            .Where(entry => !Decided(entry.Action) && !Decided(entry.Controller))
            .Select(entry => $"{entry.Controller.Name}.{entry.Action.Name}")
            .ToList();

        Assert.True(Controllers.Length > 20, "No se encontraron los controladores");
        Assert.True(missing.Count == 0, "Endpoints sin [RequireModule], [AnyAuthenticated] ni [AllowAnonymous]: " + string.Join(", ", missing));
    }

    [Fact]
    public void Los_modulos_pedidos_existen_en_el_catalogo()
    {
        var unknown = Actions()
            .SelectMany(entry => entry.Action.GetCustomAttributes<RequireModuleAttribute>().Concat(entry.Controller.GetCustomAttributes<RequireModuleAttribute>()))
            .SelectMany(attribute => attribute.Modules)
            .Where(module => !AccessModules.Ids.Contains(module))
            .Distinct()
            .ToList();

        Assert.Empty(unknown);
    }

    [Fact]
    public void Ningun_endpoint_usa_los_tres_roles_fijos_como_permiso()
    {
        // Antes de ADM-03 la clase decía [Authorize(Roles = "admin,recepcion,medico")]. Ahora eso es un módulo o
        // [AnyAuthenticated]; los [Authorize(Roles)] que quedan son restricciones finas por rol base.
        var all = Actions()
            .SelectMany(entry => entry.Action.GetCustomAttributes<AuthorizeAttribute>().Concat(entry.Controller.GetCustomAttributes<AuthorizeAttribute>())
                .Select(attribute => (entry, attribute.Roles)))
            .Where(item => item.Roles == Roles.Todos)
            .Select(item => $"{item.entry.Controller.Name}.{item.entry.Action.Name}")
            .Distinct()
            .ToList();

        Assert.Empty(all);
    }

    [Fact]
    public void Los_roles_de_sistema_reproducen_los_permisos_de_antes()
    {
        Assert.Equal(14, AccessModules.Catalog.Count);
        Assert.Equal(AccessModules.Catalog.Select(module => module.Id), AccessModules.BuiltinGrants[Roles.Admin]);
        Assert.DoesNotContain(AccessModules.HistoriaClinica, AccessModules.BuiltinGrants[Roles.Recepcion]);
        Assert.DoesNotContain(AccessModules.Finanzas, AccessModules.BuiltinGrants[Roles.Medico]);
        Assert.DoesNotContain(AccessModules.Inventario, AccessModules.BuiltinGrants[Roles.Medico]);
        // MC-03: el médico ve su agenda sin agendar, y la historia solo de sus pacientes.
        Assert.DoesNotContain(AccessModules.Citas, AccessModules.BuiltinGrants[Roles.Medico]);
        Assert.Contains(AccessModules.MiAgenda, AccessModules.BuiltinGrants[Roles.Medico]);
        Assert.DoesNotContain(AccessModules.HistoriasTodas, AccessModules.BuiltinGrants[Roles.Medico]);
        Assert.Equal([AccessModules.Panel, AccessModules.Inventario], AccessModules.BuiltinGrants[Roles.Inventario]);
        Assert.All(AccessModules.BuiltinGrants.Values, grants => Assert.Contains(AccessModules.Panel, grants));
    }

    [Theory]
    [InlineData("  Recepción  ", "recepcion")]
    [InlineData("Asistente   de INVENTARIO", "asistente de inventario")]
    [InlineData("Ortodóncia", "ortodoncia")]
    [InlineData("Ñandú", "nandu")]
    public void Los_nombres_de_catalogo_se_comparan_sin_tildes_ni_mayusculas(string name, string expected) =>
        Assert.Equal(expected, CatalogNames.Normalize(name));

    private static bool Decided(MemberInfo member) =>
        member.GetCustomAttributes<RequireModuleAttribute>().Any()
        || member.GetCustomAttributes<AnyAuthenticatedAttribute>().Any()
        || member.GetCustomAttributes<ClinicApp.Api.Modules.Platform.RequirePlatformAttribute>().Any()
        || member.GetCustomAttributes<AllowAnonymousAttribute>().Any();
}
