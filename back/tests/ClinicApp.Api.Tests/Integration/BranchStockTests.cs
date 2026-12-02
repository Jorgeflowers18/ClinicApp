using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>MC-02: el stock, los lotes, el mínimo y las órdenes de compra por sede, en una clínica nueva con Norte y Sur.</summary>
[Collection(ApiCollection.Name)]
public class BranchStockTests(ApiFactory api)
{
    private async Task<(HttpClient Admin, Guid Norte, Guid Sur, JsonNode Item)> ClinicWithItemAsync(int minStock = 2)
    {
        var admin = await api.NewClinicAdminAsync();
        var branches = await admin.SetBranchesAsync("Norte", "Sur");
        var item = await admin.PostJson("/api/inventory/items", new
        {
            name = $"Guantes {TestData.Next()}", category = "Barrera", unit = "caja", kind = "consumible", minStock, unitCost = 1,
        }, HttpStatusCode.Created);
        return (admin, branches["Norte"], branches["Sur"], item!);
    }

    private static object Movement(string type, int quantity, Guid branch, string expiration = "") =>
        new { type, quantity, reason = "Prueba", expirationDate = expiration, branchId = branch.ToString() };

    private static JsonNode? BranchOf(JsonNode? item, Guid branch) =>
        item!["branches"]!.AsArray().Single(entry => entry.Str("branchId") == branch.ToString());

    [Fact]
    public async Task Cada_sede_tiene_su_stock_y_el_total_es_la_suma()
    {
        var (admin, norte, sur, item) = await ClinicWithItemAsync();
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 10, norte), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 3, sur), HttpStatusCode.Created);

        var read = await admin.GetJson($"/api/inventory/items/{item.Id()}");
        Assert.Equal(13, read!["stock"]!.GetValue<int>());
        Assert.Equal(10, BranchOf(read, norte)!["stock"]!.GetValue<int>());
        Assert.Equal(3, BranchOf(read, sur)!["stock"]!.GetValue<int>());
        Assert.Equal(3, (await admin.GetJson($"/api/inventory/items/{item.Id()}?branchId={sur}"))!["stock"]!.GetValue<int>());

        // Una salida en Norte no toca Sur, y una salida en Sur mayor a su stock no pasa aunque Norte tenga.
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("salida", 4, norte), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("salida", 5, sur), HttpStatusCode.BadRequest);
        read = await admin.GetJson($"/api/inventory/items/{item.Id()}");
        Assert.Equal(6, BranchOf(read, norte)!["stock"]!.GetValue<int>());
        Assert.Equal(3, BranchOf(read, sur)!["stock"]!.GetValue<int>());
        Assert.Equal(9, read!["stock"]!.GetValue<int>());
    }

    [Fact]
    public async Task La_salida_sigue_FEFO_dentro_de_la_sede()
    {
        var (admin, norte, sur, item) = await ClinicWithItemAsync();
        var soon = TestData.TodayInClinic().AddDays(10).Iso();
        var later = TestData.TodayInClinic().AddDays(90).Iso();
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 5, sur, soon), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 5, norte, later), HttpStatusCode.Created);

        // En Norte sale del lote de Norte, aunque el de Sur venza antes.
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("salida", 2, norte), HttpStatusCode.Created);
        var lots = (await admin.GetJson($"/api/inventory/items/{item.Id()}/lots"))!.AsArray();
        Assert.Equal(5, lots.Single(lot => lot.Str("branchId") == sur.ToString())!["quantity"]!.GetValue<int>());
        Assert.Equal(3, lots.Single(lot => lot.Str("branchId") == norte.ToString())!["quantity"]!.GetValue<int>());
        Assert.Single((await admin.GetJson($"/api/inventory/items/{item.Id()}/lots?branchId={sur}"))!.AsArray());
    }

    [Fact]
    public async Task El_minimo_es_de_cada_sede()
    {
        var (admin, norte, sur, item) = await ClinicWithItemAsync(minStock: 2);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 3, norte), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 3, sur), HttpStatusCode.Created);

        var changed = await admin.PutJson($"/api/inventory/items/{item.Id()}/branches/{sur}", new { minStock = 5 }, HttpStatusCode.OK);
        Assert.False(BranchOf(changed, norte)!["critical"]!.GetValue<bool>());
        Assert.True(BranchOf(changed, sur)!["critical"]!.GetValue<bool>());

        var alerts = (await admin.GetJson("/api/alerts"))!["criticalItems"]!.AsArray().Where(entry => entry.Str("itemId") == item.Str("id")).ToList();
        Assert.Equal([sur.ToString()], alerts.Select(entry => entry.Str("branchId")));
        Assert.Equal("Sur", alerts[0].Str("branchName"));
    }

    [Fact]
    public async Task Recibir_una_orden_crea_los_lotes_en_su_sede()
    {
        var (admin, norte, sur, item) = await ClinicWithItemAsync();
        var supplier = await admin.PostJson("/api/inventory/suppliers", new { name = $"Proveedor {TestData.Next()}" }, HttpStatusCode.Created);
        var order = await admin.PostJson("/api/inventory/purchase-orders", new
        {
            supplierId = supplier.Id(), notes = "", branchId = sur, lines = new[] { new { itemId = item.Id(), quantity = 4, unitCost = 1, expirationDate = "" } },
        }, HttpStatusCode.Created);
        Assert.Equal(sur.ToString(), order.Str("branchId"));
        await admin.PostJson($"/api/inventory/purchase-orders/{order.Id()}/receive", null, HttpStatusCode.OK);

        var read = await admin.GetJson($"/api/inventory/items/{item.Id()}");
        Assert.Equal(4, BranchOf(read, sur)!["stock"]!.GetValue<int>());
        Assert.Equal(0, BranchOf(read, norte)!["stock"]!.GetValue<int>());
        Assert.Single((await admin.GetJson($"/api/inventory/purchase-orders?branchId={sur}"))!.AsArray());
        Assert.Empty((await admin.GetJson($"/api/inventory/purchase-orders?branchId={norte}"))!.AsArray());
    }

    [Fact]
    public async Task Un_tratamiento_realizado_descuenta_de_su_sede()
    {
        var (admin, norte, sur, item) = await ClinicWithItemAsync();
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 5, norte), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 5, sur), HttpStatusCode.Created);
        var treatment = await admin.PostJson("/api/treatments", new
        {
            name = $"Limpieza {TestData.Next()}", category = "Preventivo", durationMinutes = 30, price = 25, active = true,
            consumption = new[] { new { itemId = item.Id(), quantity = 2 } },
        }, HttpStatusCode.Created);
        var patient = await admin.CreatePatientAsync();

        await admin.PostJson("/api/treatment-assignments", new
        {
            treatmentId = treatment.Id(), patientId = patient.Id(), date = TestData.TodayInClinic().Iso(), branchId = sur,
        }, HttpStatusCode.Created);

        var read = await admin.GetJson($"/api/inventory/items/{item.Id()}");
        Assert.Equal(5, BranchOf(read, norte)!["stock"]!.GetValue<int>());
        Assert.Equal(3, BranchOf(read, sur)!["stock"]!.GetValue<int>());
    }

    [Fact]
    public async Task La_esterilizacion_guarda_su_sede()
    {
        var admin = await api.NewClinicAdminAsync();
        var branches = await admin.SetBranchesAsync("Norte", "Sur");
        var instrument = await admin.PostJson("/api/inventory/items", new
        {
            name = $"Pinza {TestData.Next()}", category = "Instrumental", unit = "unidad", kind = "instrumental", minStock = 0, unitCost = 1,
        }, HttpStatusCode.Created);
        var professional = await admin.ProfessionalIdAsync();

        var cycle = await admin.PostJson("/api/inventory/sterilization-cycles", new
        {
            itemIds = new[] { instrument.Id() }, performedAt = TestData.TodayInClinic().Iso(), result = "aprobado",
            responsibleProfessionalId = professional, notes = "", branchId = branches["Sur"],
        }, HttpStatusCode.Created);
        Assert.Equal(branches["Sur"].ToString(), cycle.Str("branchId"));
        Assert.Empty((await admin.GetJson($"/api/inventory/sterilization-cycles?branchId={branches["Norte"]}"))!.AsArray());
    }
}
