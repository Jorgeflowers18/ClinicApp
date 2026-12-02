using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// ADM-02: solicitudes de acceso. El envío público (una sola solicitud abierta por correo), la revisión del admin
/// (estados permitidos, quién y cuándo), crear la cuenta desde la solicitud y vincularla con una cuenta existente.
/// Cada prueba usa correos propios.
/// </summary>
[Collection(ApiCollection.Name)]
public class AccessRequestsTests(ApiFactory api)
{
    // ───────────── Envío público ─────────────

    [Fact]
    public async Task Una_solicitud_nueva_queda_pendiente_con_sus_datos()
    {
        var email = UniqueEmail();
        await SendAsync(email, firstName: " José ", lastName: "Pérez Ruiz", username: "JPerez", message: "Soy la asistente nueva");

        var request = await FindAsync(email);
        Assert.Equal("pending", request.Str("status"));
        Assert.Equal("José", request.Str("firstName"));
        Assert.Equal("Pérez Ruiz", request.Str("lastName"));
        Assert.Equal("José Pérez Ruiz", request.Str("fullName"));
        Assert.Equal("jperez", request.Str("requestedUsername"));
        Assert.Equal("Soy la asistente nueva", request.Str("message"));
        Assert.Null(request["reviewedAt"]?.GetValue<DateTime>());
    }

    [Fact]
    public async Task Sin_nombres_separados_se_toman_del_nombre_completo()
    {
        var email = UniqueEmail();
        await api.Anonymous().PostJson("/api/auth/access-requests", new { email, institutionCode = "demo", fullName = "Ana María Torres" }, HttpStatusCode.Accepted);

        var request = await FindAsync(email);
        Assert.Equal("Ana", request.Str("firstName"));
        Assert.Equal("María Torres", request.Str("lastName"));
    }

    [Fact]
    public async Task El_mismo_correo_actualiza_la_solicitud_abierta_y_la_vuelve_a_pendiente()
    {
        var admin = await api.As("admin");
        var email = UniqueEmail();
        await SendAsync(email, message: "Primera");
        var first = await FindAsync(email);
        await admin.PatchJson($"/api/access-requests/{first.Id()}/status", new { status = "rejected" }, HttpStatusCode.OK);

        // En mayúsculas: es el mismo correo.
        await SendAsync(email.ToUpperInvariant(), message: "Segunda", username: "nuevo.usuario");

        var all = await AllWithEmailAsync(email);
        var request = Assert.Single(all);
        Assert.Equal(first.Id(), request.Id());
        Assert.Equal("pending", request.Str("status"));
        Assert.Equal("Segunda", request.Str("message"));
        Assert.Equal("nuevo.usuario", request.Str("requestedUsername"));
    }

    [Fact]
    public async Task Si_la_anterior_ya_tiene_cuenta_se_crea_una_nueva()
    {
        var admin = await api.As("admin");
        var email = UniqueEmail();
        await SendAsync(email);
        var request = await FindAsync(email);
        await admin.PatchJson($"/api/access-requests/{request.Id()}/status", new { status = "approved" }, HttpStatusCode.OK);
        await admin.PostJson("/api/users", NewUser(email, request.Id()), HttpStatusCode.Created);

        await SendAsync(email, message: "Otra vez");

        var all = await AllWithEmailAsync(email);
        Assert.Equal(2, all.Count);
        Assert.Contains(all, item => item.Str("status") == "created");
        Assert.Contains(all, item => item.Str("status") == "pending" && item.Str("message") == "Otra vez");
    }

    [Fact]
    public async Task Envios_simultaneos_del_mismo_correo_dejan_una_sola_solicitud()
    {
        var email = UniqueEmail();
        var client = api.Anonymous();

        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(index =>
            client.PostAsJsonAsync("/api/auth/access-requests", new { email, institutionCode = "demo", fullName = $"Persona {index}" })));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Accepted, response.StatusCode));
        Assert.Single(await AllWithEmailAsync(email));
    }

    [Fact]
    public async Task Usuario_propuesto_con_formato_invalido_responde_400()
    {
        var response = await api.Anonymous().PostJson("/api/auth/access-requests",
            new { email = UniqueEmail(), fullName = "Persona Prueba", requestedUsername = "1 no vale" }, HttpStatusCode.BadRequest);
        Assert.True(response.HasError("requestedUsername"));
    }

    [Fact]
    public async Task La_respuesta_publica_es_igual_exista_o_no_una_solicitud_o_una_cuenta()
    {
        var client = api.Anonymous();
        var email = UniqueEmail();

        var fresh = await client.PostAsJsonAsync("/api/auth/access-requests", new { email, institutionCode = "demo", fullName = "Persona Prueba" });
        var repeated = await client.PostAsJsonAsync("/api/auth/access-requests", new { email, institutionCode = "demo", fullName = "Persona Prueba" });
        var existingAccount = await client.PostAsJsonAsync("/api/auth/access-requests", new { email = "admin@clinica.com", institutionCode = "demo", fullName = "Persona Prueba" });

        foreach (var response in new[] { fresh, repeated, existingAccount })
        {
            Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public void El_envio_publico_sigue_con_limite_de_intentos()
    {
        var method = typeof(AuthController).GetMethod(nameof(AuthController.CreateAccessRequest))!;
        Assert.Equal(Common.RateLimits.Auth, method.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }

    // ───────────── Listado ─────────────

    [Fact]
    public async Task El_listado_ordena_filtra_y_busca_sin_tildes()
    {
        var admin = await api.As("admin");
        var tag = $"zq{TestData.Next()}";
        var older = $"{tag}.a@clinica.com";
        var newer = $"{tag}.b@clinica.com";
        await SendAsync(older, firstName: "Íñigo", lastName: "Muñoz");
        await SendAsync(newer, firstName: "Otra", lastName: "Persona", username: $"{tag}user");

        var byTag = (await admin.GetJson($"/api/access-requests?search={tag}"))!.AsArray();
        Assert.Equal(new[] { newer, older }, byTag.Select(item => item.Str("email")));

        // Sin tildes y en mayúsculas encuentra "Íñigo Muñoz".
        var accent = (await admin.GetJson("/api/access-requests?search=INIGO MUNOZ"))!.AsArray();
        Assert.Contains(accent, item => item.Str("email") == older);

        // Por el usuario propuesto.
        var byUsername = (await admin.GetJson($"/api/access-requests?search={tag}USER"))!.AsArray();
        Assert.Equal(newer, Assert.Single(byUsername).Str("email"));

        var olderRequest = byTag.Single(item => item.Str("email") == older);
        await admin.PatchJson($"/api/access-requests/{olderRequest.Id()}/status", new { status = "rejected" }, HttpStatusCode.OK);
        var rejected = (await admin.GetJson($"/api/access-requests?status=rejected&search={tag}"))!.AsArray();
        Assert.Equal(older, Assert.Single(rejected).Str("email"));
        // Al cambiar de estado sube al principio (orden por última actualización).
        Assert.Equal(older, (await admin.GetJson($"/api/access-requests?search={tag}"))!.AsArray()[0].Str("email"));

        var unknown = await admin.GetJson("/api/access-requests?status=pendiente", HttpStatusCode.BadRequest);
        Assert.True(unknown.HasError("status"));
    }

    [Theory]
    [InlineData("recepcion")]
    [InlineData("medico")]
    public async Task Solo_admin_revisa_solicitudes(string role)
    {
        var client = await api.As(role);
        var id = Guid.NewGuid();
        await client.GetJson("/api/access-requests", HttpStatusCode.Forbidden);
        await client.PatchJson($"/api/access-requests/{id}/status", new { status = "reviewed" }, HttpStatusCode.Forbidden);
        await client.PostJson($"/api/access-requests/{id}/link", new { userId = Guid.NewGuid() }, HttpStatusCode.Forbidden);
    }

    // ───────────── Estados ─────────────

    [Theory]
    [InlineData("pending", "reviewed")]
    [InlineData("pending", "approved")]
    [InlineData("pending", "rejected")]
    [InlineData("reviewed", "approved")]
    [InlineData("reviewed", "rejected")]
    [InlineData("approved", "rejected")]
    [InlineData("approved", "approved")]
    [InlineData("rejected", "reviewed")]
    public async Task Cambios_de_estado_permitidos(string from, string to)
    {
        var admin = await api.As("admin");
        var id = await RequestInStatusAsync(admin, from);

        var changed = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = to }, HttpStatusCode.OK);
        Assert.Equal(to, changed.Str("status"));
    }

    [Theory]
    [InlineData("reviewed", "reviewed")]
    [InlineData("rejected", "approved")]
    [InlineData("rejected", "rejected")]
    [InlineData("approved", "reviewed")]
    [InlineData("created", "rejected")]
    [InlineData("created", "approved")]
    public async Task Cambios_de_estado_no_permitidos_responden_409(string from, string to)
    {
        var admin = await api.As("admin");
        var id = await RequestInStatusAsync(admin, from);

        var conflict = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = to }, HttpStatusCode.Conflict);
        Assert.True(conflict.HasError("status"));
    }

    [Fact]
    public async Task Created_y_pending_no_se_ponen_a_mano()
    {
        var admin = await api.As("admin");
        var id = await RequestInStatusAsync(admin, "pending");

        foreach (var status in new[] { "created", "pending", "otro" })
        {
            var invalid = await admin.PatchJson($"/api/access-requests/{id}/status", new { status }, HttpStatusCode.BadRequest);
            Assert.True(invalid.HasError("status"));
        }
        await admin.PatchJson($"/api/access-requests/{Guid.NewGuid()}/status", new { status = "reviewed" }, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Queda_registrado_quien_y_cuando_reviso()
    {
        var admin = await api.As("admin");
        var id = await RequestInStatusAsync(admin, "pending");
        var before = DateTime.UtcNow.AddSeconds(-5);

        var reviewed = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = "reviewed" }, HttpStatusCode.OK);

        Assert.Equal("Ana Morales", reviewed.Str("reviewedByName"));
        Assert.True(reviewed!["reviewedAt"]!.GetValue<DateTime>() >= before);
    }

    [Fact]
    public async Task Al_aprobar_se_anota_la_persona_elegida()
    {
        var admin = await api.As("admin");
        var professionalId = await admin.ProfessionalIdAsync();
        var userId = (await admin.PostJson("/api/users", NewUser(UniqueEmail()), HttpStatusCode.Created))!["user"].Id();
        var id = await RequestInStatusAsync(admin, "pending");

        var withUser = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = "approved", suggestedUserId = userId }, HttpStatusCode.OK);
        Assert.Equal(userId.ToString(), withUser.Str("suggestedUserId"));

        // Volver a aprobar cambia la persona: ahora un profesional sin cuenta.
        var withProfessional = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = "approved", suggestedProfessionalId = professionalId }, HttpStatusCode.OK);
        Assert.Equal(professionalId.ToString(), withProfessional.Str("suggestedProfessionalId"));
        Assert.Null(withProfessional!["suggestedUserId"]?.GetValue<string>());
        // Aprobar no vincula: la solicitud sigue sin cuenta.
        Assert.Null(withProfessional["linkedUserId"]?.GetValue<string>());

        var both = await admin.PatchJson($"/api/access-requests/{id}/status",
            new { status = "approved", suggestedUserId = userId, suggestedProfessionalId = professionalId }, HttpStatusCode.BadRequest);
        Assert.True(both.HasError("suggestedUserId"));
        var notApproving = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = "rejected", suggestedUserId = userId }, HttpStatusCode.BadRequest);
        Assert.True(notApproving.HasError("suggestedUserId"));
        var missing = await admin.PatchJson($"/api/access-requests/{id}/status", new { status = "approved", suggestedUserId = Guid.NewGuid() }, HttpStatusCode.BadRequest);
        Assert.True(missing.HasError("suggestedUserId"));
    }

    // ───────────── Crear la cuenta desde la solicitud ─────────────

    [Fact]
    public async Task Crear_la_cuenta_de_una_solicitud_aprobada_la_vincula_en_la_misma_operacion()
    {
        var admin = await api.As("admin");
        var email = UniqueEmail();
        var id = await RequestInStatusAsync(admin, "approved", email);

        var created = await admin.PostJson("/api/users", NewUser(email, id), HttpStatusCode.Created);
        var userId = created!["user"].Id();

        var request = await FindAsync(email);
        Assert.Equal("created", request.Str("status"));
        Assert.Equal(userId.ToString(), request.Str("linkedUserId"));
        Assert.Equal(created["user"].Str("name"), request.Str("linkedUserName"));

        // Una segunda cuenta para la misma solicitud: 409.
        var again = await admin.PostJson("/api/users", NewUser(UniqueEmail(), id), HttpStatusCode.Conflict);
        Assert.True(again.HasError("accessRequestId"));
    }

    [Theory]
    [InlineData("pending")]
    [InlineData("reviewed")]
    [InlineData("rejected")]
    public async Task Sin_aprobar_no_se_crea_la_cuenta(string status)
    {
        var admin = await api.As("admin");
        var email = UniqueEmail();
        var id = await RequestInStatusAsync(admin, status, email);

        var conflict = await admin.PostJson("/api/users", NewUser(email, id), HttpStatusCode.Conflict);
        Assert.True(conflict.HasError("accessRequestId"));

        await using var scope = api.Db();
        Assert.False(await scope.Context.Users.AnyAsync(user => user.Email == email));
        Assert.Equal(status, (await FindAsync(email)).Str("status"));
    }

    [Fact]
    public async Task Si_falla_la_cuenta_la_solicitud_no_cambia()
    {
        var admin = await api.As("admin");
        var email = UniqueEmail();
        var id = await RequestInStatusAsync(admin, "approved", email);

        // El correo ya tiene cuenta: 409 en email, y la solicitud sigue aprobada.
        await admin.PostJson("/api/users", NewUser("admin@clinica.com", id), HttpStatusCode.Conflict);
        Assert.Equal("approved", (await FindAsync(email)).Str("status"));
        await admin.PostJson("/api/users", NewUser($"x{email}", Guid.NewGuid()), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dos_cuentas_simultaneas_para_la_misma_solicitud_crean_solo_una()
    {
        var admin = await api.As("admin");
        var id = await RequestInStatusAsync(admin, "approved");

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ =>
            admin.PostAsync("/api/users", JsonContent.Create(NewUser(UniqueEmail(), id), options: HttpHelpers.Json))));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal(4, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
    }

    // ───────────── Vincular con una cuenta existente ─────────────

    [Fact]
    public async Task Vincular_con_una_cuenta_existente()
    {
        var admin = await api.As("admin");
        var userId = (await admin.PostJson("/api/users", NewUser(UniqueEmail()), HttpStatusCode.Created))!["user"].Id();
        var otherId = (await admin.PostJson("/api/users", NewUser(UniqueEmail()), HttpStatusCode.Created))!["user"].Id();
        var id = await RequestInStatusAsync(admin, "approved");

        var linked = await admin.PostJson($"/api/access-requests/{id}/link", new { userId }, HttpStatusCode.OK);
        Assert.Equal("created", linked.Str("status"));
        Assert.Equal(userId.ToString(), linked.Str("linkedUserId"));

        // Con la misma cuenta, no cambia nada; con otra, 409.
        await admin.PostJson($"/api/access-requests/{id}/link", new { userId }, HttpStatusCode.OK);
        var other = await admin.PostJson($"/api/access-requests/{id}/link", new { userId = otherId }, HttpStatusCode.Conflict);
        Assert.True(other.HasError("status"));
    }

    [Fact]
    public async Task Vincular_pide_la_solicitud_aprobada_y_una_cuenta_que_exista()
    {
        var admin = await api.As("admin");
        var userId = (await admin.PostJson("/api/users", NewUser(UniqueEmail()), HttpStatusCode.Created))!["user"].Id();
        var pending = await RequestInStatusAsync(admin, "pending");

        await admin.PostJson($"/api/access-requests/{pending}/link", new { userId }, HttpStatusCode.Conflict);
        await admin.PostJson($"/api/access-requests/{pending}/link", new { userId = Guid.NewGuid() }, HttpStatusCode.NotFound);
        await admin.PostJson($"/api/access-requests/{Guid.NewGuid()}/link", new { userId }, HttpStatusCode.NotFound);
        var missing = await admin.PostJson($"/api/access-requests/{pending}/link", new { }, HttpStatusCode.BadRequest);
        Assert.True(missing.HasError("userId"));
    }

    // ───────────── Ayudantes ─────────────

    private static string UniqueEmail() => $"solicitud{TestData.Next()}@clinica.com";

    private async Task SendAsync(string email, string firstName = "Persona", string lastName = "Prueba", string? username = null, string message = "")
    {
        await api.Anonymous().PostJson("/api/auth/access-requests", new
        {
            email,
            institutionCode = "demo",
            fullName = $"{firstName} {lastName}".Trim(),
            firstName,
            lastName,
            requestedUsername = username,
            institution = "Clínica",
            message,
        }, HttpStatusCode.Accepted);
    }

    private async Task<List<JsonNode>> AllWithEmailAsync(string email)
    {
        var admin = await api.As("admin");
        return (await admin.GetJson($"/api/access-requests?search={Uri.EscapeDataString(email)}"))!.AsArray()
            .Where(item => item.Str("email") == email.ToLowerInvariant()).Select(item => item!).ToList();
    }

    /// <summary>La solicitud abierta del correo (o la única).</summary>
    private async Task<JsonNode> FindAsync(string email)
    {
        var all = await AllWithEmailAsync(email);
        return all.FirstOrDefault(item => item.Str("status") != "created") ?? all.Single();
    }

    /// <summary>Envía una solicitud y la lleva al estado pedido. Devuelve su id.</summary>
    private async Task<Guid> RequestInStatusAsync(HttpClient admin, string status, string? email = null)
    {
        email ??= UniqueEmail();
        await SendAsync(email);
        var id = (await FindAsync(email)).Id();

        string[] path = status switch
        {
            "pending" => [],
            "reviewed" => ["reviewed"],
            "approved" => ["approved"],
            "rejected" => ["rejected"],
            "created" => ["approved"],
            _ => throw new ArgumentException(status),
        };
        foreach (var step in path) await admin.PatchJson($"/api/access-requests/{id}/status", new { status = step }, HttpStatusCode.OK);
        if (status == "created") await admin.PostJson("/api/users", NewUser(UniqueEmail(), id), HttpStatusCode.Created);
        return id;
    }

    private static Dictionary<string, object?> NewUser(string email, Guid? accessRequestId = null) => new()
    {
        ["name"] = $"Usuario Solicitud {TestData.Next()}",
        ["email"] = email,
        ["role"] = "recepcion",
        ["professionalId"] = null,
        ["accessRequestId"] = accessRequestId,
    };
}
