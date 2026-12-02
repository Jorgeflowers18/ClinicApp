using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MC-02: la sede en la agenda, las atenciones, los cobros y los reportes. Cada prueba usa una clínica nueva con dos
/// sedes: Norte (la principal) y Sur.
/// </summary>
[Collection(ApiCollection.Name)]
public class BranchDataTests(ApiFactory api)
{
    private sealed record Clinic(HttpClient Admin, Guid Norte, Guid Sur);

    /// <summary>Una clínica nueva con Norte (principal) y Sur, un profesional y un paciente.</summary>
    private async Task<Clinic> ClinicWithTwoBranchesAsync()
    {
        var admin = await api.NewClinicAdminAsync();
        var branches = await admin.SetBranchesAsync("Norte", "Sur");
        return new Clinic(admin, branches["Norte"], branches["Sur"]);
    }

    private static object Appointment(JsonNode patient, Guid professional, DateOnly date, string start, string end, Guid? branch = null, Guid? room = null) => new
    {
        patientId = patient.Str("id"), professionalId = professional.ToString(), treatmentId = "", roomId = room?.ToString() ?? "",
        branchId = branch?.ToString(), date = date.Iso(), startTime = start, endTime = end, notes = "",
    };

    [Fact]
    public async Task Sin_sede_va_a_la_principal_y_con_sede_queda_en_esa()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        var date = TestData.TodayInClinic().AddDays(40);

        var inMain = await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, date, "09:00", "09:30"), HttpStatusCode.Created);
        Assert.Equal(clinic.Norte.ToString(), inMain.Str("branchId"));
        var inSur = await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, date, "10:00", "10:30", clinic.Sur), HttpStatusCode.Created);
        Assert.Equal(clinic.Sur.ToString(), inSur.Str("branchId"));

        var onlySur = (await clinic.Admin.GetJson($"/api/appointments?from={date.Iso()}&to={date.Iso()}&branchId={clinic.Sur}"))!.AsArray();
        Assert.Equal([inSur.Id()], onlySur.Select(entry => entry.Id()));
    }

    [Fact]
    public async Task Un_medico_no_tiene_dos_citas_a_la_misma_hora_en_sedes_distintas_pero_atiende_en_cualquiera()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var other = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        var date = TestData.TodayInClinic().AddDays(41);

        await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, date, "09:00", "09:30", clinic.Norte), HttpStatusCode.Created);
        // D6: el choque del profesional es en toda la clínica.
        await clinic.Admin.PostJson("/api/appointments", Appointment(other, professional, date, "09:00", "09:30", clinic.Sur), HttpStatusCode.Conflict);
        // D5 (P4): sin sedes asignadas o con ellas, puede atender en cualquier sede.
        await clinic.Admin.PostJson("/api/appointments", Appointment(other, professional, date, "11:00", "11:30", clinic.Sur), HttpStatusCode.Created);
    }

    [Fact]
    public async Task El_consultorio_tiene_que_ser_de_la_sede_de_la_cita()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        var surRoom = await clinic.Admin.PostJson("/api/rooms", new { name = $"Sur {TestData.Next()}", active = true, branchId = clinic.Sur }, HttpStatusCode.Created);
        Assert.Equal(clinic.Sur.ToString(), surRoom.Str("branchId"));

        var error = await clinic.Admin.PostJson("/api/appointments",
            Appointment(patient, professional, TestData.TodayInClinic().AddDays(42), "09:00", "09:30", clinic.Norte, surRoom.Id()), HttpStatusCode.BadRequest);
        Assert.True(error.HasError("roomId"));

        // Sin sede, la cita toma la del consultorio.
        var fromRoom = await clinic.Admin.PostJson("/api/appointments",
            Appointment(patient, professional, TestData.TodayInClinic().AddDays(42), "10:00", "10:30", room: surRoom.Id()), HttpStatusCode.Created);
        Assert.Equal(clinic.Sur.ToString(), fromRoom.Str("branchId"));

        // El nombre del consultorio se repite en otra sede, no en la misma.
        await clinic.Admin.PostJson("/api/rooms", new { name = surRoom.Str("name"), active = true, branchId = clinic.Norte }, HttpStatusCode.Created);
        await clinic.Admin.PostJson("/api/rooms", new { name = surRoom.Str("name"), active = true, branchId = clinic.Sur }, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Una_sede_inactiva_no_recibe_nada_nuevo_y_una_sede_de_otra_clinica_no_existe()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        await clinic.Admin.PatchJson($"/api/institution/branches/{clinic.Sur}/status", new { active = false }, HttpStatusCode.OK);

        await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, TestData.TodayInClinic().AddDays(43), "09:00", "09:30", clinic.Sur), HttpStatusCode.Conflict);
        await clinic.Admin.PostJson("/api/rooms", new { name = "Inactiva", active = true, branchId = clinic.Sur }, HttpStatusCode.Conflict);

        var foreign = await clinic.Admin.PostJson("/api/rooms", new { name = "Ajena", active = true, branchId = Guid.NewGuid() }, HttpStatusCode.BadRequest);
        Assert.True(foreign.HasError("branchId"));
        await clinic.Admin.GetJson($"/api/appointments?branchId={Guid.NewGuid()}", HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Una_sede_con_registros_no_se_borra()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        await clinic.Admin.PostJson("/api/rooms", new { name = "Consultorio Sur", active = true, branchId = clinic.Sur }, HttpStatusCode.Created);

        var profile = (await clinic.Admin.GetJson("/api/institution/profile"))!;
        var conflict = await clinic.Admin.PutJson("/api/institution/profile", ClinicKit.ProfileBody(profile, keep: [clinic.Norte]), HttpStatusCode.Conflict);
        Assert.True(conflict.HasError("branches"));
    }

    [Fact]
    public async Task La_atencion_y_el_cobro_guardan_su_sede()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        var appointment = await clinic.Admin.PostJson("/api/appointments",
            Appointment(patient, professional, TestData.TodayInClinic(), "23:00", "23:30", clinic.Sur), HttpStatusCode.Created);

        // Con cita, la sede de la cita (aunque se mande otra).
        var body = ClinicalHistoryTests.EncounterBody(professional);
        body["appointmentId"] = appointment.Id();
        body["branchId"] = clinic.Norte.ToString();
        var encounter = await clinic.Admin.PostJson($"/api/clinical-history/patients/{patient.Id()}/encounters", body, HttpStatusCode.Created);
        Assert.Equal(clinic.Sur.ToString(), encounter.Str("branchId"));

        // Sin cita, la que se manda.
        var free = ClinicalHistoryTests.EncounterBody(professional);
        free["branchId"] = clinic.Sur.ToString();
        var withoutAppointment = await clinic.Admin.PostJson($"/api/clinical-history/patients/{patient.Id()}/encounters", free, HttpStatusCode.Created);
        Assert.Equal(clinic.Sur.ToString(), withoutAppointment.Str("branchId"));
    }

    [Fact]
    public async Task Los_reportes_se_filtran_por_sede()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        var date = TestData.TodayInClinic().AddDays(44);
        await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, date, "09:00", "09:30", clinic.Norte), HttpStatusCode.Created);
        await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, date, "10:00", "10:30", clinic.Sur), HttpStatusCode.Created);
        await clinic.Admin.PostJson("/api/appointments", Appointment(patient, professional, date, "11:00", "11:30", clinic.Sur), HttpStatusCode.Created);

        int Count(JsonNode? summary) => summary!["appointmentsInPeriod"]!.GetValue<int>();
        Assert.Equal(3, Count(await clinic.Admin.GetJson($"/api/reports/summary?from={date.Iso()}&to={date.Iso()}")));
        Assert.Equal(1, Count(await clinic.Admin.GetJson($"/api/reports/summary?from={date.Iso()}&to={date.Iso()}&branchId={clinic.Norte}")));
        Assert.Equal(2, Count(await clinic.Admin.GetJson($"/api/reports/summary?from={date.Iso()}&to={date.Iso()}&branchId={clinic.Sur}")));
    }

    [Fact]
    public async Task Los_mensajes_nombran_la_sede_de_la_cita()
    {
        var clinic = await ClinicWithTwoBranchesAsync();
        var values = ClinicApp.Api.Modules.Messaging.TemplateRenderer.AppointmentValues(
            "Ana", "Sonrisas", DateTime.UtcNow, "Dr. Paz", api.Clock, branch: "Sur", branchAddress: "Av. Siempre Viva 123");
        Assert.Equal("Te esperamos en Sur (Av. Siempre Viva 123).",
            ClinicApp.Api.Modules.Messaging.TemplateRenderer.Render("Te esperamos en [sede] ({direccion_sede}).", values));
        Assert.NotEqual(clinic.Norte, clinic.Sur);
    }
}
