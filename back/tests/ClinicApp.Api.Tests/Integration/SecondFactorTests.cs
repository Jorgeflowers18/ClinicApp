using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Platform;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// PL-02: el segundo factor de las cuentas de plataforma. En las pruebas (Development) no es obligatorio, como en
/// desarrollo; las que lo exigen usan una API con <c>Platform:RequireSecondFactor=true</c>, como producción. Los códigos
/// se calculan con el secreto que devuelve la configuración y la hora real: cada cuenta usa como mucho dos códigos
/// seguidos (el del paso actual y el del siguiente), porque un código no sirve dos veces.
/// </summary>
[Collection(ApiCollection.Name)]
public class SecondFactorTests(ApiFactory api)
{
    private static readonly Lock RequiredLock = new();
    private static WebApplicationFactory<Program>? _required;

    /// <summary>La API con el segundo factor obligatorio, como en producción. La libera la API de las pruebas.</summary>
    private WebApplicationFactory<Program> Required
    {
        get
        {
            lock (RequiredLock)
            {
                return _required ??= api.WithWebHostBuilder(builder => builder.UseSetting("Platform:RequireSecondFactor", "true"));
            }
        }
    }

    // ───────────── La primera vez ─────────────

    [Fact]
    public async Task Sin_segundo_factor_la_contrasena_no_abre_sesion_y_pide_configurarlo()
    {
        var (email, password) = await NewAccountAsync();
        var response = await Platform(Required).PostAsJsonAsync("/api/auth/login", new { identifier = email, password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var login = await response.JsonAsync();
        Assert.True(login["requiresSecondFactorSetup"]!.GetValue<bool>());
        Assert.False(login["requiresSecondFactor"]!.GetValue<bool>());
        Assert.Null(login["accessToken"]);

        // El pase no es un token de acceso.
        await Platform(Required, login.Str("secondFactorToken")).GetJson("/api/auth/me", HttpStatusCode.Unauthorized);
        // Sin configurarlo, no hay código que valga.
        await Platform(Required).PostJson("/api/auth/login/second-factor",
            new { secondFactorToken = login.Str("secondFactorToken"), code = "123456" }, HttpStatusCode.Conflict);

        var setup = await Platform(Required).PostJson("/api/auth/platform/totp/setup", new { secondFactorToken = login.Str("secondFactorToken") }, HttpStatusCode.OK);
        Assert.StartsWith($"otpauth://totp/ClinicApp%20%28VALO%29:{Uri.EscapeDataString(email)}?secret={setup.Str("secret")}&", setup.Str("otpAuthUri"));
        await using (var scope = api.Db())
        {
            var user = await scope.Context.Users.SingleAsync(entry => entry.Email == email);
            Assert.NotNull(user.TotpSecret);
            Assert.DoesNotContain(setup.Str("secret"), user.TotpSecret); // cifrado
            Assert.Null(user.TotpEnabledAt);
        }

        var confirmed = await Platform(Required).PostJson("/api/auth/platform/totp/confirm",
            new { secondFactorToken = login.Str("secondFactorToken"), code = Code(setup.Str("secret")) }, HttpStatusCode.OK);
        var codes = confirmed!["recoveryCodes"]!.AsArray().Select(code => code!.GetValue<string>()).ToArray();
        Assert.Equal(10, codes.Length);
        Assert.Equal(10, codes.Distinct().Count());
        Assert.All(codes, code => Assert.Matches("^[a-z2-9]{4}-[a-z2-9]{4}$", code));
        Assert.Equal(10, confirmed["user"]!["recoveryCodesLeft"]!.GetValue<int>());

        var me = await Platform(Required, confirmed.Str("accessToken")).GetJson("/api/auth/me");
        Assert.True(me!["platform"]!.GetValue<bool>());
        var list = await Platform(Required, confirmed.Str("accessToken")).GetJson("/api/platform/admins");
        Assert.True(list!.AsArray().Single(entry => entry.Str("email") == email)!["secondFactorEnabled"]!.GetValue<bool>());
        await using (var scope = api.Db())
        {
            Assert.Equal(10, await scope.Context.UserRecoveryCodes.CountAsync(code => scope.Context.Users.Any(user => user.Id == code.UserId && user.Email == email)));
        }
    }

    [Fact]
    public async Task Un_codigo_equivocado_no_confirma_y_con_el_segundo_factor_configurado_no_se_puede_configurar_otra_vez()
    {
        var (email, password) = await NewAccountAsync();
        var pass = (await LoginAsync(Required, email, password)).Str("secondFactorToken");
        var setup = await Platform(Required).PostJson("/api/auth/platform/totp/setup", new { secondFactorToken = pass }, HttpStatusCode.OK);

        var wrong = await Platform(Required).PostJson("/api/auth/platform/totp/confirm", new { secondFactorToken = pass, code = Wrong(setup.Str("secret")) }, HttpStatusCode.Unauthorized);
        Assert.Equal(SecondFactorService.InvalidCode, wrong.Str("title"));
        await Platform(Required).PostJson("/api/auth/platform/totp/confirm", new { secondFactorToken = pass, code = Code(setup.Str("secret")) }, HttpStatusCode.OK);

        var again = (await LoginAsync(Required, email, password)).Str("secondFactorToken");
        await Platform(Required).PostJson("/api/auth/platform/totp/setup", new { secondFactorToken = again }, HttpStatusCode.Conflict);
    }

    // ───────────── El login con el segundo factor ─────────────

    [Fact]
    public async Task Con_el_segundo_factor_configurado_se_pide_el_codigo_aunque_no_sea_obligatorio_y_no_sirve_dos_veces()
    {
        var account = await EnrollAsync();
        // La API de las pruebas no lo exige (como desarrollo), pero la cuenta lo tiene: se pide igual.
        var login = await LoginAsync(api, account.Email, account.Password);
        Assert.True(login!["requiresSecondFactor"]!.GetValue<bool>());
        Assert.Null(login["accessToken"]);

        var code = Code(account.Secret, offset: 1);
        var session = await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = login.Str("secondFactorToken"), code }, HttpStatusCode.OK);
        Assert.True(session!["user"]!["platform"]!.GetValue<bool>());
        await Platform(api, session.Str("accessToken")).GetJson("/api/platform/admins", HttpStatusCode.OK);

        var reuse = await LoginAsync(api, account.Email, account.Password);
        var rejected = await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = reuse.Str("secondFactorToken"), code }, HttpStatusCode.Unauthorized);
        Assert.Equal(SecondFactorService.InvalidCode, rejected.Str("title"));
    }

    [Fact]
    public async Task Cinco_codigos_equivocados_anulan_el_pase()
    {
        var account = await EnrollAsync();
        var pass = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        for (var attempt = 1; attempt <= SecondFactorService.MaxFailures; attempt++)
        {
            var error = await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = pass, code = Wrong(account.Secret) }, HttpStatusCode.Unauthorized);
            Assert.Equal(attempt < SecondFactorService.MaxFailures ? SecondFactorService.InvalidCode : SecondFactorService.TooManyFailures, error.Str("title"));
        }

        var expired = await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = pass, code = Code(account.Secret, 1) }, HttpStatusCode.Unauthorized);
        Assert.Equal(SecondFactorService.PassExpired, expired.Str("title"));
        // Con la contraseña otra vez, sí.
        var again = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = again, code = Code(account.Secret, 1) }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Solo_vale_el_ultimo_pase()
    {
        var account = await EnrollAsync();
        var first = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        var second = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");

        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = first, code = Code(account.Secret, 1) }, HttpStatusCode.Unauthorized);
        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = second, code = Code(account.Secret, 1) }, HttpStatusCode.OK);
        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = "no-es-un-pase", code = "123456" }, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Cada_codigo_de_respaldo_sirve_una_vez()
    {
        var account = await EnrollAsync();
        var pass = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        var session = await Platform(api).PostJson("/api/auth/login/second-factor",
            new { secondFactorToken = pass, recoveryCode = account.RecoveryCodes[0].ToUpperInvariant() }, HttpStatusCode.OK);
        Assert.Equal(9, session!["user"]!["recoveryCodesLeft"]!.GetValue<int>());

        var again = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        await Platform(api).PostJson("/api/auth/login/second-factor",
            new { secondFactorToken = again, recoveryCode = account.RecoveryCodes[0] }, HttpStatusCode.Unauthorized);
        // Ni el código de la app y el de respaldo a la vez, ni ninguno.
        await Platform(api).PostJson("/api/auth/login/second-factor",
            new { secondFactorToken = again, code = "123456", recoveryCode = account.RecoveryCodes[1] }, HttpStatusCode.BadRequest);
        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = again }, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_segundo_paso_solo_existe_por_la_plataforma()
    {
        var account = await EnrollAsync();
        var pass = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        using var clinic = api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await clinic.PostJson("/api/auth/login/second-factor", new { secondFactorToken = pass, code = Code(account.Secret, 1) }, HttpStatusCode.NotFound);
        await clinic.PostJson("/api/auth/platform/totp/setup", new { secondFactorToken = pass }, HttpStatusCode.NotFound);
        await clinic.PostJson("/api/auth/platform/totp/confirm", new { secondFactorToken = pass, code = "123456" }, HttpStatusCode.NotFound);
        clinic.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", account.AccessToken);
        await clinic.PostJson("/api/auth/platform/recovery-codes", new { code = "123456" }, HttpStatusCode.NotFound);
    }

    // ───────────── Con la sesión abierta ─────────────

    [Fact]
    public async Task Generar_codigos_nuevos_anula_los_anteriores()
    {
        var account = await EnrollAsync();
        using var session = Platform(api, account.AccessToken);
        var wrong = await session.PostJson("/api/auth/platform/recovery-codes", new { code = Wrong(account.Secret) }, HttpStatusCode.BadRequest);
        Assert.True(wrong.HasError("code"));

        var renewed = await session.PostJson("/api/auth/platform/recovery-codes", new { code = Code(account.Secret, 1) }, HttpStatusCode.OK);
        var codes = renewed!["recoveryCodes"]!.AsArray().Select(code => code!.GetValue<string>()).ToArray();
        Assert.Equal(10, codes.Length);
        Assert.Empty(codes.Intersect(account.RecoveryCodes));

        var pass = (await LoginAsync(api, account.Email, account.Password)).Str("secondFactorToken");
        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = pass, recoveryCode = account.RecoveryCodes[0] }, HttpStatusCode.Unauthorized);
        await Platform(api).PostJson("/api/auth/login/second-factor", new { secondFactorToken = pass, recoveryCode = codes[0] }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cambiar_de_telefono_borra_el_segundo_factor_y_al_entrar_se_configura_de_nuevo()
    {
        var account = await EnrollAsync();
        await Platform(api, account.AccessToken).PostJson("/api/auth/platform/totp/reset", new { code = Code(account.Secret, 1) }, HttpStatusCode.NoContent);

        await using (var scope = api.Db())
        {
            var user = await scope.Context.Users.SingleAsync(entry => entry.Id == account.UserId);
            Assert.Null(user.TotpSecret);
            Assert.Null(user.TotpEnabledAt);
            Assert.False(await scope.Context.UserRecoveryCodes.AnyAsync(code => code.UserId == account.UserId));
        }
        var login = await LoginAsync(Required, account.Email, account.Password);
        Assert.True(login!["requiresSecondFactorSetup"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Otra_cuenta_de_plataforma_o_el_comando_restablecen_el_segundo_factor_y_cierran_las_sesiones()
    {
        var account = await EnrollAsync();
        var devToken = (await LoginAsync(api, UserSeeder.DevelopmentPlatformEmail, "plataforma123")).Str("accessToken");
        using var other = Platform(api, devToken);

        await other.PostJson($"/api/platform/admins/{account.UserId}/reset-second-factor", null, HttpStatusCode.NoContent);
        await using (var scope = api.Db())
        {
            Assert.Null((await scope.Context.Users.SingleAsync(entry => entry.Id == account.UserId)).TotpEnabledAt);
            Assert.False(await scope.Context.RefreshTokens.AnyAsync(entry => entry.UserId == account.UserId && entry.RevokedAt == null));
        }
        var self = await UserIdAsync(UserSeeder.DevelopmentPlatformEmail);
        await other.PostJson($"/api/platform/admins/{self}/reset-second-factor", null, HttpStatusCode.Conflict);
        await other.PostJson($"/api/platform/admins/{Guid.NewGuid()}/reset-second-factor", null, HttpStatusCode.NotFound);

        var second = await EnrollAsync();
        using var output = new StringWriter();
        Assert.Equal(0, await PlatformCommands.RunAsync(api.Services, [PlatformCommands.Name, "reset-second-factor", "--email", second.Email], output));
        await using (var scope = api.Db())
        {
            Assert.Null((await scope.Context.Users.SingleAsync(entry => entry.Id == second.UserId)).TotpEnabledAt);
        }
        Assert.Equal(1, await PlatformCommands.RunAsync(api.Services, [PlatformCommands.Name, "reset-second-factor", "--email", "nadie@valo.test"], TextWriter.Null));
    }

    // ───────────── Ayudas ─────────────

    private sealed record Enrolled(string Email, string Password, Guid UserId, string Secret, string AccessToken, string[] RecoveryCodes);

    /// <summary>Una cuenta de plataforma nueva con el segundo factor configurado (usó el código del paso actual).</summary>
    private async Task<Enrolled> EnrollAsync()
    {
        var (email, password) = await NewAccountAsync();
        var pass = (await LoginAsync(Required, email, password)).Str("secondFactorToken");
        var setup = await Platform(Required).PostJson("/api/auth/platform/totp/setup", new { secondFactorToken = pass }, HttpStatusCode.OK);
        var confirmed = await Platform(Required).PostJson("/api/auth/platform/totp/confirm",
            new { secondFactorToken = pass, code = Code(setup.Str("secret")) }, HttpStatusCode.OK);
        return new Enrolled(email, password, await UserIdAsync(email), setup.Str("secret"), confirmed.Str("accessToken"),
            [.. confirmed!["recoveryCodes"]!.AsArray().Select(code => code!.GetValue<string>())]);
    }

    private async Task<(string Email, string Password)> NewAccountAsync()
    {
        var email = $"valo.{Guid.NewGuid():N}@valo.test";
        using var output = new StringWriter();
        Assert.Equal(0, await PlatformCommands.RunAsync(api.Services, [PlatformCommands.Name, "create", "--email", email, "--name", "Cuenta Nueva"], output));
        var url = output.ToString().Split('\n').Select(line => line.Trim()).Single(line => line.Contains("token="));
        await api.Anonymous().PostJson("/api/auth/password-reset", new { token = url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..], password = "clave-nueva-123" }, HttpStatusCode.NoContent);
        return (email, "clave-nueva-123");
    }

    /// <summary>El código de la app ahora (o el del paso siguiente, con <paramref name="offset"/> 1).</summary>
    private static string Code(string secret, int offset = 0) =>
        Totp.Code(Totp.FromBase32(secret), Totp.StepAt(DateTimeOffset.UtcNow) + offset);

    /// <summary>Un código que no es el de ningún paso cercano.</summary>
    private static string Wrong(string secret)
    {
        var key = Totp.FromBase32(secret);
        var now = Totp.StepAt(DateTimeOffset.UtcNow);
        var valid = Enumerable.Range(-2, 5).Select(offset => Totp.Code(key, now + offset)).ToHashSet();
        return Enumerable.Range(0, 1_000_000).Select(value => value.ToString("000000")).First(code => !valid.Contains(code));
    }

    private static HttpClient Platform(WebApplicationFactory<Program> factory, string? token = null)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        client.DefaultRequestHeaders.Add(Surfaces.Header, Surfaces.Plataforma);
        if (token is not null) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    private static Task<JsonNode?> LoginAsync(WebApplicationFactory<Program> factory, string identifier, string password) =>
        Platform(factory).PostJson("/api/auth/login", new { identifier, password }, HttpStatusCode.OK);

    private async Task<Guid> UserIdAsync(string email)
    {
        await using var scope = api.Db();
        return await scope.Context.Users.Where(user => user.Email == email).Select(user => user.Id).SingleAsync();
    }
}
