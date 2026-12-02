using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MC-03: el alcance de sede. Cada prueba usa una clínica nueva con Norte (la principal) y Sur; la persona con alcance
/// <c>sedes</c> está asignada a Norte.
/// </summary>
[Collection(ApiCollection.Name)]
public class BranchScopeTests(ApiFactory api)
{
    private sealed record Clinic(HttpClient Admin, Guid Norte, Guid Sur);

    private async Task<Clinic> ClinicAsync()
    {
        var admin = await api.NewClinicAdminAsync();
        var branches = await admin.SetBranchesAsync("Norte", "Sur");
        return new Clinic(admin, branches["Norte"], branches["Sur"]);
    }

    private static object Appointment(JsonNode patient, Guid professional, DateOnly date, string start, Guid branch) => new
    {
        patientId = patient.Str("id"), professionalId = professional.ToString(), treatmentId = "", roomId = "",
        branchId = branch.ToString(), date = date.Iso(), startTime = start, endTime = start.Replace(":00", ":30"), notes = "",
    };

    private static object Movement(int quantity, Guid branch) =>
        new { type = "entrada", quantity, reason = "Prueba", expirationDate = "", branchId = branch.ToString() };

    /// <summary>Lo de cada sede: un consultorio y una orden en Sur, una cita y stock en cada una.</summary>
    private sealed record Data(JsonNode Patient, JsonNode SurRoom, JsonNode NorteAppointment, JsonNode SurAppointment, JsonNode Item, DateOnly Date);

    private static async Task<Data> DataAsync(Clinic clinic)
    {
        var admin = clinic.Admin;
        var patient = await admin.CreatePatientAsync();
        var professional = await admin.ProfessionalIdAsync();
        var date = TestData.TodayInClinic().AddDays(30);
        var surRoom = await admin.PostJson("/api/rooms", new { name = $"Sur {TestData.Next()}", active = true, branchId = clinic.Sur }, HttpStatusCode.Created);
        var norte = await admin.PostJson("/api/appointments", Appointment(patient, professional, date, "09:00", clinic.Norte), HttpStatusCode.Created);
        var sur = await admin.PostJson("/api/appointments", Appointment(patient, professional, date, "10:00", clinic.Sur), HttpStatusCode.Created);
        var item = await admin.PostJson("/api/inventory/items", new
        {
            name = $"Guantes {TestData.Next()}", category = "Barrera", unit = "caja", kind = "consumible", minStock = 1, unitCost = 1,
        }, HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement(4, clinic.Norte), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement(6, clinic.Sur), HttpStatusCode.Created);
        var supplier = await admin.PostJson("/api/inventory/suppliers", new { name = $"Proveedor {TestData.Next()}" }, HttpStatusCode.Created);
        await admin.PostJson("/api/inventory/purchase-orders", new
        {
            supplierId = supplier.Id(), notes = "", branchId = clinic.Sur, lines = new[] { new { itemId = item.Id(), quantity = 2, unitCost = 1, expirationDate = "" } },
        }, HttpStatusCode.Created);
        return new Data(patient!, surRoom!, norte!, sur!, item!, date);
    }

    [Fact]
    public async Task Con_alcance_de_sedes_no_ve_ni_crea_nada_de_otra_sede()
    {
        var clinic = await ClinicAsync();
        var data = await DataAsync(clinic);
        var norte = (await api.StaffAccountAsync(clinic.Admin, "recepcion", scope: "sedes", branches: [clinic.Norte])).Client;

        Assert.Equal([clinic.Norte], (await norte.GetJson("/api/branches/mine"))!.AsArray().Select(branch => branch.Id()));
        Assert.DoesNotContain((await norte.GetJson("/api/rooms"))!.AsArray(), room => room.Str("id") == data.SurRoom.Str("id"));

        var appointments = (await norte.GetJson($"/api/appointments?from={data.Date.Iso()}&to={data.Date.Iso()}"))!.AsArray();
        Assert.Equal([data.NorteAppointment.Id()], appointments.Select(appointment => appointment.Id()));
        await norte.GetJson($"/api/appointments/{data.SurAppointment.Id()}", HttpStatusCode.NotFound);

        // El stock es el de Norte; los movimientos y las órdenes de Sur no se ven.
        var item = await norte.GetJson($"/api/inventory/items/{data.Item.Id()}");
        Assert.Equal(4, item!["stock"]!.GetValue<int>());
        Assert.Equal([clinic.Norte.ToString()], item["branches"]!.AsArray().Select(branch => branch.Str("branchId")));
        Assert.All((await norte.GetJson($"/api/inventory/items/{data.Item.Id()}/movements"))!.AsArray(),
            movement => Assert.Equal(clinic.Norte.ToString(), movement.Str("branchId")));
        Assert.Empty((await norte.GetJson("/api/inventory/purchase-orders"))!.AsArray());

        // No crea nada en Sur.
        var professional = await clinic.Admin.ProfessionalIdAsync();
        await norte.PostJson("/api/appointments", Appointment(data.Patient, professional, data.Date, "11:00", clinic.Sur), HttpStatusCode.BadRequest);
        await norte.PostJson($"/api/inventory/items/{data.Item.Id()}/movements", Movement(1, clinic.Sur), HttpStatusCode.BadRequest);
        // Sin sede, la de su alcance.
        var created = await norte.PostJson("/api/appointments", new
        {
            patientId = data.Patient.Str("id"), professionalId = professional.ToString(), treatmentId = "", roomId = "",
            date = data.Date.Iso(), startTime = "12:00", endTime = "12:30", notes = "",
        }, HttpStatusCode.Created);
        Assert.Equal(clinic.Norte.ToString(), created.Str("branchId"));

        // Los pacientes no se limitan (D4).
        await norte.GetJson($"/api/patients/{data.Patient.Id()}");
    }

    [Fact]
    public async Task Con_alcance_de_clinica_ve_las_dos_sedes()
    {
        var clinic = await ClinicAsync();
        var data = await DataAsync(clinic);
        var all = (await api.StaffAccountAsync(clinic.Admin, "recepcion", scope: "clinica", branches: [clinic.Norte])).Client;

        Assert.Equal(2, (await all.GetJson("/api/branches/mine"))!.AsArray().Count);
        Assert.Equal(2, (await all.GetJson($"/api/appointments?from={data.Date.Iso()}&to={data.Date.Iso()}"))!.AsArray().Count);
        Assert.Equal(10, (await all.GetJson($"/api/inventory/items/{data.Item.Id()}"))!["stock"]!.GetValue<int>());
        Assert.Single((await all.GetJson("/api/inventory/purchase-orders"))!.AsArray());
    }

    [Fact]
    public async Task La_historia_no_se_limita_por_sede()
    {
        var clinic = await ClinicAsync();
        var patient = await clinic.Admin.CreatePatientAsync();
        var professional = await clinic.Admin.ProfessionalIdAsync();
        var body = ClinicalHistoryTests.EncounterBody(professional);
        body["branchId"] = clinic.Sur.ToString();
        var encounter = await clinic.Admin.PostJson($"/api/clinical-history/patients/{patient.Id()}/encounters", body, HttpStatusCode.Created);

        var role = (await clinic.Admin.PostJson("/api/access-roles",
            new { name = $"Historias {TestData.Next()}", modules = new[] { "panel", "pacientes", "historia_clinica", "historias_todas" }, active = true, description = "" },
            HttpStatusCode.Created)).Id();
        var norte = (await api.StaffAccountAsync(clinic.Admin, "recepcion", scope: "sedes", branches: [clinic.Norte], accessRoleIds: [role])).Client;

        var list = (await norte.GetJson($"/api/clinical-history/encounters?patientId={patient.Id()}"))!["items"]!.AsArray();
        Assert.Equal([encounter.Id()], list.Select(item => item.Id()));
    }

    [Fact]
    public async Task El_administrador_siempre_ve_toda_la_clinica_y_sedes_pide_una_sede()
    {
        var clinic = await ClinicAsync();
        var admin = await api.StaffAccountAsync(clinic.Admin, "admin");
        var error = await clinic.Admin.PutJson($"/api/staff/{admin.StaffId}", ClinicKit.ScopeBody("sedes", [clinic.Norte]), HttpStatusCode.BadRequest);
        Assert.True(error.HasError("scope"));

        var recepcion = await api.StaffAccountAsync(clinic.Admin, "recepcion");
        var empty = await clinic.Admin.PutJson($"/api/staff/{recepcion.StaffId}", ClinicKit.ScopeBody("sedes", []), HttpStatusCode.BadRequest);
        Assert.True(empty.HasError("scope"));
        var unknown = await clinic.Admin.PutJson($"/api/staff/{recepcion.StaffId}", ClinicKit.ScopeBody("inventado", [clinic.Norte]), HttpStatusCode.BadRequest);
        Assert.True(unknown.HasError("scope"));
    }

    /// <summary>El front siempre manda las sedes al guardar la ficha: sin cambiarlas ni el alcance, la sesión sigue.</summary>
    [Fact]
    public async Task Guardar_la_ficha_sin_cambiar_el_alcance_ni_las_sedes_no_cierra_la_sesion()
    {
        var clinic = await ClinicAsync();
        var account = await api.StaffAccountAsync(clinic.Admin, "recepcion", scope: "sedes", branches: [clinic.Norte]);
        var login = await api.CookieClient().PostAsJsonAsync("/api/auth/login", new { email = account.Email, password = account.Password });
        var cookie = login.RefreshCookie()!;

        await clinic.Admin.PutJson($"/api/staff/{account.StaffId}", ClinicKit.ScopeBody("sedes", [clinic.Norte]), HttpStatusCode.OK);
        var renewed = await api.PostWithCookieAsync("/api/auth/refresh", cookie);
        Assert.Equal(HttpStatusCode.OK, renewed.StatusCode);

        // Con alcance "toda la clínica", cambiar las sedes no cambia lo que ve: tampoco cierra la sesión.
        var all = await api.StaffAccountAsync(clinic.Admin, "recepcion", scope: "clinica", branches: [clinic.Norte]);
        var allLogin = await api.CookieClient().PostAsJsonAsync("/api/auth/login", new { email = all.Email, password = all.Password });
        await clinic.Admin.PutJson($"/api/staff/{all.StaffId}", ClinicKit.ScopeBody("clinica", [clinic.Norte, clinic.Sur]), HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.OK, (await api.PostWithCookieAsync("/api/auth/refresh", allLogin.RefreshCookie()!)).StatusCode);
    }

    [Fact]
    public async Task El_cambio_de_alcance_cierra_las_sesiones_y_se_aplica_en_la_nueva()
    {
        var clinic = await ClinicAsync();
        var account = await api.StaffAccountAsync(clinic.Admin, "recepcion");
        Assert.Equal("clinica", (await account.Client.GetJson("/api/auth/me")).Str("scope"));
        var login = await api.CookieClient().PostAsJsonAsync("/api/auth/login", new { email = account.Email, password = account.Password });
        var cookie = login.RefreshCookie()!;

        var saved = await clinic.Admin.PutJson($"/api/staff/{account.StaffId}", ClinicKit.ScopeBody("sedes", [clinic.Sur]), HttpStatusCode.OK);
        Assert.Equal("sedes", saved!["person"].Str("scope"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.PostWithCookieAsync("/api/auth/refresh", cookie)).StatusCode);
        var session = await api.SessionAsync(account.Email, account.Password, null);
        Assert.Equal("sedes", session["user"].Str("scope"));
        Assert.Equal([clinic.Sur.ToString()], session["user"]!["branchIds"]!.AsArray().Select(id => id!.GetValue<string>()));
    }
}
