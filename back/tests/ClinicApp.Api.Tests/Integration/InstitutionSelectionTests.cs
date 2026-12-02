using System.Net;
using System.Net.Http.Json;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MC-01: entrar con una o varias clínicas, elegir con el pase, cambiar de clínica, y lo que el admin de una clínica
/// puede hacer con la cuenta de alguien que también trabaja en otra (D2). medico@clinica.com es médico en A y
/// administrador en B.
/// </summary>
[Collection(ApiCollection.Name)]
public class InstitutionSelectionTests(ApiFactory api)
{
    [Fact]
    public async Task Con_varias_clinicas_el_login_pide_elegir_sin_dar_sesion()
    {
        using var client = api.CookieClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email = "medico@clinica.com", password = "medico123" });

        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Null(login.RefreshCookie());
        var body = await login.JsonAsync();
        Assert.True(body["requiresInstitution"]!.GetValue<bool>());
        Assert.Null(body["accessToken"]);
        Assert.NotEmpty(body.Str("selectionToken"));
        var institutions = body["institutions"]!.AsArray();
        Assert.Equal(2, institutions.Count);
        Assert.Equal("medico", institutions.Single(entry => entry.Id() == InstitutionProfile.DemoId).Str("role"));
        Assert.Equal("admin", institutions.Single(entry => entry.Id() != InstitutionProfile.DemoId).Str("role"));
    }

    [Fact]
    public async Task Con_una_sola_clinica_entra_directo()
    {
        var session = await api.SessionAsync("recepcion@clinica.com", "recepcion123", null);
        Assert.NotEmpty(session.Str("accessToken"));
        Assert.Equal(InstitutionProfile.DemoId, session["user"]!["institution"]!.Id());
        Assert.Single(session["user"]!["institutions"]!.AsArray());
    }

    [Fact]
    public async Task Elegir_la_segunda_clinica_da_su_rol_y_sus_datos()
    {
        var second = await api.SecondClinicIdAsync();
        var session = await api.SessionAsync("medico@clinica.com", "medico123", second);

        var user = session["user"]!;
        Assert.Equal("admin", user.Str("role"));
        Assert.Equal(second, user["institution"]!.Id());
        Assert.Equal(2, user["institutions"]!.AsArray().Count);
        Assert.Contains("administracion", user["modules"]!.AsArray().Select(module => module!.GetValue<string>()));

        var me = await api.Bearer(session.Str("accessToken")).GetJson("/api/auth/me");
        Assert.Equal(second, me!["institution"]!.Id());
    }

    [Fact]
    public async Task El_pase_solo_sirve_para_elegir_una_clinica_donde_trabaja()
    {
        using var client = api.CreateClient();
        var login = await (await client.PostAsJsonAsync("/api/auth/login", new { email = "medico@clinica.com", password = "medico123" })).JsonAsync();
        var pass = login.Str("selectionToken");

        // Una clínica donde no trabaja.
        await client.PostJson("/api/auth/select-institution", new { institutionId = Guid.NewGuid(), selectionToken = pass }, HttpStatusCode.Forbidden);
        // Un pase que no es válido.
        await client.PostJson("/api/auth/select-institution", new { institutionId = InstitutionProfile.DemoId, selectionToken = pass + "x" }, HttpStatusCode.Unauthorized);
        // El pase no es un token de acceso.
        await api.Bearer(pass).GetJson("/api/auth/me", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Cambiar_de_clinica_cierra_la_sesion_anterior_y_la_renovacion_mantiene_la_nueva()
    {
        var second = await api.SecondClinicIdAsync();
        using var client = api.CookieClient();
        var login = await (await client.PostAsJsonAsync("/api/auth/login", new { email = "medico@clinica.com", password = "medico123" })).JsonAsync();
        var first = await client.PostAsJsonAsync("/api/auth/select-institution", new { institutionId = InstitutionProfile.DemoId, selectionToken = login.Str("selectionToken") });
        var cookieA = first.RefreshCookie()!;

        var switched = await api.PostWithCookieAsync("/api/auth/select-institution", cookieA, new { institutionId = second });
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        Assert.Equal("admin", (await switched.JsonAsync())["user"].Str("role"));
        var cookieB = switched.RefreshCookie()!;

        // La sesión de A quedó cerrada.
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.PostWithCookieAsync("/api/auth/refresh", cookieA)).StatusCode);
        // La de B se renueva en B.
        var renewed = await api.PostWithCookieAsync("/api/auth/refresh", cookieB);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        Assert.Equal(second, (await renewed.JsonAsync())["user"]!["institution"]!.Id());
    }

    [Fact]
    public async Task Una_clinica_desactivada_no_se_ofrece_y_su_sesion_no_se_renueva()
    {
        var second = await api.SecondClinicIdAsync();
        using var client = api.CookieClient();
        var login = await (await client.PostAsJsonAsync("/api/auth/login", new { email = "medico@clinica.com", password = "medico123" })).JsonAsync();
        var inB = await client.PostAsJsonAsync("/api/auth/select-institution", new { institutionId = second, selectionToken = login.Str("selectionToken") });
        var cookieB = inB.RefreshCookie()!;

        await SetActiveAsync(second, false);
        try
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await api.PostWithCookieAsync("/api/auth/refresh", cookieB)).StatusCode);
            // Le queda una sola: entra directo.
            var direct = await (await client.PostAsJsonAsync("/api/auth/login", new { email = "medico@clinica.com", password = "medico123" })).JsonAsync();
            Assert.NotEmpty(direct.Str("accessToken"));
            Assert.Equal(InstitutionProfile.DemoId, direct["user"]!["institution"]!.Id());
        }
        finally
        {
            await SetActiveAsync(second, true);
        }
    }

    [Fact]
    public async Task Una_persona_en_dos_clinicas_dada_de_baja_en_una_sigue_entrando_a_la_otra()
    {
        var (userId, email) = await SharedAccountAsync();
        var a = await api.As("admin");
        var current = await UserAsync(a, userId);

        await a.PutJson($"/api/users/{userId}", Edit(current, status: "inactive"), HttpStatusCode.OK);

        var session = await api.SessionAsync(email, Password, null);
        Assert.Equal(await api.SecondClinicIdAsync(), session["user"]!["institution"]!.Id());
    }

    [Fact]
    public async Task El_admin_de_una_clinica_no_cambia_el_acceso_de_quien_trabaja_en_otra()
    {
        var (userId, _) = await SharedAccountAsync();
        var a = await api.As("admin");
        var current = await UserAsync(a, userId);

        var email = await a.PutJson($"/api/users/{userId}", Edit(current, email: $"otro{TestData.Next()}@clinica.com"), HttpStatusCode.Conflict);
        Assert.Contains(UsersController.SharedAccount, email!["errors"]!["email"]![0]!.GetValue<string>());
        await a.PutJson($"/api/users/{userId}", Edit(current, status: "blocked"), HttpStatusCode.Conflict);
        await a.PostJson($"/api/users/{userId}/password-link", null, HttpStatusCode.Conflict);

        // Lo de su clínica, sí.
        var changed = await a.PutJson($"/api/users/{userId}", Edit(current, role: "medico"), HttpStatusCode.OK);
        Assert.Equal("medico", changed.Str("role"));
    }

    [Fact]
    public async Task Agregar_a_alguien_que_ya_tiene_cuenta_crea_solo_su_ficha()
    {
        var (userId, email) = await SharedAccountAsync();
        var b = await api.SecondAdminAsync();

        var listed = (await b.GetJson("/api/users"))!.AsArray().Single(user => user.Id() == userId);
        Assert.Equal(email, listed.Str("email"));
        await b.PostJson("/api/users", new { name = "Repetida", email, role = "recepcion" }, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task La_solicitud_de_acceso_va_a_la_clinica_de_su_codigo()
    {
        var email = $"solicita{TestData.Next()}@correo.com";
        await api.Anonymous().PostJson("/api/auth/access-requests", new { email, institutionCode = ClinicKit.SecondSlug, fullName = "Persona Prueba" }, HttpStatusCode.Accepted);
        var unknown = $"nadie{TestData.Next()}@correo.com";
        await api.Anonymous().PostJson("/api/auth/access-requests", new { email = unknown, institutionCode = "no-existe", fullName = "Persona Prueba" }, HttpStatusCode.Accepted);

        var b = await api.SecondAdminAsync();
        var a = await api.As("admin");
        Assert.Contains((await b.GetJson($"/api/access-requests?search={email}"))!.AsArray(), request => request.Str("email") == email);
        Assert.DoesNotContain((await a.GetJson($"/api/access-requests?search={email}"))!.AsArray(), request => request.Str("email") == email);

        await using var scope = api.Db();
        Assert.False(await scope.Context.AccessRequests.IgnoreQueryFilters().AnyAsync(request => request.Email == unknown));
    }

    // ───────────── Ayudantes ─────────────

    private const string Password = "Clave-segura-123";

    /// <summary>Una cuenta con contraseña, recepcionista en A y en B.</summary>
    private async Task<(Guid UserId, string Email)> SharedAccountAsync()
    {
        var email = $"compartida{TestData.Next()}@clinica.com";
        var a = await api.As("admin");
        var created = await a.PostJson("/api/users", new { name = "Persona Compartida", email, role = "recepcion" }, HttpStatusCode.Created);
        await api.Anonymous().PostJson("/api/auth/password-reset", new { token = ClinicKit.PasswordToken(created), password = Password }, HttpStatusCode.NoContent);

        var b = await api.SecondAdminAsync();
        var inB = await b.PostJson("/api/users", new { name = "Persona Compartida", email, role = "recepcion" }, HttpStatusCode.Created);
        Assert.Null(inB!["passwordLink"]); // ya tenía cuenta: solo su ficha
        return (created!["user"].Id(), email);
    }

    private static async Task<System.Text.Json.Nodes.JsonNode> UserAsync(HttpClient admin, Guid userId) =>
        (await admin.GetJson("/api/users"))!.AsArray().Single(user => user.Id() == userId)!;

    private static object Edit(System.Text.Json.Nodes.JsonNode user, string? status = null, string? email = null, string? role = null) => new
    {
        name = user.Str("name"),
        email = email ?? user.Str("email"),
        role = role ?? user.Str("role"),
        status = status ?? "active",
    };

    private async Task SetActiveAsync(Guid institutionId, bool active)
    {
        await using var scope = api.Db();
        await scope.Context.Institutions.Where(institution => institution.Id == institutionId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(institution => institution.Active, active));
    }
}
