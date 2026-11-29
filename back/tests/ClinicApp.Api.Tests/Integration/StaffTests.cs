using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// ADM-05: la ficha del personal. Una persona con su cuenta y su profesional, el directorio en una sola fila por persona,
/// la ficha completa en una transacción, juntar y separar personas al vincular, y "Mi perfil".
/// </summary>
[Collection(ApiCollection.Name)]
public class StaffTests(ApiFactory api)
{
    private const string Password = "contrasena-segura-1";

    // ───────────── Directorio ─────────────

    [Fact]
    public async Task El_directorio_junta_cuenta_y_profesional_en_una_fila()
    {
        var admin = await api.As("admin");
        var lonely = await admin.ProfessionalIdAsync();
        var staff = (await admin.GetJson("/api/staff"))!.AsArray();

        // La cuenta del médico y la Dra. Carla Ríos son la misma persona.
        var carla = staff.Single(item => item!["user"]?["email"]?.GetValue<string>() == "medico@clinica.com")!;
        Assert.Equal("Dra. Carla Ríos", carla.Str("displayName"));
        Assert.Equal("Dra. Carla Ríos", carla["professional"].Str("name"));
        Assert.Equal(carla["user"].Str("professionalId"), carla["professional"].Str("id"));
        Assert.NotEmpty(carla["user"]!["accessRoleIds"]!.AsArray());
        Assert.NotEmpty(carla["professional"]!["specialtyIds"]!.AsArray());
        Assert.Single(staff, item => item!["professional"]?["id"]?.GetValue<string>() == carla["professional"].Str("id"));

        // Un profesional sin cuenta y una cuenta sin profesional también tienen su fila.
        var withoutAccount = staff.Single(item => item!["professional"]?["id"]?.GetValue<string>() == lonely.ToString())!;
        Assert.Null(withoutAccount["user"]);
        var administrator = staff.Single(item => item!["user"]?["email"]?.GetValue<string>() == "admin@clinica.com")!;
        Assert.Null(administrator["professional"]);
        Assert.Equal("otro", administrator.Str("documentType"));
    }

    [Theory]
    [InlineData("recepcion")]
    [InlineData("medico")]
    public async Task Sin_el_modulo_accesos_no_se_ve_el_personal(string role)
    {
        var client = await api.As(role);
        await client.GetJson("/api/staff", HttpStatusCode.Forbidden);
        await client.PostJson("/api/staff", Person(), HttpStatusCode.Forbidden);
    }

    // ───────────── Registrar profesional y la ficha completa ─────────────

    [Fact]
    public async Task Registrar_profesional_crea_la_persona_y_su_profesional()
    {
        var admin = await api.As("admin");
        var specialty = await SpecialtyAsync(admin);
        var body = Person("Lucía", $"Andrade {TestData.Next()}", professional: new { registrationNumber = "MSP-9", specialtyIds = new[] { specialty }, active = true });

        var created = await admin.PostJson("/api/staff", body, HttpStatusCode.Created);

        Assert.Equal("Lucía", created.Str("firstName"));
        Assert.Equal($"Lucía {body["lastName"]}", created["professional"].Str("name"));
        Assert.Equal("MSP-9", created["professional"].Str("registrationNumber"));
        Assert.Null(created!["user"]);

        Assert.True((await admin.PostJson("/api/staff", Person(), HttpStatusCode.BadRequest)).HasError("professional"));
    }

    [Fact]
    public async Task La_ficha_cambia_todo_y_los_nombres_pasan_a_la_cuenta_y_al_profesional()
    {
        var admin = await api.As("admin");
        var (person, _) = await LinkedPersonAsync(admin);
        var specialty = await SpecialtyAsync(admin);
        var branch = await BranchAsync(admin);
        var cedula = UniqueCedula();

        try
        {
            var saved = await admin.PutJson($"/api/staff/{person.Id()}", Person("Rosa María", "Vélez", documentType: "cedula", documentNumber: cedula,
                phone: "+593 99 111 2222", branchIds: [branch], professional: new { registrationNumber = "MSP-22", specialtyIds = new[] { specialty }, active = true }), HttpStatusCode.OK);
            var updated = saved!["person"]!;

            Assert.Equal("Rosa María Vélez", updated["user"].Str("name"));
            Assert.Equal("Rosa María Vélez", updated["professional"].Str("name"));
            Assert.Equal(cedula, updated.Str("documentNumber"));
            Assert.Equal("+593 99 111 2222", updated.Str("phone"));
            Assert.Equal([branch.ToString()], updated["branchIds"]!.AsArray().Select(id => id!.GetValue<string>()));
            Assert.Equal("MSP-22", updated["professional"].Str("registrationNumber"));
            Assert.Equal(0, saved["futureAppointments"]!.GetValue<int>());
        }
        finally
        {
            await ClearBranchesAsync(admin, person.Id());
        }
    }

    [Fact]
    public async Task Si_falla_una_regla_no_cambia_nada()
    {
        var admin = await api.As("admin");
        var (person, _) = await LinkedPersonAsync(admin);
        var onlyOthers = (await admin.PostJson("/api/specialties", new { name = $"Solo otros {TestData.Next()}", professionalTypeIds = new[] { await TypeAsync(admin) } }, HttpStatusCode.Created)).Id();

        var conflict = await admin.PutJson($"/api/staff/{person.Id()}", Person("Cambiado", "Nombre", professional: new { specialtyIds = new[] { onlyOthers }, active = true }), HttpStatusCode.Conflict);
        Assert.True(conflict.HasError("specialtyIds"));

        var unchanged = await admin.GetJson($"/api/staff/{person.Id()}");
        Assert.Equal(person.Str("firstName"), unchanged.Str("firstName"));
        Assert.Equal(person["user"].Str("name"), unchanged["user"].Str("name"));
    }

    [Fact]
    public async Task El_documento_se_valida_y_no_se_repite()
    {
        var admin = await api.As("admin");
        var (first, _) = await LinkedPersonAsync(admin);
        var (second, _) = await LinkedPersonAsync(admin);
        var cedula = UniqueCedula();

        var invalid = await admin.PutJson($"/api/staff/{first.Id()}", Person(documentType: "cedula", documentNumber: "1234567890"), HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("documentNumber"));
        Assert.True((await admin.PutJson($"/api/staff/{first.Id()}", Person(phone: "12"), HttpStatusCode.BadRequest)).HasError("phone"));

        await admin.PutJson($"/api/staff/{first.Id()}", Person(documentType: "cedula", documentNumber: cedula), HttpStatusCode.OK);
        var duplicate = await admin.PutJson($"/api/staff/{second.Id()}", Person(documentType: "cedula", documentNumber: cedula), HttpStatusCode.Conflict);
        Assert.True(duplicate.HasError("documentNumber"));
        Assert.Equal("Ya existe una persona con ese documento", duplicate.Str("title"));

        // Un pasaporte con el mismo número es otro documento.
        await admin.PutJson($"/api/staff/{second.Id()}", Person(documentType: "pasaporte", documentNumber: cedula), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Una_cedula_vieja_invalida_sin_cambios_no_bloquea_la_ficha()
    {
        var admin = await api.As("admin");
        var (person, _) = await LinkedPersonAsync(admin);
        await using (var scope = api.Db())
        {
            await scope.Context.Database.ExecuteSqlAsync($"UPDATE staff_members SET document_type = 'cedula', document_number = {"0000000001"} WHERE id = {person.Id()}");
        }

        await admin.PutJson($"/api/staff/{person.Id()}", Person("Nombre", "Nuevo", documentType: "cedula", documentNumber: "0000000001"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Una_sede_que_no_existe_responde_409()
    {
        var admin = await api.As("admin");
        var (person, _) = await LinkedPersonAsync(admin);
        Assert.True((await admin.PutJson($"/api/staff/{person.Id()}", Person(branchIds: [Guid.NewGuid()]), HttpStatusCode.Conflict)).HasError("branchIds"));
    }

    [Fact]
    public async Task Desactivar_un_profesional_con_citas_futuras_avisa_cuantas_tiene()
    {
        var admin = await api.As("admin");
        var professionalId = await admin.ProfessionalIdAsync();
        var patient = await admin.CreatePatientAsync();
        await admin.PostJson("/api/appointments", new Dictionary<string, object?>
        {
            ["patientId"] = patient.Id().ToString(), ["professionalId"] = professionalId.ToString(), ["treatmentId"] = "",
            ["roomId"] = (await admin.RoomIdAsync()).ToString(), ["date"] = TestData.TodayInClinic().AddDays(40).Iso(),
            ["startTime"] = "09:00", ["endTime"] = "09:30", ["notes"] = "",
        }, HttpStatusCode.Created);
        var person = (await admin.GetJson("/api/staff"))!.AsArray().Single(item => item!["professional"]?["id"]?.GetValue<string>() == professionalId.ToString())!;
        var specialties = person["professional"]!["specialtyIds"]!.AsArray().Select(id => Guid.Parse(id!.GetValue<string>())).ToArray();

        var saved = await admin.PutJson($"/api/staff/{person.Id()}",
            Person(person.Str("firstName"), person.Str("lastName"), professional: new { specialtyIds = specialties, active = false }), HttpStatusCode.OK);

        Assert.Equal(1, saved!["futureAppointments"]!.GetValue<int>());
        Assert.False(saved["person"]!["professional"]!["active"]!.GetValue<bool>());
    }

    // ───────────── Juntar y separar personas ─────────────

    [Fact]
    public async Task Una_cuenta_vinculada_a_un_profesional_usa_su_persona_y_una_sin_profesional_crea_otra()
    {
        var admin = await api.As("admin");
        var professionalId = await admin.ProfessionalIdAsync();
        var before = await PersonOfProfessionalAsync(admin, professionalId);

        var linked = await admin.PostJson("/api/users", NewUser(professionalId: professionalId, firstName: "Ignorado"), HttpStatusCode.Created);
        var after = await PersonOfProfessionalAsync(admin, professionalId);
        Assert.Equal(before.Id(), after.Id());
        Assert.Equal(linked!["user"].Id().ToString(), after["user"].Str("id"));

        var alone = await admin.PostJson("/api/users", NewUser(firstName: "Marta", lastName: "Quinde Paz"), HttpStatusCode.Created);
        var person = await PersonOfUserAsync(admin, alone!["user"].Id());
        Assert.Equal("Marta", person.Str("firstName"));
        Assert.Equal("Quinde Paz", person.Str("lastName"));
        Assert.Null(person["professional"]);
    }

    [Fact]
    public async Task Al_vincular_se_juntan_las_dos_personas_y_al_desvincular_se_separan()
    {
        var admin = await api.As("admin");
        var professionalId = await admin.ProfessionalIdAsync();
        var created = await admin.PostJson("/api/users", NewUser(firstName: "Elena", lastName: "Mora"), HttpStatusCode.Created);
        var user = created!["user"]!;
        var cedula = UniqueCedula();
        var professionalPerson = await PersonOfProfessionalAsync(admin, professionalId);
        await admin.PutJson($"/api/staff/{professionalPerson.Id()}", Person(professionalPerson.Str("firstName"), professionalPerson.Str("lastName"), documentType: "cedula", documentNumber: cedula, phone: "0991234567"), HttpStatusCode.OK);
        var accountPerson = await PersonOfUserAsync(admin, user.Id());

        // Vincular: queda la persona de la cuenta, con el documento y el teléfono del profesional.
        await admin.PutJson($"/api/users/{user.Id()}", Account(user, professionalId), HttpStatusCode.OK);
        var merged = await PersonOfUserAsync(admin, user.Id());
        Assert.Equal(accountPerson.Id(), merged.Id());
        Assert.Equal(professionalId.ToString(), merged["professional"].Str("id"));
        Assert.Equal(cedula, merged.Str("documentNumber"));
        Assert.Equal("0991234567", merged.Str("phone"));
        await admin.GetJson($"/api/staff/{professionalPerson.Id()}", HttpStatusCode.NotFound);

        // Desvincular: la cuenta conserva su persona y el profesional recibe una nueva.
        await admin.PutJson($"/api/users/{user.Id()}", Account(user, null), HttpStatusCode.OK);
        var separated = await PersonOfUserAsync(admin, user.Id());
        Assert.Equal(accountPerson.Id(), separated.Id());
        Assert.Null(separated["professional"]);
        var newPerson = await PersonOfProfessionalAsync(admin, professionalId);
        Assert.NotEqual(accountPerson.Id(), newPerson.Id());
        Assert.Null(newPerson["user"]);
    }

    [Fact]
    public async Task Vincular_desde_el_profesional_tambien_junta_las_personas()
    {
        var admin = await api.As("admin");
        var professionalId = await admin.ProfessionalIdAsync();
        var user = (await admin.PostJson("/api/users", NewUser(), HttpStatusCode.Created))!["user"]!;
        var professional = await admin.GetJson($"/api/professionals/{professionalId}");

        await admin.PutJson($"/api/professionals/{professionalId}", new
        {
            name = professional.Str("name"), specialty = professional.Str("specialty"), registrationNumber = "", active = true, userId = user.Id(),
        }, HttpStatusCode.OK);

        var person = await PersonOfUserAsync(admin, user.Id());
        Assert.Equal(professionalId.ToString(), person["professional"].Str("id"));
        Assert.Single((await admin.GetJson("/api/staff"))!.AsArray(), item => item!["professional"]?["id"]?.GetValue<string>() == professionalId.ToString());
    }

    // ───────────── Mi perfil ─────────────

    [Fact]
    public async Task Mi_perfil_cambia_nombres_y_telefono()
    {
        var admin = await api.As("admin");
        var (person, email) = await LinkedPersonAsync(admin, withPassword: true);
        var self = await ClientAsync(email);

        var updated = await self.PutJson("/api/auth/me/identity", new { firstName = "Paula", lastName = "Nieto Ríos", phone = "022 345 678" }, HttpStatusCode.OK);
        Assert.Equal("Paula", updated.Str("firstName"));
        Assert.Equal("Nieto Ríos", updated.Str("lastName"));
        Assert.Equal("022 345 678", updated.Str("phone"));
        Assert.Equal("Paula Nieto Ríos", updated.Str("name"));

        var me = await self.GetJson("/api/auth/me");
        Assert.Equal("Paula", me.Str("firstName"));
        Assert.Equal("Paula Nieto Ríos", (await admin.GetJson($"/api/staff/{person.Id()}"))!["professional"].Str("name"));

        Assert.True((await self.PutJson("/api/auth/me/identity", new { firstName = "Paula", lastName = "Nieto", phone = "abc" }, HttpStatusCode.BadRequest)).HasError("phone"));
        Assert.True((await self.PutJson("/api/auth/me/identity", new { firstName = "", lastName = "Nieto" }, HttpStatusCode.BadRequest)).HasError("firstName"));
    }

    // ───────────── Sedes con personal ─────────────

    [Fact]
    public async Task Una_sede_con_personal_no_se_borra()
    {
        var admin = await api.As("admin");
        var (person, _) = await LinkedPersonAsync(admin);
        var branch = await BranchAsync(admin);
        await admin.PutJson($"/api/staff/{person.Id()}", Person(person.Str("firstName"), person.Str("lastName"), branchIds: [branch]), HttpStatusCode.OK);

        try
        {
            var profile = (await admin.GetJson("/api/institution/profile"))!;
            var conflict = await admin.PutJson("/api/institution/profile", ProfileWithout(profile, branch), HttpStatusCode.Conflict);
            Assert.True(conflict.HasError("branches"));
            Assert.EndsWith("tiene personal asignado. Desactívala para conservar su historial.", conflict!["errors"]!["branches"]![0]!.GetValue<string>());
        }
        finally
        {
            await ClearBranchesAsync(admin, person.Id());
        }

        // Sin personal, se borra.
        var current = (await admin.GetJson("/api/institution/profile"))!;
        await admin.PutJson("/api/institution/profile", ProfileWithout(current, branch), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Una_sede_inactiva_no_se_asigna_de_nuevo_pero_se_conserva()
    {
        var admin = await api.As("admin");
        var (person, _) = await LinkedPersonAsync(admin);
        var (first, last) = (person.Str("firstName"), person.Str("lastName"));
        var assigned = await BranchAsync(admin);
        var other = await BranchAsync(admin);

        try
        {
            // Con la sede ya asignada, desactivarla no obliga a quitarla: la ficha se sigue guardando con ella.
            await admin.PutJson($"/api/staff/{person.Id()}", Person(first, last, branchIds: [assigned]), HttpStatusCode.OK);
            await admin.PatchJson($"/api/institution/branches/{assigned}/status", new { active = false }, HttpStatusCode.OK);
            await admin.PatchJson($"/api/institution/branches/{other}/status", new { active = false }, HttpStatusCode.OK);
            await admin.PutJson($"/api/staff/{person.Id()}", Person(first, last, branchIds: [assigned]), HttpStatusCode.OK);

            // Una inactiva nueva para la persona: 409, y no cambia nada.
            var conflict = await admin.PutJson($"/api/staff/{person.Id()}", Person("Otro", last, branchIds: [assigned, other]), HttpStatusCode.Conflict);
            Assert.EndsWith("está inactiva. Elige una sede activa.", conflict!["errors"]!["branchIds"]![0]!.GetValue<string>());
            var unchanged = await admin.GetJson($"/api/staff/{person.Id()}");
            Assert.Equal(first, unchanged.Str("firstName"));
            Assert.Equal([assigned.ToString()], unchanged!["branchIds"]!.AsArray().Select(id => id!.GetValue<string>()));

            // Registrar a alguien en una sede inactiva, tampoco.
            var specialty = (await admin.GetJson("/api/specialties"))!.AsArray()[0].Id();
            await admin.PostJson("/api/staff", Person("Nueva", "Persona", branchIds: [other],
                professional: new { registrationNumber = "", specialtyIds = new[] { specialty }, status = "ACTIVE" }), HttpStatusCode.Conflict);
        }
        finally
        {
            await ClearBranchesAsync(admin, person.Id());
            await admin.PatchJson($"/api/institution/branches/{assigned}/status", new { active = true }, HttpStatusCode.OK);
            await admin.PatchJson($"/api/institution/branches/{other}/status", new { active = true }, HttpStatusCode.OK);
        }
    }

    // ───────────── Ayudantes ─────────────

    private static Dictionary<string, object?> Person(
        string firstName = "Persona", string lastName = "Prueba", string documentType = "otro", string documentNumber = "",
        string phone = "", Guid[]? branchIds = null, object? professional = null) => new()
    {
        ["firstName"] = firstName,
        ["lastName"] = lastName,
        ["documentType"] = documentType,
        ["documentNumber"] = documentNumber,
        ["phone"] = phone,
        ["branchIds"] = branchIds,
        ["professional"] = professional,
    };

    private static Dictionary<string, object?> NewUser(Guid? professionalId = null, string? firstName = null, string? lastName = null) => new()
    {
        ["name"] = $"Cuenta Ficha {TestData.Next()}",
        ["email"] = $"ficha{TestData.Next()}@clinica.com",
        ["role"] = "recepcion",
        ["professionalId"] = professionalId,
        ["firstName"] = firstName,
        ["lastName"] = lastName,
    };

    private static Dictionary<string, object?> Account(JsonNode user, Guid? professionalId) => new()
    {
        ["name"] = user.Str("name"), ["email"] = user.Str("email"), ["role"] = user.Str("role"), ["professionalId"] = professionalId,
    };

    /// <summary>Cédula sintética válida y única (no es de una persona).</summary>
    private static string UniqueCedula()
    {
        var prefix = $"17{TestData.Next() % 10_000_000:D7}";
        int[] weights = [2, 1, 2, 1, 2, 1, 2, 1, 2];
        var sum = prefix.Select((digit, index) => (digit - '0') * weights[index]).Select(product => product > 9 ? product - 9 : product).Sum();
        return prefix + (10 - sum % 10) % 10;
    }

    /// <summary>Una cuenta vinculada a un profesional nuevo: una persona con las dos cosas.</summary>
    private async Task<(JsonNode Person, string Email)> LinkedPersonAsync(HttpClient admin, bool withPassword = false)
    {
        var professionalId = await admin.ProfessionalIdAsync();
        var created = await admin.PostJson("/api/users", NewUser(professionalId), HttpStatusCode.Created);
        if (withPassword)
        {
            var link = created!["passwordLink"].Str("url");
            var token = Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
            await api.Anonymous().PostJson("/api/auth/password-reset", new { token, password = Password }, HttpStatusCode.NoContent);
        }
        return (await PersonOfUserAsync(admin, created!["user"].Id()), created["user"].Str("email"));
    }

    private static async Task<JsonNode> PersonOfUserAsync(HttpClient admin, Guid userId) =>
        (await admin.GetJson("/api/staff"))!.AsArray().Single(item => item!["user"]?["id"]?.GetValue<string>() == userId.ToString())!;

    private static async Task<JsonNode> PersonOfProfessionalAsync(HttpClient admin, Guid professionalId) =>
        (await admin.GetJson("/api/staff"))!.AsArray().Single(item => item!["professional"]?["id"]?.GetValue<string>() == professionalId.ToString())!;

    private static async Task<Guid> SpecialtyAsync(HttpClient admin) =>
        (await admin.PostJson("/api/specialties", new { name = $"Ficha {TestData.Next()}" }, HttpStatusCode.Created)).Id();

    private static async Task<Guid> TypeAsync(HttpClient admin) =>
        (await admin.PostJson("/api/professional-types", new { name = $"Tipo ficha {TestData.Next()}" }, HttpStatusCode.Created)).Id();

    /// <summary>Agrega una sede al perfil de la clínica y devuelve su id.</summary>
    private static async Task<Guid> BranchAsync(HttpClient admin)
    {
        var profile = (await admin.GetJson("/api/institution/profile"))!;
        var name = $"Sede ficha {TestData.Next()}";
        var body = ProfileBody(profile, [.. Branches(profile), new { id = (string?)null, name, address = "", phone = "", hours = "", isMain = false }]);
        var saved = await admin.PutJson("/api/institution/profile", body, HttpStatusCode.OK);
        return saved!["branches"]!.AsArray().Single(branch => branch.Str("name") == name).Id();
    }

    private static Dictionary<string, object?> ProfileWithout(JsonNode profile, Guid branchId) =>
        ProfileBody(profile, [.. Branches(profile).Where(branch => ((dynamic)branch).id != branchId.ToString())]);

    private static List<object> Branches(JsonNode profile) =>
        [.. profile["branches"]!.AsArray().Select(branch => (object)new
        {
            id = (string?)branch.Str("id"), name = branch.Str("name"), address = branch.Str("address"), phone = branch.Str("phone"),
            hours = branch.Str("hours"), isMain = branch!["isMain"]!.GetValue<bool>(),
        })];

    private static Dictionary<string, object?> ProfileBody(JsonNode profile, List<object> branches) => new()
    {
        ["name"] = profile.Str("name"), ["subtitle"] = profile.Str("subtitle"), ["legalName"] = profile.Str("legalName"), ["ruc"] = profile.Str("ruc"),
        ["phone"] = profile.Str("phone"), ["email"] = profile.Str("email"), ["address"] = profile.Str("address"), ["website"] = profile.Str("website"),
        ["logoText"] = profile.Str("logoText"), ["logoImage"] = profile["logoImage"]?.GetValue<string>(), ["notes"] = profile.Str("notes"),
        ["hours"] = profile.Str("hours"), ["branches"] = branches,
    };

    /// <summary>Quita las sedes de la persona, para no dejar asignaciones que impidan a otras pruebas borrar sedes.</summary>
    private static async Task ClearBranchesAsync(HttpClient admin, Guid personId)
    {
        var person = await admin.GetJson($"/api/staff/{personId}");
        await admin.PutJson($"/api/staff/{personId}", Person(person.Str("firstName"), person.Str("lastName"), person.Str("documentType"), person.Str("documentNumber"), person.Str("phone"), []), HttpStatusCode.OK);
    }

    private async Task<HttpClient> ClientAsync(string email)
    {
        var response = await api.Anonymous().PostAsJsonAsync("/api/auth/login", new { identifier = email, password = Password });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var client = api.Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await response.JsonAsync()).Str("accessToken"));
        return client;
    }
}
