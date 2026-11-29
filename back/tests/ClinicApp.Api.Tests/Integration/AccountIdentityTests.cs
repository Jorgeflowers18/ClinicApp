using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// ADM-01: nombre de usuario, inicio de sesión y recuperación con usuario o correo, estados de la cuenta
/// (pendiente, activa, inactiva y bloqueada) y "Restablecer acceso". Las pruebas crean sus propias cuentas.
/// </summary>
[Collection(ApiCollection.Name)]
public class AccountIdentityTests(ApiFactory api)
{
    private const string Password = "contrasena-segura-1";
    private const string InvalidCredentials = "Correo, usuario o contraseña incorrectos";

    // ───────────── Inicio de sesión ─────────────

    [Fact]
    public async Task Inicia_sesion_con_correo_con_usuario_y_sin_distinguir_mayusculas()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var (user, email) = await CreateWithPasswordAsync(admin, username: username.ToUpperInvariant());
        Assert.Equal(username, user.Str("username"));

        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(new { identifier = email, password = Password })).Status);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(new { identifier = username, password = Password })).Status);
        var upper = await LoginAsync(new { identifier = $"  {username.ToUpperInvariant()} ", password = Password });
        Assert.Equal(HttpStatusCode.OK, upper.Status);
        Assert.Equal(username, upper.Body!["user"].Str("username"));

        // Compatibilidad: el campo "email" de antes sigue funcionando.
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(new { email, password = Password })).Status);
    }

    [Fact]
    public async Task Usuario_inexistente_o_contrasena_mala_responden_lo_mismo()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        await CreateWithPasswordAsync(admin, username: username);

        var unknown = await LoginAsync(new { identifier = UniqueUsername(), password = Password });
        var wrong = await LoginAsync(new { identifier = username, password = "otra-contrasena" });

        Assert.Equal(HttpStatusCode.Unauthorized, unknown.Status);
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.Status);
        Assert.Equal(InvalidCredentials, unknown.Body.Str("title"));
        Assert.Equal(InvalidCredentials, wrong.Body.Str("title"));
    }

    [Fact]
    public async Task Sin_identificador_responde_400()
    {
        var response = await LoginAsync(new { password = Password });
        Assert.Equal(HttpStatusCode.BadRequest, response.Status);
        Assert.True(response.Body.HasError("identifier"));
    }

    // ───────────── Recuperar la contraseña ─────────────

    [Fact]
    public async Task Recuperar_con_el_usuario_genera_el_enlace_y_uno_inexistente_responde_igual()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var (user, _) = await CreateWithPasswordAsync(admin, username: username);
        var before = await OpenResetLinksAsync(user.Id());

        await api.Anonymous().PostJson("/api/auth/password-recovery", new { identifier = username.ToUpperInvariant() }, HttpStatusCode.Accepted);
        Assert.Equal(before + 1, await OpenResetLinksAsync(user.Id()));

        var total = await AllResetLinksAsync();
        await api.Anonymous().PostJson("/api/auth/password-recovery", new { identifier = UniqueUsername() }, HttpStatusCode.Accepted);
        Assert.Equal(total, await AllResetLinksAsync());
    }

    // ───────────── Nombre de usuario al crear y editar ─────────────

    [Fact]
    public async Task Usuario_repetido_sin_distinguir_mayusculas_responde_409_en_su_campo()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var (user, _) = await CreateWithPasswordAsync(admin, username: username);

        var duplicate = await admin.PostJson("/api/users", NewUser(username: username.ToUpperInvariant()), HttpStatusCode.Conflict);
        Assert.True(duplicate.HasError("username"));
        Assert.Equal("Este nombre de usuario ya está en uso", duplicate.Str("title"));

        // Al editar otra cuenta con el mismo usuario, también.
        var other = (await admin.PostJson("/api/users", NewUser(), HttpStatusCode.Created))!["user"];
        var edit = await admin.PutJson($"/api/users/{other.Id()}", Edit(other, username: username), HttpStatusCode.Conflict);
        Assert.True(edit.HasError("username"));

        // Guardar la misma cuenta con su propio usuario no choca.
        await admin.PutJson($"/api/users/{user.Id()}", Edit(user, username: username), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Altas_simultaneas_con_el_mismo_usuario_crean_solo_una_y_las_demas_responden_409()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();

        // Mayúsculas distintas a propósito: todas son el mismo usuario.
        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(index =>
            admin.PostAsync("/api/users", JsonContent.Create(NewUser(username: index % 2 == 0 ? username : username.ToUpperInvariant()), options: HttpHelpers.Json))));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        foreach (var conflict in responses.Where(response => response.StatusCode == HttpStatusCode.Conflict))
        {
            Assert.True((await conflict.JsonAsync()).HasError("username"));
        }

        await using var scope = api.Db();
        Assert.Equal(1, await scope.Context.Users.CountAsync(user => user.Username == username));
    }

    [Fact]
    public async Task Ediciones_simultaneas_hacia_el_mismo_usuario_dejan_solo_una()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var users = new List<JsonNode>();
        for (var i = 0; i < 6; i++) users.Add((await admin.PostJson("/api/users", NewUser(), HttpStatusCode.Created))!["user"]!);

        var responses = await Task.WhenAll(users.Select(user =>
            admin.PutAsync($"/api/users/{user.Id()}", JsonContent.Create(Edit(user, username: username), options: HttpHelpers.Json))));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task La_base_no_acepta_un_usuario_en_mayusculas_aunque_se_escriba_sin_la_API()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var user = (await admin.PostJson("/api/users", NewUser(username: username), HttpStatusCode.Created))!["user"];

        await using var scope = api.Db();
        var error = await Assert.ThrowsAnyAsync<Exception>(() => scope.Context.Database.ExecuteSqlAsync(
            $"UPDATE users SET username = {username.ToUpperInvariant()} WHERE id = {user.Id()}"));
        Assert.Contains("ck_users_username_lowercase", error.Message);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("1abc")]
    [InlineData("con espacio")]
    [InlineData("support")]
    public async Task Usuario_con_formato_invalido_o_reservado_responde_400(string username)
    {
        var admin = await api.As("admin");
        var response = await admin.PostJson("/api/users", NewUser(username: username), HttpStatusCode.BadRequest);
        Assert.True(response.HasError("username"));
    }

    [Fact]
    public async Task Al_editar_sin_usuario_se_conserva_y_con_vacio_se_quita()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var user = (await admin.PostJson("/api/users", NewUser(username: username), HttpStatusCode.Created))!["user"];

        // Sin "username" (por ejemplo, quien solo cambia el nombre): se conserva.
        var body = Edit(user);
        body.Remove("username");
        body["name"] = "Nombre Cambiado";
        var kept = await admin.PutJson($"/api/users/{user.Id()}", body, HttpStatusCode.OK);
        Assert.Equal(username, kept.Str("username"));

        var removed = await admin.PutJson($"/api/users/{user.Id()}", Edit(kept, username: ""), HttpStatusCode.OK);
        Assert.Null(removed!["username"]?.GetValue<string>());
    }

    // ───────────── Disponibilidad ─────────────

    [Fact]
    public async Task Disponibilidad_del_usuario()
    {
        var admin = await api.As("admin");
        var username = UniqueUsername();
        var (user, email) = await CreateWithPasswordAsync(admin, username: username);

        var free = await admin.GetJson($"/api/users/username-availability?username={UniqueUsername()}");
        Assert.True(free!["available"]!.GetValue<bool>());
        Assert.Null(free["message"]?.GetValue<string>());

        var taken = await admin.GetJson($"/api/users/username-availability?username={username.ToUpperInvariant()}");
        Assert.False(taken!["available"]!.GetValue<bool>());
        Assert.Equal("Este nombre de usuario ya está en uso", taken.Str("message"));

        var own = await admin.GetJson($"/api/users/username-availability?username={username}&excludeUserId={user.Id()}");
        Assert.True(own!["available"]!.GetValue<bool>());

        var invalid = await admin.GetJson("/api/users/username-availability?username=ab");
        Assert.False(invalid!["available"]!.GetValue<bool>());
        Assert.Equal("Utiliza al menos 3 caracteres.", invalid.Str("message"));

        // Quien no es admin también puede consultarla (Mi perfil): su propia cuenta queda excluida siempre.
        var self = await ClientAsync(email);
        var mine = await self.GetJson($"/api/users/username-availability?username={username}");
        Assert.True(mine!["available"]!.GetValue<bool>());
        var seed = await self.GetJson($"/api/users/username-availability?username=admin&excludeUserId={Guid.NewGuid()}");
        Assert.False(seed!["available"]!.GetValue<bool>());

        await api.Anonymous().GetJson("/api/users/username-availability?username=abc", HttpStatusCode.Unauthorized);
    }

    // ───────────── Estados de la cuenta ─────────────

    [Fact]
    public async Task Queda_pendiente_hasta_que_usa_el_enlace()
    {
        var admin = await api.As("admin");
        var created = await admin.PostJson("/api/users", NewUser(), HttpStatusCode.Created);
        var user = created!["user"];
        Assert.Equal("pending", user.Str("status"));
        Assert.True(user!["active"]!.GetValue<bool>());
        Assert.Null(user["passwordSetAt"]?.GetValue<DateTime>());

        await SetPasswordAsync(created["passwordLink"].Str("url"), HttpStatusCode.NoContent);

        var listed = (await admin.GetJson("/api/users"))!.AsArray().Single(item => item.Id() == user.Id());
        Assert.Equal("active", listed.Str("status"));
        Assert.NotNull(listed!["passwordSetAt"]?.GetValue<DateTime>());

        // Las cuentas sembradas ya tienen contraseña.
        var seed = (await admin.GetJson("/api/users"))!.AsArray().Single(item => item.Str("email") == "admin@clinica.com");
        Assert.Equal("active", seed.Str("status"));
        Assert.Equal("admin", seed.Str("username"));
    }

    [Fact]
    public async Task Bloquear_cierra_las_sesiones_y_no_deja_entrar_ni_generar_enlaces()
    {
        var admin = await api.As("admin");
        var (user, email) = await CreateWithPasswordAsync(admin);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(new { identifier = email, password = Password })).Status);
        Assert.True(await OpenSessionsAsync(user.Id()) > 0);

        var blocked = await admin.PutJson($"/api/users/{user.Id()}", Edit(user, status: "blocked"), HttpStatusCode.OK);
        Assert.Equal("blocked", blocked.Str("status"));
        Assert.False(blocked!["active"]!.GetValue<bool>());
        Assert.Equal(0, await OpenSessionsAsync(user.Id()));

        var login = await LoginAsync(new { identifier = email, password = Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.Status);
        Assert.Equal("Tu cuenta está bloqueada", login.Body.Str("title"));

        var link = await admin.PostJson($"/api/users/{user.Id()}/password-link", null, HttpStatusCode.Conflict);
        Assert.True(link.HasError("active"));

        // Desbloquear vuelve a dejarla entrar.
        await admin.PutJson($"/api/users/{user.Id()}", Edit(blocked, status: "active"), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(new { identifier = email, password = Password })).Status);
    }

    [Fact]
    public async Task Inactiva_por_estado_responde_403_desactivada()
    {
        var admin = await api.As("admin");
        var (user, email) = await CreateWithPasswordAsync(admin);

        var inactive = await admin.PutJson($"/api/users/{user.Id()}", Edit(user, status: "inactive"), HttpStatusCode.OK);
        Assert.Equal("inactive", inactive.Str("status"));

        var login = await LoginAsync(new { identifier = email, password = Password });
        Assert.Equal(HttpStatusCode.Forbidden, login.Status);
        Assert.Equal("Tu cuenta está desactivada", login.Body.Str("title"));

        var invalid = await admin.PutJson($"/api/users/{user.Id()}", Edit(inactive, status: "pending"), HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("status"));
    }

    [Fact]
    public async Task El_admin_no_puede_bloquearse()
    {
        var admin = await api.As("admin");
        var me = (await admin.GetJson("/api/auth/me"))!;
        var body = new Dictionary<string, object?>
        {
            ["name"] = me.Str("name"), ["email"] = me.Str("email"), ["role"] = "admin", ["professionalId"] = null, ["status"] = "blocked",
        };

        var response = await admin.PutJson($"/api/users/{me.Id()}", body, HttpStatusCode.Conflict);
        Assert.True(response.HasError("status"));
        Assert.Equal("No puedes bloquear tu propia cuenta", response.Str("title"));
    }

    [Fact]
    public async Task El_ultimo_admin_no_se_puede_bloquear()
    {
        var admin = await api.As("admin");
        var seedAdmin = (await admin.GetJson("/api/auth/me"))!;
        var (other, email) = await CreateWithPasswordAsync(admin, role: "admin");
        var otherClient = await ClientAsync(email);

        // Se le quita el rol, pero su token (con rol admin) sigue valiendo: no puede bloquear al único admin.
        await admin.PutJson($"/api/users/{other.Id()}", Edit(other, role: "recepcion"), HttpStatusCode.OK);
        var body = new Dictionary<string, object?>
        {
            ["name"] = seedAdmin.Str("name"), ["email"] = seedAdmin.Str("email"), ["role"] = "admin", ["professionalId"] = null, ["status"] = "blocked",
        };
        // Desde ADM-03 el rol base se lee de la base: ya no es admin, y no gestiona cuentas de admin.
        await otherClient.PutJson($"/api/users/{seedAdmin.Id()}", body, HttpStatusCode.Forbidden);
        Assert.Equal("active", (await admin.GetJson("/api/users"))!.AsArray().Single(item => item.Id() == seedAdmin.Id()).Str("status"));
    }

    // ───────────── Restablecer acceso ─────────────

    [Fact]
    public async Task Restablecer_acceso_cierra_las_sesiones_y_un_enlace_normal_no()
    {
        var admin = await api.As("admin");
        var (user, email) = await CreateWithPasswordAsync(admin);
        await LoginAsync(new { identifier = email, password = Password });
        var sessions = await OpenSessionsAsync(user.Id());
        Assert.True(sessions > 0);

        await admin.PostJson($"/api/users/{user.Id()}/password-link", new { revokeSessions = false }, HttpStatusCode.OK);
        Assert.Equal(sessions, await OpenSessionsAsync(user.Id()));

        var link = await admin.PostJson($"/api/users/{user.Id()}/password-link", new { revokeSessions = true }, HttpStatusCode.OK);
        Assert.Contains("/restablecer-contrasena?token=", link.Str("url"));
        Assert.Equal(0, await OpenSessionsAsync(user.Id()));
    }

    // ───────────── Mi perfil ─────────────

    [Fact]
    public async Task Cambiar_mi_usuario_desde_mi_perfil()
    {
        var admin = await api.As("admin");
        var (_, email) = await CreateWithPasswordAsync(admin, role: "medico");
        var self = await ClientAsync(email);
        var username = UniqueUsername();

        var updated = await self.PutJson("/api/auth/me/username", new { username = username.ToUpperInvariant() }, HttpStatusCode.OK);
        Assert.Equal(username, updated.Str("username"));
        Assert.Equal(username, (await self.GetJson("/api/auth/me")).Str("username"));
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(new { identifier = username, password = Password })).Status);

        var taken = await self.PutJson("/api/auth/me/username", new { username = "admin" }, HttpStatusCode.Conflict);
        Assert.True(taken.HasError("username"));

        var invalid = await self.PutJson("/api/auth/me/username", new { username = "x" }, HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("username"));

        var removed = await self.PutJson("/api/auth/me/username", new { username = "" }, HttpStatusCode.OK);
        Assert.Null(removed!["username"]?.GetValue<string>());
    }

    // ───────────── Ayudantes ─────────────

    private static string UniqueUsername() => $"usr{TestData.Next()}";

    private static Dictionary<string, object?> NewUser(string role = "recepcion", string? username = null) => new()
    {
        ["name"] = $"Usuario Prueba {TestData.Next()}",
        ["email"] = $"cuenta{TestData.Next()}@clinica.com",
        ["role"] = role,
        ["professionalId"] = null,
        ["username"] = username,
    };

    /// <summary>El cuerpo del PUT a partir de una cuenta, con los cambios pedidos.</summary>
    private static Dictionary<string, object?> Edit(JsonNode? user, string? role = null, string? status = null, string? username = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["name"] = user.Str("name"),
            ["email"] = user.Str("email"),
            ["role"] = role ?? user.Str("role"),
            ["professionalId"] = null,
            ["username"] = username ?? user!["username"]?.GetValue<string>(),
        };
        if (status is not null) body["status"] = status;
        return body;
    }

    private async Task<(JsonNode User, string Email)> CreateWithPasswordAsync(HttpClient admin, string role = "recepcion", string? username = null)
    {
        var created = await admin.PostJson("/api/users", NewUser(role, username), HttpStatusCode.Created);
        await SetPasswordAsync(created!["passwordLink"].Str("url"), HttpStatusCode.NoContent);
        return (created["user"]!, created["user"].Str("email"));
    }

    private async Task SetPasswordAsync(string link, HttpStatusCode expected)
    {
        var token = Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
        await api.Anonymous().PostJson("/api/auth/password-reset", new { token, password = Password }, expected);
    }

    private async Task<(HttpStatusCode Status, JsonNode? Body)> LoginAsync(object body)
    {
        var response = await api.Anonymous().PostAsJsonAsync("/api/auth/login", body);
        return (response.StatusCode, await response.JsonAsync());
    }

    /// <summary>Cliente con la sesión de una cuenta creada en la prueba.</summary>
    private async Task<HttpClient> ClientAsync(string email)
    {
        var login = await LoginAsync(new { identifier = email, password = Password });
        Assert.Equal(HttpStatusCode.OK, login.Status);
        var client = api.Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Body.Str("accessToken"));
        return client;
    }

    private async Task<int> OpenSessionsAsync(Guid userId)
    {
        await using var scope = api.Db();
        return await scope.Context.RefreshTokens.CountAsync(token => token.UserId == userId && token.RevokedAt == null);
    }

    private async Task<int> OpenResetLinksAsync(Guid userId)
    {
        await using var scope = api.Db();
        return await scope.Context.PasswordResetTokens.CountAsync(token => token.UserId == userId && token.UsedAt == null);
    }

    private async Task<int> AllResetLinksAsync()
    {
        await using var scope = api.Db();
        return await scope.Context.PasswordResetTokens.CountAsync();
    }
}
