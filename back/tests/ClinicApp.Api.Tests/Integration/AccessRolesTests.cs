using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// ADM-03: roles con módulos, aplicados por el servidor. El catálogo de roles, la autorización por módulos en el
/// token, las restricciones finas por rol base, la escalada de privilegios (P6) y la protección de la administración
/// (P7). Las pruebas crean sus propios roles y cuentas; ningún rol propio tiene a la vez <c>accesos</c> y
/// <c>administracion</c>, para que la regla "siempre queda alguien que administre" dependa solo del Administrador.
/// </summary>
[Collection(ApiCollection.Name)]
public class AccessRolesTests(ApiFactory api)
{
    private const string Password = "contrasena-segura-1";

    // ───────────── Catálogo ─────────────

    [Fact]
    public async Task El_catalogo_de_modulos_y_los_roles_de_sistema()
    {
        var admin = await api.As("admin");

        var modules = (await admin.GetJson("/api/access-roles/modules"))!.AsArray();
        Assert.Equal(AccessModules.Catalog.Select(module => module.Id), modules.Select(module => module.Str("id")));
        Assert.Equal("Personal y accesos", modules.Single(module => module.Str("id") == "accesos").Str("label"));

        var roles = (await admin.GetJson("/api/access-roles"))!.AsArray();
        Assert.Equal(["admin", "recepcion", "medico"], roles.Take(3).Select(role => role.Str("builtin")));
        var recepcion = roles[1]!;
        Assert.Equal("Recepción", recepcion.Str("name"));
        Assert.Equal(AccessModules.BuiltinGrants[Roles.Recepcion], recepcion["modules"]!.AsArray().Select(item => item!.GetValue<string>()));
        Assert.True(recepcion["userCount"]!.GetValue<int>() >= 1);
    }

    [Fact]
    public async Task Crear_editar_desactivar_y_activar_un_rol()
    {
        var admin = await api.As("admin");
        var name = $"Asistente {TestData.Next()}";

        var created = await admin.PostJson("/api/access-roles", Role(name, "inventario", "panel"), HttpStatusCode.Created);
        Assert.Equal(["panel", "inventario"], Modules(created));
        Assert.True(created!["active"]!.GetValue<bool>());
        Assert.Null(created["builtin"]?.GetValue<string>());
        Assert.Equal(0, created["userCount"]!.GetValue<int>());

        var edited = await admin.PutJson($"/api/access-roles/{created.Id()}", Role($"  {name}   editado ", "inventario", "finanzas") with { Description = "Insumos y caja" }, HttpStatusCode.OK);
        Assert.Equal($"{name} editado", edited.Str("name"));
        Assert.Equal("Insumos y caja", edited.Str("description"));
        Assert.Equal(["inventario", "finanzas"], Modules(edited));

        var inactive = await admin.PutJson($"/api/access-roles/{created.Id()}", Role($"{name} editado", "inventario") with { Active = false }, HttpStatusCode.OK);
        Assert.False(inactive!["active"]!.GetValue<bool>());
        var active = await admin.PutJson($"/api/access-roles/{created.Id()}", Role($"{name} editado", "inventario"), HttpStatusCode.OK);
        Assert.True(active!["active"]!.GetValue<bool>());

        await admin.PutJson($"/api/access-roles/{Guid.NewGuid()}", Role("No existe", "panel"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_nombre_no_se_repite_sin_distinguir_tildes_ni_mayusculas()
    {
        var admin = await api.As("admin");

        // Ya existe "Recepción" (rol de sistema).
        var duplicate = await admin.PostJson("/api/access-roles", Role("  RECEPCION ", "panel"), HttpStatusCode.Conflict);
        Assert.True(duplicate.HasError("name"));
        Assert.Equal("Ya existe un rol con ese nombre", duplicate.Str("title"));
    }

    [Fact]
    public async Task Modulos_vacios_o_desconocidos_responden_400()
    {
        var admin = await api.As("admin");
        Assert.True((await admin.PostJson("/api/access-roles", Role($"Vacío {TestData.Next()}"), HttpStatusCode.BadRequest)).HasError("modules"));
        Assert.True((await admin.PostJson("/api/access-roles", Role($"Raro {TestData.Next()}", "panel", "contabilidad"), HttpStatusCode.BadRequest)).HasError("modules"));
        Assert.True((await admin.PostJson("/api/access-roles", Role("   ", "panel"), HttpStatusCode.BadRequest)).HasError("name"));
    }

    [Fact]
    public async Task El_rol_Administrador_esta_protegido()
    {
        var admin = await api.As("admin");
        var adminRole = ApiFactory.RoleId(Roles.Admin);
        var all = AccessModules.BuiltinGrants[Roles.Admin];

        Assert.True((await admin.PutJson($"/api/access-roles/{adminRole}", Role("Superusuario", all), HttpStatusCode.Conflict)).HasError("name"));
        Assert.True((await admin.PutJson($"/api/access-roles/{adminRole}", Role("Administrador", all) with { Active = false }, HttpStatusCode.Conflict)).HasError("active"));
        Assert.True((await admin.PutJson($"/api/access-roles/{adminRole}", Role("Administrador", [.. all.Where(module => module != "accesos")]), HttpStatusCode.Conflict)).HasError("modules"));

        // La descripción sí se puede cambiar.
        var described = await admin.PutJson($"/api/access-roles/{adminRole}", Role("Administrador", all) with { Description = "Rol de sistema: acceso completo" }, HttpStatusCode.OK);
        Assert.Equal("admin", described.Str("builtin"));
    }

    [Theory]
    [InlineData("recepcion")]
    [InlineData("medico")]
    public async Task Sin_el_modulo_accesos_no_se_gestionan_roles(string role)
    {
        var client = await api.As(role);
        await client.GetJson("/api/access-roles", HttpStatusCode.Forbidden);
        await client.GetJson("/api/access-roles/modules", HttpStatusCode.Forbidden);
        await client.PostJson("/api/access-roles", Role("X", "panel"), HttpStatusCode.Forbidden);
        await client.PutJson($"/api/access-roles/{ApiFactory.RoleId(Roles.Recepcion)}", Role("X", "panel"), HttpStatusCode.Forbidden);
    }

    // ───────────── Autorización por módulos ─────────────

    [Fact]
    public async Task Un_rol_solo_con_inventario_da_inventario_y_nada_mas()
    {
        var admin = await api.As("admin");
        var roleId = await CreateRoleAsync(admin, "inventario");
        var (client, body) = await AccountAsync(admin, "recepcion", roleId);

        Assert.Equal(["inventario"], Modules(body!["user"]));
        await client.GetJson("/api/inventory/items", HttpStatusCode.OK);
        await client.GetJson("/api/inventory/suppliers", HttpStatusCode.OK);
        await client.GetJson("/api/finance/portfolio", HttpStatusCode.Forbidden);
        await client.GetJson("/api/patients", HttpStatusCode.Forbidden);
        await client.GetJson("/api/reports/summary?from=2031-03-01&to=2031-03-31", HttpStatusCode.Forbidden);
        // Catálogos de apoyo y "Mi perfil": cualquier sesión.
        await client.GetJson("/api/professionals", HttpStatusCode.OK);
        await client.GetJson("/api/treatments?active=true", HttpStatusCode.OK);
        await client.GetJson("/api/alerts", HttpStatusCode.OK);
        Assert.Equal(["inventario"], Modules(await client.GetJson("/api/auth/me")));
    }

    [Fact]
    public async Task Con_dos_roles_se_suman_los_modulos_y_las_busquedas_compartidas_funcionan()
    {
        var admin = await api.As("admin");
        var inventory = await CreateRoleAsync(admin, "inventario");
        var agenda = await CreateRoleAsync(admin, "citas");
        var (client, body) = await AccountAsync(admin, "recepcion", inventory, agenda);

        Assert.Equal(["citas", "inventario"], Modules(body!["user"]));
        await client.GetJson("/api/inventory/items", HttpStatusCode.OK);
        var today = TestData.TodayInClinic();
        await client.GetJson($"/api/appointments?from={today.Iso()}&to={today.Iso()}", HttpStatusCode.OK);
        // La agenda busca pacientes: con "citas" basta.
        await client.GetJson("/api/patients?page=1&pageSize=5", HttpStatusCode.OK);
        await client.PostJson("/api/patients", TestData.PatientBody(), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_modulo_da_acceso_aunque_el_rol_base_no_lo_tuviera_antes()
    {
        var admin = await api.As("admin");
        var clinical = await CreateRoleAsync(admin, "historia_clinica");
        var (client, _) = await AccountAsync(admin, "recepcion", clinical);

        // Antes, la historia clínica era solo para admin y médico.
        await client.GetJson("/api/clinical-history/encounters?page=1&pageSize=5", HttpStatusCode.OK);
    }

    [Fact]
    public async Task Las_restricciones_finas_siguen_con_el_rol_base()
    {
        var admin = await api.As("admin");
        var patients = await CreateRoleAsync(admin, "pacientes");
        var (medico, _) = await AccountAsync(admin, "medico", patients);
        var patient = await admin.CreatePatientAsync();

        // Con el módulo puede ver y crear, pero dar de baja sigue siendo de admin y recepción.
        await medico.GetJson($"/api/patients/{patient.Id()}", HttpStatusCode.OK);
        await medico.Delete($"/api/patients/{patient.Id()}", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task El_reporte_de_mensajeria_y_las_alertas_dependen_del_modulo_y_no_del_rol_base()
    {
        var admin = await api.As("admin");
        var messaging = await CreateRoleAsync(admin, "mensajeria");
        var inventory = await CreateRoleAsync(admin, "inventario");
        var (medicoWithMessaging, _) = await AccountAsync(admin, "medico", messaging);
        var (receptionWithInventory, _) = await AccountAsync(admin, "recepcion", inventory);

        // Un médico con "Mensajería" ve el reporte de envíos; una recepción sin el módulo, no.
        await medicoWithMessaging.GetJson("/api/messaging/messages?page=1&pageSize=5", HttpStatusCode.OK);
        await receptionWithInventory.GetJson("/api/messaging/messages?page=1&pageSize=5", HttpStatusCode.Forbidden);

        // Las notificaciones de una cita siguen siendo para cualquier sesión.
        await receptionWithInventory.GetJson($"/api/messaging/messages?appointmentId={Guid.NewGuid()}", HttpStatusCode.OK);

        // Alertas: el stock crítico con "Inventario" y los envíos fallidos con "Mensajería".
        await using (var scope = api.Db())
        {
            scope.Context.InventoryItems.Add(new Modules.Inventory.InventoryItem
            {
                Id = Guid.CreateVersion7(), Name = $"Guantes alerta {TestData.Next()}", Unit = "caja", Stock = 0, MinStock = 5, CreatedAt = DateTime.UtcNow,
            });
            await scope.Context.SaveChangesAsync();
        }
        var stock = await receptionWithInventory.GetJson("/api/alerts");
        Assert.NotEmpty(stock!["criticalItems"]!.AsArray());
        Assert.Empty(stock["failedDeliveries"]!.AsArray());
        var messages = await medicoWithMessaging.GetJson("/api/alerts");
        Assert.Empty(messages!["criticalItems"]!.AsArray());
    }

    [Fact]
    public async Task Al_desactivar_el_rol_sus_modulos_se_pierden_al_renovar_la_sesion()
    {
        var admin = await api.As("admin");
        var name = $"Temporal {TestData.Next()}";
        var roleId = (await admin.PostJson("/api/access-roles", Role(name, "inventario"), HttpStatusCode.Created)).Id();
        var (_, email) = await CreateAccountAsync(admin, "recepcion", roleId);
        var refreshToken = await LoginCookieAsync(email);

        await admin.PutJson($"/api/access-roles/{roleId}", Role(name, "inventario") with { Active = false }, HttpStatusCode.OK);

        // La renovación vuelve a calcular los módulos: ya no tiene ninguno, y el claim vacío no es un token viejo.
        var renewed = await RefreshAsync(refreshToken);
        Assert.Empty(Modules(renewed!["user"]));
        var client = Bearer(renewed.Str("accessToken"));
        await client.GetJson("/api/inventory/items", HttpStatusCode.Forbidden);
        await client.GetJson("/api/patients", HttpStatusCode.Forbidden);
        await client.GetJson("/api/alerts", HttpStatusCode.OK);
    }

    [Fact]
    public async Task Un_token_anterior_a_ADM_03_usa_los_permisos_de_su_rol_base()
    {
        var options = api.Services.GetRequiredService<AuthOptions>();
        var now = DateTime.UtcNow;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            // Sin el claim "modules", como los tokens emitidos antes de esta versión (con la clínica, MC-01).
            Subject = new ClaimsIdentity([
                new Claim(AuthClaims.UserId, Guid.NewGuid().ToString()), new Claim(AuthClaims.Role, Roles.Recepcion),
                new Claim(ClinicApp.Api.Common.Tenancy.TenantContext.Claim, ApiFactory.ClinicId.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        });
        var client = Bearer(token);

        await client.GetJson("/api/patients", HttpStatusCode.OK);
        await client.GetJson("/api/clinical-history/encounters", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_token_sin_clinica_responde_401()
    {
        // MC-01 D11: un token emitido antes de la multi-clínica no trae la clínica; el frontend renueva la sesión.
        var options = api.Services.GetRequiredService<AuthOptions>();
        var now = DateTime.UtcNow;
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(5),
            Subject = new ClaimsIdentity([new Claim(AuthClaims.UserId, Guid.NewGuid().ToString()), new Claim(AuthClaims.Role, Roles.Admin), new Claim("modules", "pacientes")]),
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        });

        await Bearer(token).GetJson("/api/patients", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Los_modulos_llegan_en_el_login_el_refresh_y_me()
    {
        var login = await api.Anonymous().PostAsJsonAsync("/api/auth/login", new { identifier = "medico@clinica.com", password = "medico123" });
        var choice = await login.JsonAsync();
        // MC-01: medico@clinica.com trabaja en dos clínicas: elige la primera.
        var selected = await api.Anonymous().PostAsJsonAsync("/api/auth/select-institution",
            new { institutionId = ApiFactory.ClinicId, selectionToken = choice.Str("selectionToken") });
        var body = await selected.JsonAsync();
        Assert.Equal(AccessModules.BuiltinGrants[Roles.Medico], Modules(body["user"]));

        var me = await Bearer(body.Str("accessToken")).GetJson("/api/auth/me");
        Assert.Equal(AccessModules.BuiltinGrants[Roles.Medico], Modules(me));
    }

    // ───────────── Escalada de privilegios (P6) ─────────────

    [Fact]
    public async Task Quien_administra_accesos_sin_ser_admin_solo_da_lo_que_tiene()
    {
        var admin = await api.As("admin");
        var manager = await CreateRoleAsync(admin, "accesos", "pacientes");
        var (delegated, _) = await AccountAsync(admin, "recepcion", manager);

        // Roles: solo con módulos que tiene.
        Assert.True((await delegated.PostJson("/api/access-roles", Role($"Caja {TestData.Next()}", "finanzas"), HttpStatusCode.Conflict)).HasError("modules"));
        var own = (await delegated.PostJson("/api/access-roles", Role($"Fichas {TestData.Next()}", "pacientes"), HttpStatusCode.Created)).Id();

        // Cuentas: el rol de sistema Recepción trae módulos que no tiene; el suyo, sí.
        Assert.True((await delegated.PostJson("/api/users", NewUser("recepcion", ApiFactory.RoleId(Roles.Recepcion)), HttpStatusCode.Conflict)).HasError("accessRoleIds"));
        await delegated.PostJson("/api/users", NewUser("recepcion", own), HttpStatusCode.Created);
        // Sin roles, el de sistema de su rol base: tampoco.
        await delegated.PostJson("/api/users", NewUser("recepcion"), HttpStatusCode.Conflict);

        // El rol de Administrador y el rol base admin solo los da un admin.
        Assert.True((await delegated.PostJson("/api/users", NewUser("recepcion", ApiFactory.RoleId(Roles.Admin)), HttpStatusCode.Conflict)).HasError("accessRoleIds"));
        Assert.True((await delegated.PostJson("/api/users", NewUser("admin", own), HttpStatusCode.Conflict)).HasError("role"));
    }

    [Fact]
    public async Task Quien_no_es_admin_no_gestiona_cuentas_con_mas_permisos()
    {
        var admin = await api.As("admin");
        var manager = await CreateRoleAsync(admin, "accesos", "pacientes");
        var (delegated, _) = await AccountAsync(admin, "recepcion", manager);
        var seedAdmin = (await admin.GetJson("/api/auth/me"))!;
        var (receptionist, _) = await CreateAccountAsync(admin, "recepcion", ApiFactory.RoleId(Roles.Recepcion));
        var (peer, _) = await CreateAccountAsync(admin, "recepcion", manager);

        // Ni el admin ni alguien con más módulos: ni editarlo ni pedir un enlace para elegir su contraseña.
        await delegated.PutJson($"/api/users/{seedAdmin.Id()}", Edit(seedAdmin, "admin"), HttpStatusCode.Forbidden);
        await delegated.PostJson($"/api/users/{seedAdmin.Id()}/password-link", null, HttpStatusCode.Forbidden);
        await delegated.PostJson($"/api/users/{receptionist.Id()}/password-link", null, HttpStatusCode.Forbidden);
        // Con los mismos módulos, sí.
        await delegated.PostJson($"/api/users/{peer.Id()}/password-link", null, HttpStatusCode.OK);
    }

    // ───────────── Protección de la administración (P7) ─────────────

    [Fact]
    public async Task Nadie_se_quita_a_si_mismo_el_acceso_a_Personal_y_accesos()
    {
        var admin = await api.As("admin");
        var name = $"Gestor {TestData.Next()}";
        var manager = (await admin.PostJson("/api/access-roles", Role(name, "accesos", "pacientes"), HttpStatusCode.Created)).Id();
        var patientsOnly = await CreateRoleAsync(admin, "pacientes");
        var (delegated, body) = await AccountAsync(admin, "recepcion", manager);
        var me = body!["user"]!;

        // Cambiar sus propios roles por uno sin "accesos".
        var self = await delegated.PutJson($"/api/users/{me.Id()}", Edit(me, "recepcion", patientsOnly), HttpStatusCode.Conflict);
        Assert.True(self.HasError("accessRoleIds"));
        Assert.Equal(AccessRoleRules.SelfAccessLost, self.Str("title"));

        // Quitarle "accesos" al rol que lo tiene, o desactivarlo.
        Assert.Equal(AccessRoleRules.SelfAccessLost, (await delegated.PutJson($"/api/access-roles/{manager}", Role(name, "pacientes"), HttpStatusCode.Conflict)).Str("title"));
        Assert.True((await delegated.PutJson($"/api/access-roles/{manager}", Role(name, "accesos", "pacientes") with { Active = false }, HttpStatusCode.Conflict)).HasError("active"));
    }

    [Fact]
    public async Task Siempre_queda_una_cuenta_que_administra()
    {
        await using var scope = api.Db();
        var db = scope.Context;

        // Como está, hay administración. Sin el rol Administrador activo no quedaría nadie (ningún rol propio de las
        // pruebas tiene a la vez "accesos" y "administracion").
        Assert.True(await db.AdministrationRemainsAsync(null, null, CancellationToken.None));
        Assert.False(await db.AdministrationRemainsAsync(new RoleState(ApiFactory.RoleId(Roles.Admin), false, []), null, CancellationToken.None));
    }

    [Fact]
    public async Task Roles_inactivos_no_se_asignan_pero_se_conservan()
    {
        var admin = await api.As("admin");
        var name = $"Viejo {TestData.Next()}";
        var roleId = (await admin.PostJson("/api/access-roles", Role(name, "pacientes"), HttpStatusCode.Created)).Id();
        var (user, _) = await CreateAccountAsync(admin, "recepcion", roleId);
        await admin.PutJson($"/api/access-roles/{roleId}", Role(name, "pacientes") with { Active = false }, HttpStatusCode.OK);

        // Quien ya lo tenía lo conserva al editar; a una cuenta nueva no se le asigna.
        var edited = await admin.PutJson($"/api/users/{user.Id()}", Edit(user, "recepcion", roleId, ApiFactory.RoleId(Roles.Recepcion)), HttpStatusCode.OK);
        Assert.Equal(2, edited!["accessRoleIds"]!.AsArray().Count);
        Assert.True((await admin.PostJson("/api/users", NewUser("recepcion", roleId), HttpStatusCode.Conflict)).HasError("accessRoleIds"));
        Assert.True((await admin.PostJson("/api/users", NewUser("recepcion", Guid.NewGuid()), HttpStatusCode.BadRequest)).HasError("accessRoleIds"));
        var empty = NewUser("recepcion");
        empty["accessRoleIds"] = Array.Empty<Guid>();
        Assert.True((await admin.PostJson("/api/users", empty, HttpStatusCode.BadRequest)).HasError("accessRoleIds"));
    }

    [Fact]
    public async Task Las_cuentas_traen_sus_roles_y_sin_enviarlos_se_conservan()
    {
        var admin = await api.As("admin");
        var extra = await CreateRoleAsync(admin, "inventario");
        var (user, _) = await CreateAccountAsync(admin, "recepcion", ApiFactory.RoleId(Roles.Recepcion), extra);
        Assert.Equal(2, user["accessRoleIds"]!.AsArray().Count);

        var body = Edit(user, "recepcion");
        body.Remove("accessRoleIds");
        body["name"] = "Nombre Cambiado";
        var edited = await admin.PutJson($"/api/users/{user.Id()}", body, HttpStatusCode.OK);
        Assert.Equal(2, edited!["accessRoleIds"]!.AsArray().Count);

        // Sin roles al crear: el de sistema de su rol base.
        var created = await admin.PostJson("/api/users", NewUser("medico"), HttpStatusCode.Created);
        Assert.Equal(ApiFactory.RoleId(Roles.Medico).ToString(), Assert.Single(created!["user"]!["accessRoleIds"]!.AsArray())!.GetValue<string>());
    }

    // ───────────── Ayudantes ─────────────

    private sealed record RoleBody(string Name, string[] Modules, bool Active = true, string Description = "");

    private static RoleBody Role(string name, params string[] modules) => new(name, modules);

    private static string[] Modules(JsonNode? node) =>
        [.. node!["modules"]!.AsArray().Select(item => item!.GetValue<string>())];

    private static async Task<Guid> CreateRoleAsync(HttpClient admin, params string[] modules) =>
        (await admin.PostJson("/api/access-roles", Role($"Rol prueba {TestData.Next()}", modules), HttpStatusCode.Created)).Id();

    /// <summary>Sin roles, el campo no se envía (el servidor asigna el rol de sistema del rol base).</summary>
    private static Dictionary<string, object?> NewUser(string role, params Guid[] roleIds) => new()
    {
        ["name"] = $"Usuario Roles {TestData.Next()}",
        ["email"] = $"roles{TestData.Next()}@clinica.com",
        ["role"] = role,
        ["professionalId"] = null,
        ["accessRoleIds"] = roleIds.Length > 0 ? roleIds : null,
    };

    private static Dictionary<string, object?> Edit(JsonNode? user, string role, params Guid[] roleIds)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = user.Str("name"),
            ["email"] = user.Str("email"),
            ["role"] = role,
            ["professionalId"] = null,
        };
        body["accessRoleIds"] = roleIds.Length > 0 ? roleIds : null;
        return body;
    }

    /// <summary>Crea una cuenta con esos roles y le pone contraseña. Devuelve la cuenta y su correo.</summary>
    private async Task<(JsonNode User, string Email)> CreateAccountAsync(HttpClient admin, string role, params Guid[] roleIds)
    {
        var created = await admin.PostJson("/api/users", NewUser(role, roleIds), HttpStatusCode.Created);
        var link = created!["passwordLink"].Str("url");
        var token = Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
        await api.Anonymous().PostJson("/api/auth/password-reset", new { token, password = Password }, HttpStatusCode.NoContent);
        return (created["user"]!, created["user"].Str("email"));
    }

    /// <summary>Cuenta nueva con esos roles, ya con sesión. Devuelve el cliente y la respuesta del login.</summary>
    private async Task<(HttpClient Client, JsonNode? Login)> AccountAsync(HttpClient admin, string role, params Guid[] roleIds)
    {
        var (_, email) = await CreateAccountAsync(admin, role, roleIds);
        var response = await api.Anonymous().PostAsJsonAsync("/api/auth/login", new { identifier = email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.JsonAsync();
        return (Bearer(body.Str("accessToken")), body);
    }

    private HttpClient Bearer(string token)
    {
        var client = api.Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // La cookie de refresh es Secure y el servidor de pruebas usa http: se maneja a mano, como en SessionTests.
    private async Task<string> LoginCookieAsync(string email)
    {
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var response = await client.PostAsJsonAsync("/api/auth/login", new { identifier = email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var header = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(AuthController.RefreshCookieName + "="));
        return Uri.UnescapeDataString(header[(AuthController.RefreshCookieName.Length + 1)..header.IndexOf(';')]);
    }

    private async Task<JsonNode?> RefreshAsync(string refreshToken)
    {
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={refreshToken}");
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.JsonAsync();
    }
}
