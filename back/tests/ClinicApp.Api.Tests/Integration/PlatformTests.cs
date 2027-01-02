using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Platform;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// PL-01: la cuenta y la sesión de plataforma, la separación por superficie, el comando del servidor, los enlaces para
/// copiar y la separación entre la plataforma y las clínicas (P5). En las pruebas la superficie sale del encabezado
/// <c>X-ClinicApp-Surface</c> (modo <c>auto</c> de desarrollo); cómo se decide en producción lo prueba <c>SurfaceTests</c>.
/// </summary>
[Collection(ApiCollection.Name)]
public class PlatformTests(ApiFactory api)
{
    private const string PlatformEmail = UserSeeder.DevelopmentPlatformEmail;
    private const string PlatformPassword = "plataforma123";

    // ───────────── El login y la sesión ─────────────

    [Fact]
    public async Task La_cuenta_de_plataforma_entra_por_la_plataforma_y_su_sesion_no_tiene_clinica()
    {
        var login = await LoginAsync(Platform(), PlatformEmail, PlatformPassword, HttpStatusCode.OK);
        Assert.True(login!["user"]!["platform"]!.GetValue<bool>());

        var me = await Platform(login.Str("accessToken")).GetJson("/api/auth/me");
        Assert.True(me!["platform"]!.GetValue<bool>());
        Assert.Null(me["institution"]);
        Assert.Empty(me["modules"]!.AsArray());
        Assert.Empty(me["institutions"]!.AsArray());
        Assert.Equal(PlatformEmail, me.Str("email"));
    }

    [Fact]
    public async Task Por_la_app_de_las_clinicas_la_cuenta_de_plataforma_recibe_lo_mismo_que_una_contrasena_equivocada()
    {
        var wrongPassword = await LoginAsync(Clinic(), "admin@clinica.com", "otra-cosa", HttpStatusCode.Unauthorized);
        var platformAccount = await LoginAsync(Clinic(), PlatformEmail, PlatformPassword, HttpStatusCode.Unauthorized);
        var byUsername = await LoginAsync(Clinic(), "plataforma", PlatformPassword, HttpStatusCode.Unauthorized);

        Assert.Equal(AuthController.InvalidCredentialsMessage, platformAccount.Str("title"));
        Assert.Equal(wrongPassword.Str("title"), platformAccount.Str("title"));
        Assert.Equal(wrongPassword.Str("title"), byUsername.Str("title"));
        Assert.Null(platformAccount!["detail"]);
    }

    [Fact]
    public async Task Una_cuenta_de_clinica_no_entra_por_la_plataforma()
    {
        var clinicAccount = await LoginAsync(Platform(), "admin@clinica.com", "admin123", HttpStatusCode.Unauthorized);
        Assert.Equal(AuthController.InvalidCredentialsMessage, clinicAccount.Str("title"));
        // Y la misma cuenta sí entra por la app.
        await LoginAsync(Clinic(), "admin@clinica.com", "admin123", HttpStatusCode.OK);
    }

    [Fact]
    public async Task La_renovacion_de_una_sesion_de_plataforma_sigue_siendo_de_plataforma_y_no_sirve_en_la_app()
    {
        using var client = Platform();
        var response = await client.PostAsJsonAsync("/api/auth/login", new { identifier = PlatformEmail, password = PlatformPassword });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = RefreshCookie(response);

        var renewed = await RefreshAsync(Platform(), cookie);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);
        var body = await renewed.JsonAsync();
        Assert.True(body["user"]!["platform"]!.GetValue<bool>());
        var me = await Platform(body.Str("accessToken")).GetJson("/api/auth/me");
        Assert.True(me!["platform"]!.GetValue<bool>());

        // La cookie nueva, por la app de las clínicas: no renueva.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(Clinic(), RefreshCookie(renewed))).StatusCode);
    }

    // ───────────── La frontera ─────────────

    [Fact]
    public async Task La_sesion_de_plataforma_recibe_403_en_cada_endpoint_de_las_clinicas()
    {
        var token = await PlatformTokenAsync();
        using var client = Clinic(token);
        var endpoints = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null
                && endpoint.Metadata.GetMetadata<RequirePlatformAttribute>() is null
                && endpoint.Metadata.GetMetadata<AllowPlatformSessionAttribute>() is null
                && endpoint.RoutePattern.RawText?.StartsWith("api/", StringComparison.Ordinal) == true)
            .ToList();
        Assert.True(endpoints.Count > 100, $"Solo {endpoints.Count} endpoints: ¿cambió cómo se registran?");

        var wrong = new List<string>();
        foreach (var endpoint in endpoints)
        {
            foreach (var method in endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? ["GET"])
            {
                var url = "/" + Regex.Replace(endpoint.RoutePattern.RawText!, @"\{\*?(\w+)(:[^}]+)?\}",
                    match => match.Groups[2].Value.Contains("int") ? "1" : Guid.NewGuid().ToString());
                using var request = new HttpRequestMessage(new HttpMethod(method), url);
                if (method is "POST" or "PUT" or "PATCH") request.Content = JsonContent.Create(new { });
                var response = await client.SendAsync(request);
                if (response.StatusCode != HttpStatusCode.Forbidden) wrong.Add($"{method} {url}: {(int)response.StatusCode}");
            }
        }
        Assert.True(wrong.Count == 0, "Responden algo distinto de 403 a una sesión de plataforma:\n" + string.Join("\n", wrong));
    }

    [Fact]
    public async Task Los_endpoints_de_plataforma_responden_404_fuera_de_su_superficie_o_sin_su_sesion()
    {
        var platformToken = await PlatformTokenAsync();
        await Platform(platformToken).GetJson("/api/platform/admins", HttpStatusCode.OK);

        await Clinic(platformToken).GetJson("/api/platform/admins", HttpStatusCode.NotFound); // sin la superficie
        await Platform(await ClinicTokenAsync()).GetJson("/api/platform/admins", HttpStatusCode.NotFound); // sesión de clínica
        await Platform().GetJson("/api/platform/admins", HttpStatusCode.NotFound); // sin sesión: 404, no 401
        await (await api.As("admin")).GetJson("/api/platform/admins", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Con_la_plataforma_apagada_el_login_y_sus_endpoints_responden_404()
    {
        var platformToken = await PlatformTokenAsync();
        await using var off = api.WithWebHostBuilder(builder => builder.UseSetting("Platform:Enabled", "false"));
        using var client = off.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add(Surfaces.Header, Surfaces.Plataforma);

        await LoginAsync(client, PlatformEmail, PlatformPassword, HttpStatusCode.NotFound);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", platformToken);
        await client.GetJson("/api/platform/admins", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Una_cuenta_de_plataforma_desactivada_no_sirve_aunque_su_token_siga_vigente()
    {
        var (email, password) = await NewPlatformAccountAsync();
        var token = (await LoginAsync(Platform(), email, password, HttpStatusCode.OK)).Str("accessToken");
        await Platform(token).GetJson("/api/platform/admins", HttpStatusCode.OK);

        var userId = await UserIdAsync(email);
        var patched = await Platform(await PlatformTokenAsync()).PatchJson($"/api/platform/admins/{userId}", new { active = false }, HttpStatusCode.OK);
        Assert.False(patched!["active"]!.GetValue<bool>());

        await Platform(token).GetJson("/api/platform/admins", HttpStatusCode.NotFound);
        await LoginAsync(Platform(), email, password, HttpStatusCode.Unauthorized);
        await using var scope = api.Db();
        Assert.False(await scope.Context.RefreshTokens.AnyAsync(entry => entry.UserId == userId && entry.RevokedAt == null));
    }

    // ───────────── El comando del servidor ─────────────

    [Fact]
    public async Task El_comando_crea_la_cuenta_sin_contrasena_y_su_enlace_sirve_una_vez()
    {
        var email = $"valo.{Guid.NewGuid():N}@valo.test";
        var (code, output) = await RunAsync("create", "--email", email, "--name", "Cuenta Nueva");
        Assert.Equal(0, code);
        var url = LinkIn(output);
        Assert.StartsWith("http://localhost:5174/restablecer-contrasena?token=", url);

        await using (var scope = api.Db())
        {
            var user = await scope.Context.Users.SingleAsync(entry => entry.Email == email);
            Assert.Null(user.PasswordSetAt);
            Assert.True(await scope.Context.PlatformAdmins.AnyAsync(admin => admin.UserId == user.Id && admin.Active && admin.CreatedByUserId == null));
        }

        await ResetPasswordAsync(url, "clave-nueva-123", HttpStatusCode.NoContent);
        await ResetPasswordAsync(url, "otra-clave-123", HttpStatusCode.BadRequest);
        await LoginAsync(Platform(), email, "clave-nueva-123", HttpStatusCode.OK);
        await LoginAsync(Clinic(), email, "clave-nueva-123", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task El_comando_no_usa_el_correo_de_alguien_del_personal_de_una_clinica()
    {
        var (code, output) = await RunAsync("create", "--email", "recepcion@clinica.com", "--name", "Recepción");
        Assert.Equal(1, code);
        Assert.Contains(PlatformAccounts.ClinicStaffEmail, output);
        Assert.DoesNotContain("restablecer-contrasena", output);
        await using var scope = api.Db();
        Assert.False(await scope.Context.PlatformAdmins.AnyAsync(admin => scope.Context.Users.Any(user => user.Id == admin.UserId && user.Email == "recepcion@clinica.com")));
    }

    [Fact]
    public async Task El_enlace_nuevo_del_comando_anula_el_anterior()
    {
        var email = $"valo.{Guid.NewGuid():N}@valo.test";
        var first = LinkIn((await RunAsync("create", "--email", email, "--name", "Cuenta Nueva")).Output);
        var (code, output) = await RunAsync("password-link", "--email", email);
        Assert.Equal(0, code);

        await ResetPasswordAsync(first, "clave-nueva-123", HttpStatusCode.BadRequest);
        await ResetPasswordAsync(LinkIn(output), "clave-nueva-123", HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task El_comando_lista_las_cuentas_y_explica_su_uso()
    {
        var (listCode, list) = await RunAsync("list");
        Assert.Equal(0, listCode);
        Assert.Contains(PlatformEmail, list);

        Assert.Equal(2, (await RunAsync("borrar")).Code);
        Assert.Equal(2, (await RunAsync("create", "--email", "sin-nombre@valo.test")).Code);
        Assert.Equal(1, (await RunAsync("password-link", "--email", "nadie@valo.test")).Code);
    }

    // ───────────── Las cuentas desde la plataforma ─────────────

    [Fact]
    public async Task Invitar_devuelve_el_enlace_para_copiar_y_no_acepta_correos_del_personal_ni_repetidos()
    {
        using var client = Platform(await PlatformTokenAsync());
        var email = $"valo.{Guid.NewGuid():N}@valo.test";
        var created = await client.PostJson("/api/platform/admins", new { email, name = "Cuenta Invitada" }, HttpStatusCode.Created);
        Assert.False(created!["admin"]!["passwordSet"]!.GetValue<bool>());
        await ResetPasswordAsync(created["passwordLink"].Str("url"), "clave-nueva-123", HttpStatusCode.NoContent);
        await LoginAsync(Platform(), email, "clave-nueva-123", HttpStatusCode.OK);

        var staff = await client.PostJson("/api/platform/admins", new { email = "medico@clinica.com", name = "Médico" }, HttpStatusCode.Conflict);
        Assert.Equal(PlatformAccounts.ClinicStaffEmail, staff.Str("title"));
        await client.PostJson("/api/platform/admins", new { email, name = "Otra vez" }, HttpStatusCode.Conflict);
        var list = await client.GetJson("/api/platform/admins");
        Assert.Contains(list!.AsArray(), entry => entry.Str("email") == email);
    }

    [Fact]
    public async Task El_enlace_para_otra_cuenta_anula_el_anterior_y_cierra_sus_sesiones_pero_no_sirve_para_la_propia()
    {
        var (email, password) = await NewPlatformAccountAsync();
        await LoginAsync(Platform(), email, password, HttpStatusCode.OK);
        var userId = await UserIdAsync(email);
        using var client = Platform(await PlatformTokenAsync());

        var link = await client.PostJson($"/api/platform/admins/{userId}/password-link", null, HttpStatusCode.OK);
        Assert.StartsWith("http://localhost:5174/restablecer-contrasena?token=", link.Str("url"));
        await using (var scope = api.Db())
        {
            Assert.False(await scope.Context.RefreshTokens.AnyAsync(entry => entry.UserId == userId && entry.RevokedAt == null));
        }

        var self = await UserIdAsync(PlatformEmail);
        await client.PostJson($"/api/platform/admins/{self}/password-link", null, HttpStatusCode.Conflict);
        await client.PatchJson($"/api/platform/admins/{self}", new { active = false }, HttpStatusCode.Conflict);
        await client.PostJson($"/api/platform/admins/{Guid.NewGuid()}/password-link", null, HttpStatusCode.NotFound);
    }

    // ───────────── P5: la plataforma y las clínicas no se mezclan ─────────────

    [Fact]
    public async Task El_personal_de_una_clinica_no_puede_usar_el_correo_de_una_cuenta_de_plataforma()
    {
        var admin = await api.As("admin");
        var error = await admin.PostJson("/api/users", new
        {
            name = "Cuenta de plataforma", email = PlatformEmail, role = Roles.Recepcion, firstName = "Cuenta", lastName = "Plataforma",
        }, HttpStatusCode.BadRequest);
        Assert.True(error.HasError("email"));
        Assert.Equal(PlatformAccounts.EmailNotAllowed, error!["errors"]!["email"]![0]!.GetValue<string>());

        await api.Anonymous().PostJson("/api/auth/access-requests", new
        {
            fullName = "Cuenta Plataforma", firstName = "Cuenta", lastName = "Plataforma", email = PlatformEmail, institutionCode = "demo",
        }, HttpStatusCode.Accepted);
        await using var scope = api.Db();
        Assert.False(await scope.Context.AccessRequests.AnyAsync(entry => entry.Email == PlatformEmail));
    }

    // ───────────── Sin correo (P18) ─────────────

    [Fact]
    public async Task Con_correo_la_recuperacion_esta_disponible()
    {
        var options = await api.Anonymous().GetJson("/api/auth/options");
        Assert.True(options!["passwordRecovery"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Sin_correo_la_recuperacion_no_esta_disponible_y_no_crea_enlaces()
    {
        await using var noEmail = api.WithWebHostBuilder(builder => builder.UseSetting("Messaging:Email:Provider", ""));
        using var client = noEmail.CreateClient();
        var options = await client.GetJson("/api/auth/options");
        Assert.False(options!["passwordRecovery"]!.GetValue<bool>());

        var userId = await UserIdAsync("recepcion@clinica.com");
        int before;
        await using (var scope = api.Db()) before = await scope.Context.PasswordResetTokens.CountAsync(entry => entry.UserId == userId);
        await client.PostJson("/api/auth/password-recovery", new { identifier = "recepcion@clinica.com" }, HttpStatusCode.Accepted);
        await using (var scope = api.Db())
        {
            Assert.Equal(before, await scope.Context.PasswordResetTokens.CountAsync(entry => entry.UserId == userId));
        }
    }

    // ───────────── Ayudas ─────────────

    private HttpClient Clinic(string? token = null)
    {
        var client = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private HttpClient Platform(string? token = null)
    {
        var client = Clinic(token);
        client.DefaultRequestHeaders.Add(Surfaces.Header, Surfaces.Plataforma);
        return client;
    }

    private static Task<JsonNode?> LoginAsync(HttpClient client, string identifier, string password, HttpStatusCode expected) =>
        client.PostJson("/api/auth/login", new { identifier, password }, expected);

    private async Task<string> PlatformTokenAsync() =>
        (await LoginAsync(Platform(), PlatformEmail, PlatformPassword, HttpStatusCode.OK)).Str("accessToken");

    private async Task<string> ClinicTokenAsync() =>
        (await LoginAsync(Clinic(), "admin@clinica.com", "admin123", HttpStatusCode.OK)).Str("accessToken");

    /// <summary>Una cuenta de plataforma nueva, con su contraseña ya elegida.</summary>
    private async Task<(string Email, string Password)> NewPlatformAccountAsync()
    {
        var email = $"valo.{Guid.NewGuid():N}@valo.test";
        var link = LinkIn((await RunAsync("create", "--email", email, "--name", "Cuenta Nueva")).Output);
        await ResetPasswordAsync(link, "clave-nueva-123", HttpStatusCode.NoContent);
        return (email, "clave-nueva-123");
    }

    private async Task<(int Code, string Output)> RunAsync(params string[] args)
    {
        using var output = new StringWriter();
        var code = await PlatformCommands.RunAsync(api.Services, [PlatformCommands.Name, .. args], output);
        return (code, output.ToString());
    }

    private static string LinkIn(string output) =>
        output.Split('\n').Select(line => line.Trim()).Single(line => line.Contains("/restablecer-contrasena?token="));

    private Task<JsonNode?> ResetPasswordAsync(string url, string password, HttpStatusCode expected) =>
        api.Anonymous().PostJson("/api/auth/password-reset", new { token = url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..], password }, expected);

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var scope = api.Db();
        return await scope.Context.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
    }

    private static async Task<HttpResponseMessage> RefreshAsync(HttpClient client, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        request.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={cookie}");
        return await client.SendAsync(request);
    }

    private static string RefreshCookie(HttpResponseMessage response)
    {
        var header = response.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith(AuthController.RefreshCookieName + "="));
        return Uri.UnescapeDataString(header[(AuthController.RefreshCookieName.Length + 1)..header.IndexOf(';')]);
    }
}
