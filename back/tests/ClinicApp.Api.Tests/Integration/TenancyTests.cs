using System.Net;
using ClinicApp.Api.Modules.Institution;
using Microsoft.Extensions.DependencyInjection;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MC-01: ninguna clínica ve los datos de otra. A es la primera clínica (admin@clinica.com) y B, "Clínica prueba"
/// (admin2@clinica.com).
/// </summary>
[Collection(ApiCollection.Name)]
public class TenancyTests(ApiFactory api)
{
    [Fact]
    public async Task Los_pacientes_de_una_clinica_no_existen_para_la_otra()
    {
        var a = await api.As("admin");
        var b = await api.SecondAdminAsync();
        var document = TestData.DocumentId();
        var patient = await a.PostJson("/api/patients", TestData.PatientBody(document), HttpStatusCode.Created);

        // Ni en la lista ni por id.
        var listed = await b.GetJson($"/api/patients?search={document}");
        Assert.Empty(listed!["items"]!.AsArray());
        await b.GetJson($"/api/patients/{patient.Id()}", HttpStatusCode.NotFound);
        await b.PutJson($"/api/patients/{patient.Id()}", TestData.PatientBody(document, firstName: "Otra"), HttpStatusCode.NotFound);
        await b.Delete($"/api/patients/{patient.Id()}", HttpStatusCode.NotFound);
        var unchanged = await a.GetJson($"/api/patients/{patient.Id()}");
        Assert.Equal("María", unchanged.Str("firstName"));

        // La misma cédula se registra en las dos; repetida en la misma clínica, no.
        await b.PostJson("/api/patients", TestData.PatientBody(document), HttpStatusCode.Created);
        await a.PostJson("/api/patients", TestData.PatientBody(document), HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Lo_que_crea_una_clinica_queda_en_ella_sin_enviarla()
    {
        var b = await api.SecondAdminAsync();
        var created = await b.PostJson("/api/patients", TestData.PatientBody(), HttpStatusCode.Created);

        await using var scope = api.Db();
        var row = await scope.Context.Patients.IgnoreQueryFilters().SingleAsync(patient => patient.Id == created.Id());
        Assert.Equal(await api.SecondClinicIdAsync(), row.InstitutionId);
    }

    [Fact]
    public async Task El_numero_de_historia_es_correlativo_en_cada_clinica()
    {
        var a = await api.As("admin");
        var b = await api.SecondAdminAsync();

        var a1 = await a.PostJson("/api/patients", TestData.PatientBody(), HttpStatusCode.Created);
        var b1 = await b.PostJson("/api/patients", TestData.PatientBody(), HttpStatusCode.Created);
        var a2 = await a.PostJson("/api/patients", TestData.PatientBody(), HttpStatusCode.Created);
        var b2 = await b.PostJson("/api/patients", TestData.PatientBody(), HttpStatusCode.Created);

        Assert.Equal(Number(a1) + 1, Number(a2));
        Assert.Equal(Number(b1) + 1, Number(b2));

        static int Number(System.Text.Json.Nodes.JsonNode? patient) => int.Parse(patient.Str("clinicalRecordNumber")["HC-".Length..]);
    }

    [Fact]
    public async Task El_inventario_y_los_tratamientos_son_de_cada_clinica()
    {
        var a = await api.As("admin");
        var b = await api.SecondAdminAsync();
        var name = $"Guantes {TestData.Next()}";
        var item = await a.PostJson("/api/inventory/items", new
        {
            name, category = "Barrera", unit = "caja", kind = "consumible", minStock = 1, unitCost = 1,
        }, HttpStatusCode.Created);
        var treatment = await a.PostJson("/api/treatments", new
        {
            name = $"Limpieza {TestData.Next()}", category = "Preventivo", durationMinutes = 30, price = 25, active = true, consumption = Array.Empty<object>(),
        }, HttpStatusCode.Created);

        var items = await b.GetJson($"/api/inventory/items?search={Uri.EscapeDataString(name)}");
        Assert.Empty(items!["items"]!.AsArray());
        await b.GetJson($"/api/inventory/items/{item.Id()}", HttpStatusCode.NotFound);
        await b.PostJson($"/api/inventory/items/{item.Id()}/movements", new { type = "entrada", quantity = 5, reason = "Compra", expirationDate = "" }, HttpStatusCode.NotFound);
        await b.GetJson($"/api/treatments/{treatment.Id()}", HttpStatusCode.NotFound);

        // Una referencia de la otra clínica dentro de un cuerpo: 400, como si no existiera.
        var supplier = await b.PostJson("/api/inventory/suppliers", new { name = $"Proveedor {TestData.Next()}" }, HttpStatusCode.Created);
        await b.PostJson("/api/inventory/purchase-orders", new
        {
            supplierId = supplier.Id(), notes = "", lines = new[] { new { itemId = item.Id(), quantity = 1, unitCost = 1, expirationDate = "" } },
        }, HttpStatusCode.BadRequest);

        // Una salida en A no toca nada de B.
        await a.PostJson($"/api/inventory/items/{item.Id()}/movements", new { type = "entrada", quantity = 5, reason = "Compra", expirationDate = "" }, HttpStatusCode.Created);
        Assert.Equal(5, (await a.GetJson($"/api/inventory/items/{item.Id()}"))!["stock"]!.GetValue<int>());
    }

    [Fact]
    public async Task Una_cita_no_usa_pacientes_ni_profesionales_de_otra_clinica()
    {
        var a = await api.As("admin");
        var b = await api.SecondAdminAsync();
        var patient = await a.CreatePatientAsync();
        var professional = await a.ProfessionalIdAsync();

        await b.PostJson("/api/appointments", new
        {
            patientId = patient.Str("id"), professionalId = professional.ToString(), treatmentId = "", roomId = "",
            date = TestData.TodayInClinic().AddDays(30).Iso(), startTime = "09:00", endTime = "09:30", notes = "",
        }, HttpStatusCode.BadRequest);
        Assert.Empty((await b.GetJson("/api/professionals"))!.AsArray());
    }

    [Fact]
    public async Task Roles_y_plantillas_son_de_cada_clinica()
    {
        var a = await api.As("admin");
        var b = await api.SecondAdminAsync();

        var aRoles = (await a.GetJson("/api/access-roles"))!.AsArray().Select(role => role.Id()).ToHashSet();
        var bRoles = (await b.GetJson("/api/access-roles"))!.AsArray().Select(role => role.Id()).ToList();
        Assert.Equal(4, bRoles.Count); // los cuatro roles de sistema (MC-03: también Jefe de inventario)
        Assert.DoesNotContain(bRoles, aRoles.Contains);

        // MC-01 D6: la clínica nueva tiene su propia copia de las plantillas.
        var aTemplates = (await a.GetJson("/api/messaging/templates"))!["templates"]!.AsArray().Select(template => template.Id()).ToHashSet();
        var bTemplates = (await b.GetJson("/api/messaging/templates"))!["templates"]!.AsArray().Select(template => template.Id()).ToList();
        Assert.Equal(aTemplates.Count, bTemplates.Count);
        Assert.DoesNotContain(bTemplates, aTemplates.Contains);
    }

    [Fact]
    public async Task El_perfil_y_la_zona_horaria_son_de_cada_clinica()
    {
        var b = await api.SecondAdminAsync();
        var profile = await b.GetJson("/api/institution/profile");
        Assert.Equal("Clínica prueba", profile.Str("name"));
        Assert.Equal(ClinicKit.SecondSlug, profile.Str("slug"));

        // MC-01 D5: cada clínica con su zona; la de B, de Kiritimati (UTC+14), y la de A, de Guayaquil (UTC-5).
        var secondId = await api.SecondClinicIdAsync();
        await using (var scope = api.Db(secondId))
        {
            await scope.Context.Institutions.Where(institution => institution.Id == secondId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(institution => institution.TimeZone, "Pacific/Kiritimati"));
        }
        var zones = api.Services.GetRequiredService<Common.InstitutionTimeZones>();
        zones.Invalidate(secondId);
        try
        {
            await using var inA = api.Db();
            await using var inB = api.Db(secondId);
            var clockA = inA.Services.GetRequiredService<Common.ClinicClock>();
            var clockB = inB.Services.GetRequiredService<Common.ClinicClock>();
            Assert.Equal(19, Math.Round((clockB.LocalNow - clockA.LocalNow).TotalHours));
        }
        finally
        {
            await using var scope = api.Db(secondId);
            await scope.Context.Institutions.Where(institution => institution.Id == secondId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(institution => institution.TimeZone, Common.ClinicClock.DefaultTimeZone));
            zones.Invalidate(secondId);
        }
    }

    [Fact]
    public async Task Una_zona_horaria_que_no_existe_se_rechaza()
    {
        var b = await api.SecondAdminAsync();
        var profile = (await b.GetJson("/api/institution/profile"))!.AsObject();
        var body = new Dictionary<string, object?>
        {
            ["name"] = profile.Str("name"), ["subtitle"] = "", ["legalName"] = "", ["ruc"] = "", ["phone"] = "", ["email"] = "",
            ["address"] = "", ["website"] = "", ["logoText"] = "CP", ["logoImage"] = null, ["notes"] = "", ["hours"] = "",
            ["timeZone"] = "Marte/Olimpo",
            ["branches"] = profile["branches"]!.AsArray().Select(branch => new { id = branch.Str("id"), name = branch.Str("name"), address = "", phone = "", hours = "", isMain = branch!["isMain"]!.GetValue<bool>() }).ToArray(),
        };
        var error = await b.PutJson("/api/institution/profile", body, HttpStatusCode.BadRequest);
        Assert.True(error.HasError("timeZone"));
    }
}
