using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MC-03 D5 a D8: el médico ve a todos los pacientes, pero la historia solo de los suyos (cita no cancelada, atención o
/// tratamiento realizado con su profesional), y su agenda sin agendar. Cada prueba usa una clínica nueva con Norte y Sur.
/// </summary>
[Collection(ApiCollection.Name)]
public class ClinicalHistoryAccessTests(ApiFactory api)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    /// <summary>
    /// La clínica, el médico (con el profesional <c>Mine</c>) y otro profesional, más un paciente de cada caso: con una
    /// cita futura con él, atendido por él, con un tratamiento realizado por él, con solo una cita cancelada con él y de
    /// otro médico.
    /// </summary>
    private sealed record Setup(
        HttpClient Admin, HttpClient Doctor, Guid Norte, Guid Sur, Guid Mine, Guid Other, DateOnly Date,
        JsonNode WithAppointment, JsonNode Attended, JsonNode Treated, JsonNode Cancelled, JsonNode OfOther);

    private async Task<Setup> SetupAsync()
    {
        var admin = await api.NewClinicAdminAsync();
        var branches = await admin.SetBranchesAsync("Norte", "Sur");
        var mine = await admin.ProfessionalIdAsync();
        var other = await admin.ProfessionalIdAsync();
        var doctor = (await api.StaffAccountAsync(admin, "medico", professionalId: mine)).Client;
        var date = TestData.TodayInClinic().AddDays(20);

        var withAppointment = await admin.CreatePatientAsync();
        await admin.PostJson("/api/appointments", Appointment(withAppointment, mine, date, "09:00", branches["Sur"]), HttpStatusCode.Created);

        var attended = await admin.CreatePatientAsync();
        await admin.PostJson($"/api/clinical-history/patients/{attended.Id()}/encounters", ClinicalHistoryTests.EncounterBody(mine), HttpStatusCode.Created);

        var treated = await admin.CreatePatientAsync();
        var treatment = await admin.PostJson("/api/treatments", new
        {
            name = $"Profilaxis {TestData.Next()}", category = "Preventivo", durationMinutes = 30, price = 20, active = true,
            consumption = Array.Empty<object>(),
        }, HttpStatusCode.Created);
        var assignment = await admin.PostJson("/api/treatment-assignments", new
        {
            treatmentId = treatment.Id(), patientId = treated.Id(), date = TestData.TodayInClinic().Iso(),
        }, HttpStatusCode.Created);
        await using (var scope = api.Db())
        {
            // El tratamiento lo realizó él (al registrarlo desde una atención; aquí, directo).
            await scope.Context.TreatmentAssignments.IgnoreQueryFilters().Where(entry => entry.Id == assignment.Id())
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.ProfessionalId, mine));
        }

        var cancelled = await admin.CreatePatientAsync();
        var appointment = await admin.PostJson("/api/appointments", Appointment(cancelled, mine, date, "10:00", branches["Norte"]), HttpStatusCode.Created);
        await admin.PatchJson($"/api/appointments/{appointment.Id()}/status", new { status = "cancelada" }, HttpStatusCode.OK);

        var ofOther = await admin.CreatePatientAsync();
        await admin.PostJson("/api/appointments", Appointment(ofOther, other, date, "11:00", branches["Norte"]), HttpStatusCode.Created);

        return new Setup(admin, doctor, branches["Norte"], branches["Sur"], mine, other, date, withAppointment!, attended!, treated!, cancelled!, ofOther!);
    }

    private static object Appointment(JsonNode patient, Guid professional, DateOnly date, string start, Guid branch) => new
    {
        patientId = patient.Str("id"), professionalId = professional.ToString(), treatmentId = "", roomId = "",
        branchId = branch.ToString(), date = date.Iso(), startTime = start, endTime = start.Replace(":00", ":30"), notes = "",
    };

    private static async Task<Guid> UploadAsync(HttpClient client, JsonNode patient)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(Png);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "rx.png");
        form.Add(new StringContent("radiografia_periapical"), "kind");
        form.Add(new StringContent(patient.Str("id")), "patientId");
        var response = await client.PostAsync("/api/clinical-history/attachments", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.JsonAsync()).Id();
    }

    [Fact]
    public async Task El_medico_ve_a_todos_los_pacientes_y_la_historia_solo_de_los_suyos()
    {
        var setup = await SetupAsync();
        var doctor = setup.Doctor;

        // La ficha de cualquiera (D5).
        await doctor.GetJson($"/api/patients/{setup.OfOther.Id()}");

        foreach (var mine in new[] { setup.WithAppointment, setup.Attended, setup.Treated })
            await doctor.GetJson($"/api/clinical-history/patients/{mine.Id()}");
        foreach (var notOwn in new[] { setup.Cancelled, setup.OfOther })
        {
            await doctor.GetJson($"/api/clinical-history/patients/{notOwn.Id()}", HttpStatusCode.NotFound);
            await doctor.PostJson($"/api/clinical-history/patients/{notOwn.Id()}/encounters",
                ClinicalHistoryTests.EncounterBody(setup.Mine), HttpStatusCode.NotFound);
        }

        // Los adjuntos de otro paciente, tampoco por id.
        var foreign = await UploadAsync(setup.Admin, setup.OfOther);
        Assert.Equal(HttpStatusCode.NotFound, (await doctor.GetAsync($"/api/clinical-history/attachments/{foreign}/file")).StatusCode);
        var own = await UploadAsync(doctor, setup.WithAppointment);
        Assert.Equal(HttpStatusCode.OK, (await doctor.GetAsync($"/api/clinical-history/attachments/{own}/file")).StatusCode);

        // La lista de atenciones, solo de sus pacientes.
        await setup.Admin.PostJson($"/api/clinical-history/patients/{setup.OfOther.Id()}/encounters",
            ClinicalHistoryTests.EncounterBody(setup.Other), HttpStatusCode.Created);
        var encounters = (await doctor.GetJson("/api/clinical-history/encounters?pageSize=100"))!["items"]!.AsArray();
        Assert.Equal([setup.Attended.Str("id")], encounters.Select(item => item.Str("patientId")).Distinct());

        // El Administrador abre todas.
        await setup.Admin.GetJson($"/api/clinical-history/patients/{setup.OfOther.Id()}");
    }

    [Fact]
    public async Task De_su_paciente_ve_la_historia_completa_tambien_lo_de_otro_medico()
    {
        var setup = await SetupAsync();
        var byOther = await setup.Admin.PostJson($"/api/clinical-history/patients/{setup.WithAppointment.Id()}/encounters",
            ClinicalHistoryTests.EncounterBody(setup.Other), HttpStatusCode.Created);

        var list = (await setup.Doctor.GetJson($"/api/clinical-history/encounters?patientId={setup.WithAppointment.Id()}"))!["items"]!.AsArray();
        Assert.Equal([byOther.Id()], list.Select(item => item.Id()));
    }

    [Fact]
    public async Task Su_agenda_en_las_dos_sedes_sin_agendar_ni_inventario()
    {
        var setup = await SetupAsync();
        var doctor = setup.Doctor;
        var inNorte = await setup.Admin.PostJson("/api/appointments",
            Appointment(setup.Attended, setup.Mine, setup.Date, "12:00", setup.Norte), HttpStatusCode.Created);

        var agenda = (await doctor.GetJson($"/api/appointments?from={setup.Date.Iso()}&to={setup.Date.Iso()}"))!.AsArray();
        Assert.All(agenda, appointment => Assert.Equal(setup.Mine.ToString(), appointment.Str("professionalId")));
        Assert.Equal([setup.Norte.ToString(), setup.Sur.ToString()],
            agenda.Where(appointment => appointment.Str("status") != "cancelada").Select(appointment => appointment.Str("branchId")).Order());
        // La ficha de un paciente sí muestra todas sus citas.
        Assert.Single((await doctor.GetJson($"/api/appointments?patientId={setup.OfOther.Id()}"))!.AsArray());

        await doctor.PostJson("/api/appointments", Appointment(setup.Attended, setup.Mine, setup.Date, "15:00", setup.Norte), HttpStatusCode.Forbidden);
        await doctor.PatchJson($"/api/appointments/{inNorte.Id()}/status", new { status = "cancelada" }, HttpStatusCode.Forbidden);
        await doctor.GetJson("/api/inventory/items", HttpStatusCode.Forbidden);
        // Sus bloqueos sí los ve.
        await doctor.GetJson($"/api/schedule-blocks?from={setup.Date.Iso()}&to={setup.Date.Iso()}");
    }

    /// <summary>D7: la agenda propia no tiene alcance de sede, aunque la ficha tenga "sus sedes".</summary>
    [Fact]
    public async Task Con_alcance_de_sedes_su_agenda_sigue_en_todas_las_sedes()
    {
        var setup = await SetupAsync();
        var mine = await setup.Admin.ProfessionalIdAsync();
        var doctor = (await api.StaffAccountAsync(setup.Admin, "medico", professionalId: mine, scope: "sedes", branches: [setup.Norte])).Client;
        var patient = await setup.Admin.CreatePatientAsync();
        var inSur = await setup.Admin.PostJson("/api/appointments", Appointment(patient, mine, setup.Date, "13:00", setup.Sur), HttpStatusCode.Created);

        var agenda = (await doctor.GetJson($"/api/appointments?from={setup.Date.Iso()}&to={setup.Date.Iso()}"))!.AsArray();
        Assert.Equal([inSur.Id()], agenda.Select(appointment => appointment.Id()));
        await doctor.GetJson($"/api/appointments/{inSur.Id()}");
    }

    [Fact]
    public async Task Sin_profesional_ninguna_historia_y_con_historias_todas_cualquiera()
    {
        var setup = await SetupAsync();
        var onlyOwn = (await setup.Admin.PostJson("/api/access-roles",
            new { name = $"Asistente {TestData.Next()}", modules = new[] { "panel", "pacientes", "historia_clinica" }, active = true, description = "" },
            HttpStatusCode.Created)).Id();
        var all = (await setup.Admin.PostJson("/api/access-roles",
            new { name = $"Director {TestData.Next()}", modules = new[] { "panel", "pacientes", "historia_clinica", "historias_todas" }, active = true, description = "" },
            HttpStatusCode.Created)).Id();

        var assistant = (await api.StaffAccountAsync(setup.Admin, "recepcion", accessRoleIds: [onlyOwn])).Client;
        await assistant.GetJson($"/api/clinical-history/patients/{setup.Attended.Id()}", HttpStatusCode.NotFound);

        var director = (await api.StaffAccountAsync(setup.Admin, "recepcion", accessRoleIds: [all])).Client;
        await director.GetJson($"/api/clinical-history/patients/{setup.OfOther.Id()}");
        await director.GetJson($"/api/clinical-history/patients/{setup.Cancelled.Id()}");
    }
}
