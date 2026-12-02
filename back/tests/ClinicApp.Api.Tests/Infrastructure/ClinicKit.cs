using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>
/// Ayudas para las pruebas con dos clínicas (MC-01). La primera (A) es <see cref="InstitutionProfile.DemoId"/>; la
/// segunda (B), "Clínica prueba" (<c>prueba</c>), la crean las semillas de desarrollo con admin2@clinica.com /
/// admin123. medico@clinica.com es médico en A y administrador en B.
/// </summary>
public static class ClinicKit
{
    public const string SecondSlug = "prueba";

    public static async Task<Guid> SecondClinicIdAsync(this ApiFactory api)
    {
        await using var scope = api.Db();
        return await scope.Context.Institutions.Where(institution => institution.Slug == SecondSlug).Select(institution => institution.Id).SingleAsync();
    }

    /// <summary>
    /// Una clínica nueva y vacía (con su sede principal, sus roles y sus plantillas) y su administrador. Para las
    /// pruebas que cambian las sedes: la sede principal de la primera clínica tiene consultorios y stock, y no se puede
    /// borrar (MC-02 D3).
    /// </summary>
    public static async Task<HttpClient> NewClinicAdminAsync(this ApiFactory api)
    {
        var tag = TestData.Next();
        var email = $"admin.clinica{tag}@clinica.com";
        const string password = "Clave-segura-123";
        await using (var scope = api.Db())
        {
            var tenant = scope.Services.GetRequiredService<Common.Tenancy.TenantContext>();
            var db = scope.Context;
            var institution = await InstitutionProvisioning.CreateAsync(db, tenant, $"Clínica {tag}", $"clinica-{tag}", Common.ClinicClock.DefaultTimeZone, CancellationToken.None);
            var hasher = scope.Services.GetRequiredService<Microsoft.AspNetCore.Identity.IPasswordHasher<User>>();
            var user = new User { Id = Guid.CreateVersion7(), Email = email, Name = $"Admin {tag}", CreatedAt = DateTime.UtcNow, PasswordSetAt = DateTime.UtcNow };
            user.PasswordHash = hasher.HashPassword(user, password);
            db.Users.Add(user);
            await db.SaveChangesAsync();
            var member = await Modules.Staff.StaffPeople.AddForUserAsync(db, user, Roles.Admin, null, null, CancellationToken.None);
            db.StaffMemberAccessRoles.Add(new StaffMemberAccessRole { StaffMemberId = member.Id, AccessRoleId = (await db.BuiltinRoleIdAsync(Roles.Admin, CancellationToken.None))!.Value });
            await db.SaveChangesAsync();
        }
        return api.Bearer((await api.SessionAsync(email, password, null)).Str("accessToken"));
    }

    /// <summary>
    /// Deja la clínica del admin con estas sedes, en este orden; la primera es la principal (la "Sede principal" que ya
    /// tenía, renombrada). Devuelve el id de cada una por su nombre.
    /// </summary>
    public static async Task<Dictionary<string, Guid>> SetBranchesAsync(this HttpClient admin, params string[] names)
    {
        var profile = (await admin.GetJson("/api/institution/profile"))!;
        var main = profile["branches"]!.AsArray().Single(branch => branch!["isMain"]!.GetValue<bool>())!;
        var body = ProfileBody(profile, keep: []);
        body["branches"] = names.Select((name, index) => new
        {
            id = index == 0 ? main.Str("id") : null, name, address = $"Dirección {name}", phone = "", hours = "", isMain = index == 0,
        }).ToArray();
        var saved = await admin.PutJson("/api/institution/profile", body, HttpStatusCode.OK);
        return saved!["branches"]!.AsArray().ToDictionary(branch => branch.Str("name"), branch => branch.Id());
    }

    /// <summary>El cuerpo de <c>PUT /institution/profile</c> con el perfil actual y solo las sedes de <paramref name="keep"/>.</summary>
    public static Dictionary<string, object?> ProfileBody(JsonNode profile, IReadOnlyCollection<Guid> keep) => new()
    {
        ["name"] = profile.Str("name"), ["subtitle"] = profile.Str("subtitle"), ["legalName"] = "", ["ruc"] = "", ["phone"] = "", ["email"] = "",
        ["address"] = "", ["website"] = "", ["logoText"] = profile.Str("logoText"), ["logoImage"] = null, ["notes"] = "", ["hours"] = "",
        ["branches"] = profile["branches"]!.AsArray().Where(branch => keep.Contains(branch.Id())).Select(branch => new
        {
            id = branch.Str("id"), name = branch.Str("name"), address = branch.Str("address"), phone = "", hours = "", isMain = branch!["isMain"]!.GetValue<bool>(),
        }).ToArray(),
    };

    /// <summary>El administrador de la segunda clínica.</summary>
    /// <summary>El profesional de medico@clinica.com en la primera clínica.</summary>
    public static async Task<Guid> MedicoProfessionalIdAsync(this ApiFactory api)
    {
        await using var scope = api.Db();
        var db = scope.Context;
        return await (from member in db.StaffMembers
                      join user in db.Users on member.UserId equals user.Id
                      where user.Email == "medico@clinica.com" && member.ProfessionalId != null
                      select member.ProfessionalId!.Value).SingleAsync();
    }

    /// <summary>
    /// MC-03 D6: medico@clinica.com solo ve la historia de sus pacientes. Esto hace suyo al paciente con una cita
    /// programada con su profesional, lejos en el futuro (cada llamada en otra hora, para no chocar). Devuelve su
    /// profesional.
    /// </summary>
    public static async Task<Guid> MakeMedicoPatientAsync(this ApiFactory api, Guid patientId)
    {
        var professional = await api.MedicoProfessionalIdAsync();
        await using var scope = api.Db();
        var db = scope.Context;
        var start = new DateTime(2090, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(TestData.Next());
        db.Appointments.Add(new Modules.Appointments.Appointment
        {
            Id = Guid.CreateVersion7(),
            BranchId = await db.InstitutionBranches.Where(branch => branch.IsMain).Select(branch => branch.Id).SingleAsync(),
            PatientId = patientId,
            ProfessionalId = professional,
            Start = start,
            End = start.AddMinutes(30),
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return professional;
    }

    /// <summary>Una cuenta del personal, ya con sesión (MC-03).</summary>
    public sealed record StaffAccount(HttpClient Client, Guid StaffId, string Email, string Password);

    /// <summary>
    /// Crea una cuenta en la clínica del admin (con <paramref name="accessRoleIds"/>, o el rol de sistema de su rol
    /// base), le pone contraseña y, con <paramref name="scope"/>, su alcance y sus sedes por <c>PUT /staff/:id</c>.
    /// Después inicia sesión.
    /// </summary>
    public static async Task<StaffAccount> StaffAccountAsync(this ApiFactory api, HttpClient admin, string role, Guid? professionalId = null,
        string? scope = null, Guid[]? branches = null, Guid[]? accessRoleIds = null)
    {
        var email = $"alcance{TestData.Next()}@clinica.com";
        const string password = "Clave-segura-123";
        var created = await admin.PostJson("/api/users", new Dictionary<string, object?>
        {
            ["name"] = $"Persona Alcance {TestData.Next()}", ["email"] = email, ["role"] = role, ["professionalId"] = professionalId,
            ["accessRoleIds"] = accessRoleIds,
        }, HttpStatusCode.Created);
        await api.Anonymous().PostJson("/api/auth/password-reset", new { token = PasswordToken(created), password }, HttpStatusCode.NoContent);

        Guid staffId;
        await using (var scopeDb = api.Db())
        {
            var db = scopeDb.Context;
            staffId = await (from member in db.StaffMembers.IgnoreQueryFilters()
                             join user in db.Users on member.UserId equals user.Id
                             where user.Email == email
                             select member.Id).SingleAsync();
        }
        if (scope is not null) await admin.PutJson($"/api/staff/{staffId}", ScopeBody(scope, branches), HttpStatusCode.OK);
        return new StaffAccount(api.Bearer((await api.SessionAsync(email, password, null)).Str("accessToken")), staffId, email, password);
    }

    /// <summary>El cuerpo de <c>PUT /staff/:id</c> que cambia el alcance y las sedes (y deja la persona con datos mínimos).</summary>
    public static Dictionary<string, object?> ScopeBody(string scope, Guid[]? branches) => new()
    {
        ["firstName"] = "Persona", ["lastName"] = "Alcance", ["documentType"] = "otro", ["documentNumber"] = "", ["phone"] = "",
        ["branchIds"] = branches, ["scope"] = scope,
    };

    public static async Task<HttpClient> SecondAdminAsync(this ApiFactory api) =>
        api.Bearer((await api.SessionAsync("admin2@clinica.com", "admin123", null)).Str("accessToken"));

    /// <summary>
    /// Inicia sesión y, si la persona trabaja en varias clínicas, elige <paramref name="institutionId"/>. Devuelve la
    /// respuesta de la sesión (<c>{ accessToken, expiresIn, user }</c>).
    /// </summary>
    public static async Task<JsonNode> SessionAsync(this ApiFactory api, string email, string password, Guid? institutionId)
    {
        using var client = api.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new { email, password });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var body = await login.JsonAsync();
        if (body["requiresInstitution"]?.GetValue<bool>() != true) return body;

        var selected = await client.PostAsJsonAsync("/api/auth/select-institution",
            new { institutionId = institutionId ?? InstitutionProfile.DemoId, selectionToken = body.Str("selectionToken") });
        Assert.Equal(HttpStatusCode.OK, selected.StatusCode);
        return await selected.JsonAsync();
    }

    public static HttpClient Bearer(this ApiFactory api, string token)
    {
        var client = api.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Un cliente sin manejo automático de cookies: la cookie es Secure y el servidor de pruebas usa http.</summary>
    public static HttpClient CookieClient(this ApiFactory api) =>
        api.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    /// <summary>El valor de la cookie de renovación que trae la respuesta, o null.</summary>
    public static string? RefreshCookie(this HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Set-Cookie", out var values)) return null;
        var header = values.FirstOrDefault(value => value.StartsWith(AuthController.RefreshCookieName + "="));
        if (header is null) return null;
        return Uri.UnescapeDataString(header[(AuthController.RefreshCookieName.Length + 1)..header.IndexOf(';')]);
    }

    /// <summary>POST con la cookie de renovación.</summary>
    public static async Task<HttpResponseMessage> PostWithCookieAsync(this ApiFactory api, string url, string cookie, object? body = null)
    {
        using var client = api.CookieClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Add("Cookie", $"{AuthController.RefreshCookieName}={cookie}");
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    /// <summary>El token del enlace de contraseña de una respuesta de <c>POST /users</c>.</summary>
    public static string PasswordToken(JsonNode? created)
    {
        var link = created!["passwordLink"].Str("url");
        return Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
    }
}
