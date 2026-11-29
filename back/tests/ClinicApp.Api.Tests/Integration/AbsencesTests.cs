using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// ADM-06: estado del profesional (activo, inactivo, retirado), vacaciones y permisos como periodos, el estado
/// efectivo de hoy y la regla de la agenda. Las fechas son relativas a hoy en la clínica.
/// </summary>
[Collection(ApiCollection.Name)]
public class AbsencesTests(ApiFactory api)
{
    private static DateOnly Today => TestData.TodayInClinic();

    // ───────────── Periodos ─────────────

    [Fact]
    public async Task Crear_editar_y_borrar_un_periodo()
    {
        var admin = await api.As("admin");
        var professional = await admin.ProfessionalIdAsync();

        var created = await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 60, 65, "Viaje"), HttpStatusCode.Created);
        var absence = created!["absence"]!;
        Assert.Equal("VACATION", absence.Str("type"));
        Assert.Equal(Today.AddDays(60).Iso(), absence.Str("from"));
        Assert.Equal("Viaje", absence.Str("note"));
        Assert.Equal(0, created["conflictingAppointments"]!.GetValue<int>());

        var edited = await admin.PutJson($"/api/professionals/{professional}/absences/{absence.Id()}", Period("LEAVE", 61, 62), HttpStatusCode.OK);
        Assert.Equal("LEAVE", edited!["absence"].Str("type"));
        Assert.Single((await admin.GetJson($"/api/professionals/{professional}/absences"))!.AsArray());

        await admin.Delete($"/api/professionals/{professional}/absences/{absence.Id()}", HttpStatusCode.NoContent);
        Assert.Empty((await admin.GetJson($"/api/professionals/{professional}/absences"))!.AsArray());
        await admin.Delete($"/api/professionals/{professional}/absences/{absence.Id()}", HttpStatusCode.NotFound);
        await admin.PostJson($"/api/professionals/{Guid.NewGuid()}/absences", Period("VACATION", 1, 2), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Fechas_invalidas_y_periodos_que_se_cruzan()
    {
        var admin = await api.As("admin");
        var professional = await admin.ProfessionalIdAsync();

        Assert.True((await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 10, 9), HttpStatusCode.BadRequest)).HasError("to"));
        Assert.True((await admin.PostJson($"/api/professionals/{professional}/absences", new { type = "VACATION", from = "20-01-2031", to = "2031-01-25" }, HttpStatusCode.BadRequest)).HasError("from"));
        Assert.True((await admin.PostJson($"/api/professionals/{professional}/absences", Period("FERIADO", 1, 2), HttpStatusCode.BadRequest)).HasError("type"));

        await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 70, 75), HttpStatusCode.Created);
        var overlap = await admin.PostJson($"/api/professionals/{professional}/absences", Period("LEAVE", 75, 80), HttpStatusCode.Conflict);
        Assert.True(overlap.HasError("from"));

        // Los bordes son inclusivos: dos periodos seguidos, sin días compartidos, son válidos.
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("LEAVE", 76, 80), HttpStatusCode.Created);
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("LEAVE", 66, 69), HttpStatusCode.Created);
    }

    // ───────────── Estado efectivo ─────────────

    [Fact]
    public async Task El_estado_efectivo_sale_del_periodo_de_hoy()
    {
        var admin = await api.As("admin");
        var professional = await admin.ProfessionalIdAsync();

        Assert.Equal("ACTIVE", (await admin.GetJson($"/api/professionals/{professional}")).Str("effectiveStatus"));

        // Terminó ayer: sigue activo.
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("LEAVE", -5, -1), HttpStatusCode.Created);
        Assert.Equal("ACTIVE", (await admin.GetJson($"/api/professionals/{professional}")).Str("effectiveStatus"));

        // Incluye hoy: de vacaciones, con el periodo.
        var today = await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 0, 3), HttpStatusCode.Created);
        var current = await admin.GetJson($"/api/professionals/{professional}");
        Assert.Equal("VACATION", current.Str("effectiveStatus"));
        Assert.Equal("ACTIVE", current.Str("status"));
        Assert.True(current!["active"]!.GetValue<bool>());
        Assert.Equal(today!["absence"].Str("id"), current["currentAbsence"].Str("id"));

        // En la lista y en el directorio también.
        var listed = (await admin.GetJson("/api/professionals"))!.AsArray().Single(item => item.Id() == professional);
        Assert.Equal("VACATION", listed.Str("effectiveStatus"));
        var person = (await admin.GetJson("/api/staff"))!.AsArray().Single(item => item!["professional"]?["id"]?.GetValue<string>() == professional.ToString());
        Assert.Equal("VACATION", person!["professional"].Str("effectiveStatus"));
    }

    [Fact]
    public async Task Inactivo_y_retirado_mandan_sobre_cualquier_periodo()
    {
        var admin = await api.As("admin");
        var professional = await admin.ProfessionalIdAsync();
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 0, 2), HttpStatusCode.Created);
        var person = await PersonOfAsync(admin, professional);

        var retired = await admin.PutJson($"/api/staff/{person.Id()}", StaffBody(person, "RETIRED"), HttpStatusCode.OK);
        var profile = retired!["person"]!["professional"]!;
        Assert.Equal("RETIRED", profile.Str("status"));
        Assert.Equal("RETIRED", profile.Str("effectiveStatus"));
        Assert.False(profile["active"]!.GetValue<bool>());

        var inactive = await admin.PutJson($"/api/staff/{person.Id()}", StaffBody(person, "INACTIVE"), HttpStatusCode.OK);
        Assert.Equal("INACTIVE", inactive!["person"]!["professional"].Str("effectiveStatus"));

        // Compatibilidad: "active" sin "status".
        var body = StaffBody(person, null);
        ((Dictionary<string, object?>)body["professional"]!)["active"] = true;
        Assert.Equal("ACTIVE", (await admin.PutJson($"/api/staff/{person.Id()}", body, HttpStatusCode.OK))!["person"]!["professional"].Str("status"));
    }

    // ───────────── Agenda ─────────────

    [Fact]
    public async Task No_se_agenda_en_un_dia_de_vacaciones_ni_se_mueve_a_un_permiso()
    {
        var admin = await api.As("admin");
        var (professional, patient, room) = await AgendaAsync(admin);
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 90, 92), HttpStatusCode.Created);
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("LEAVE", 95, 95), HttpStatusCode.Created);

        var vacation = await admin.PostJson("/api/appointments", Appointment(professional, patient, room, 91), HttpStatusCode.Conflict);
        Assert.True(vacation.HasError("professionalId"));
        Assert.Equal("El profesional estará de vacaciones en la fecha seleccionada.", vacation.Str("title"));

        var appointment = await admin.PostJson("/api/appointments", Appointment(professional, patient, room, 94), HttpStatusCode.Created);
        var moved = await admin.PutJson($"/api/appointments/{appointment.Id()}", Appointment(professional, patient, room, 95), HttpStatusCode.Conflict);
        Assert.Equal("El profesional tendrá un permiso en la fecha seleccionada.", moved.Str("title"));
    }

    [Fact]
    public async Task Una_cita_que_queda_dentro_de_un_periodo_nuevo_se_avisa_y_se_puede_cancelar()
    {
        var admin = await api.As("admin");
        var (professional, patient, room) = await AgendaAsync(admin);
        var first = await admin.PostJson("/api/appointments", Appointment(professional, patient, room, 100), HttpStatusCode.Created);
        var second = await admin.PostJson("/api/appointments", Appointment(professional, patient, room, 101, "11:00", "11:30"), HttpStatusCode.Created);
        await admin.PatchJson($"/api/appointments/{second.Id()}/status", new { status = "cancelada" }, HttpStatusCode.OK);

        // El periodo se crea igual y cuenta solo la cita no cancelada.
        var created = await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 100, 102), HttpStatusCode.Created);
        Assert.Equal(1, created!["conflictingAppointments"]!.GetValue<int>());

        // La cita que ya estaba se puede editar sin moverla y cancelar.
        await admin.PutJson($"/api/appointments/{first.Id()}", Appointment(professional, patient, room, 100, notes: "Avisar al paciente"), HttpStatusCode.OK);
        await admin.PatchJson($"/api/appointments/{first.Id()}/status", new { status = "cancelada" }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Un_profesional_retirado_no_recibe_citas()
    {
        var admin = await api.As("admin");
        var (professional, patient, room) = await AgendaAsync(admin);
        var person = await PersonOfAsync(admin, professional);
        await admin.PutJson($"/api/staff/{person.Id()}", StaffBody(person, "RETIRED"), HttpStatusCode.OK);

        var error = await admin.PostJson("/api/appointments", Appointment(professional, patient, room, 30), HttpStatusCode.BadRequest);
        Assert.Contains("El profesional está inactivo", error!["errors"]!["professionalId"]!.AsArray().Select(item => item!.GetValue<string>()));
    }

    // ───────────── Calendario ─────────────

    [Fact]
    public async Task Las_ausencias_de_un_rango_para_el_calendario()
    {
        var admin = await api.As("admin");
        var professional = await admin.ProfessionalIdAsync();
        await admin.PostJson($"/api/professionals/{professional}/absences", Period("VACATION", 120, 125), HttpStatusCode.Created);

        var inRange = (await admin.GetJson($"/api/absences?from={Today.AddDays(124).Iso()}&to={Today.AddDays(130).Iso()}"))!.AsArray();
        var absence = inRange.Single(item => item.Str("professionalId") == professional.ToString())!;
        Assert.StartsWith("Dr. Prueba", absence.Str("professionalName"));
        Assert.DoesNotContain((await admin.GetJson($"/api/absences?from={Today.AddDays(126).Iso()}&to={Today.AddDays(130).Iso()}"))!.AsArray(),
            item => item.Str("professionalId") == professional.ToString());

        Assert.True((await admin.GetJson($"/api/absences?from={Today.Iso()}&to={Today.AddDays(366).Iso()}", HttpStatusCode.BadRequest)).HasError("to"));
        Assert.True((await admin.GetJson("/api/absences?from=ayer&to=hoy", HttpStatusCode.BadRequest)).HasError("from"));

        // Recepción (con "citas") puede verlas; una cuenta solo con inventario, no.
        await (await api.As("recepcion")).GetJson($"/api/absences?from={Today.Iso()}&to={Today.AddDays(7).Iso()}", HttpStatusCode.OK);
        var inventoryOnly = await AccountWithModulesAsync(admin, "inventario");
        await inventoryOnly.GetJson($"/api/absences?from={Today.Iso()}&to={Today.AddDays(7).Iso()}", HttpStatusCode.Forbidden);
        await inventoryOnly.GetJson($"/api/professionals/{professional}/absences", HttpStatusCode.Forbidden);
    }

    // ───────────── Ayudantes ─────────────

    private static object Period(string type, int fromDays, int toDays, string note = "") =>
        new { type, from = Today.AddDays(fromDays).Iso(), to = Today.AddDays(toDays).Iso(), note };

    private static Dictionary<string, object?> Appointment(Guid professional, Guid patient, Guid room, int days, string start = "09:00", string end = "09:30", string notes = "") => new()
    {
        ["patientId"] = patient.ToString(), ["professionalId"] = professional.ToString(), ["treatmentId"] = "", ["roomId"] = room.ToString(),
        ["date"] = Today.AddDays(days).Iso(), ["startTime"] = start, ["endTime"] = end, ["notes"] = notes,
    };

    private static async Task<(Guid Professional, Guid Patient, Guid Room)> AgendaAsync(HttpClient admin) =>
        (await admin.ProfessionalIdAsync(), (await admin.CreatePatientAsync()).Id(), await admin.RoomIdAsync());

    private static async Task<JsonNode> PersonOfAsync(HttpClient admin, Guid professional) =>
        (await admin.GetJson("/api/staff"))!.AsArray().Single(item => item!["professional"]?["id"]?.GetValue<string>() == professional.ToString())!;

    /// <summary>La ficha de la persona con el estado de su profesional (o, con null, sin "status").</summary>
    private static Dictionary<string, object?> StaffBody(JsonNode person, string? status)
    {
        var professional = new Dictionary<string, object?>
        {
            ["specialtyIds"] = person["professional"]!["specialtyIds"]!.AsArray().Select(id => id!.GetValue<string>()).ToArray(),
            ["registrationNumber"] = person["professional"].Str("registrationNumber"),
        };
        if (status is not null) professional["status"] = status;
        return new()
        {
            ["firstName"] = person.Str("firstName"), ["lastName"] = person.Str("lastName"), ["documentType"] = person.Str("documentType"),
            ["documentNumber"] = person.Str("documentNumber"), ["phone"] = person.Str("phone"), ["professional"] = professional,
        };
    }

    /// <summary>Una cuenta nueva con un rol propio que solo tiene esos módulos, ya con sesión.</summary>
    private async Task<HttpClient> AccountWithModulesAsync(HttpClient admin, params string[] modules)
    {
        var role = (await admin.PostJson("/api/access-roles", new { name = $"Rol ausencias {TestData.Next()}", modules }, HttpStatusCode.Created)).Id();
        var created = await admin.PostJson("/api/users", new
        {
            name = $"Cuenta Ausencias {TestData.Next()}", email = $"ausencias{TestData.Next()}@clinica.com", role = "recepcion", professionalId = (Guid?)null, accessRoleIds = new[] { role },
        }, HttpStatusCode.Created);
        var link = created!["passwordLink"].Str("url");
        var token = Uri.UnescapeDataString(link[(link.IndexOf("token=", StringComparison.Ordinal) + "token=".Length)..]);
        await api.Anonymous().PostJson("/api/auth/password-reset", new { token, password = "contrasena-segura-1" }, HttpStatusCode.NoContent);

        var login = await api.Anonymous().PostAsJsonAsync("/api/auth/login", new { identifier = created["user"].Str("email"), password = "contrasena-segura-1" });
        var client = api.Anonymous();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await login.JsonAsync()).Str("accessToken"));
        return client;
    }
}
