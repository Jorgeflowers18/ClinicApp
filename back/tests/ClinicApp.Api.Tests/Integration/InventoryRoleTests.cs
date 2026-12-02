using System.Net;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>MC-03: el rol Jefe de inventario (D9, D10) y el módulo de inventario como permiso.</summary>
[Collection(ApiCollection.Name)]
public class InventoryRoleTests(ApiFactory api)
{
    private static object Item(string kind = "consumible") => new
    {
        name = $"Insumo {TestData.Next()}", category = "Consumibles", unit = "unidad", kind, minStock = 1, unitCost = 1,
    };

    private static object Movement(string type, int quantity, Guid? branch = null) =>
        new { type, quantity, reason = "Prueba", expirationDate = "", branchId = branch?.ToString() };

    [Fact]
    public async Task El_jefe_de_inventario_lleva_el_inventario_y_nada_mas()
    {
        var admin = await api.NewClinicAdminAsync();
        var boss = (await api.StaffAccountAsync(admin, "inventario")).Client;

        var item = await boss.PostJson("/api/inventory/items", Item(), HttpStatusCode.Created);
        await boss.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 5), HttpStatusCode.Created);
        await boss.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("salida", 2), HttpStatusCode.Created);
        var supplier = await boss.PostJson("/api/inventory/suppliers", new { name = $"Proveedor {TestData.Next()}" }, HttpStatusCode.Created);
        await boss.PostJson("/api/inventory/purchase-orders", new
        {
            supplierId = supplier.Id(), notes = "", lines = new[] { new { itemId = item.Id(), quantity = 3, unitCost = 1, expirationDate = "" } },
        }, HttpStatusCode.Created);
        var instrument = await boss.PostJson("/api/inventory/items", Item("instrumental"), HttpStatusCode.Created);
        await boss.PostJson("/api/inventory/sterilization-cycles", new
        {
            itemIds = new[] { instrument.Id() }, performedAt = TestData.TodayInClinic().Iso(), result = "aprobado",
            responsibleProfessionalId = await admin.ProfessionalIdAsync(), notes = "",
        }, HttpStatusCode.Created);
        Assert.Equal(3, (await boss.GetJson($"/api/inventory/items/{item.Id()}"))!["stock"]!.GetValue<int>());

        // Sin pacientes, citas ni historia.
        await boss.GetJson("/api/patients", HttpStatusCode.Forbidden);
        await boss.GetJson($"/api/appointments?from={TestData.TodayInClinic().Iso()}&to={TestData.TodayInClinic().Iso()}", HttpStatusCode.Forbidden);
        Assert.Equal(["panel", "inventario"], (await boss.GetJson("/api/auth/me"))!["modules"]!.AsArray().Select(module => module!.GetValue<string>()));
    }

    [Fact]
    public async Task El_encargado_de_una_bodega_no_ve_ni_mueve_el_stock_de_otra()
    {
        var admin = await api.NewClinicAdminAsync();
        var branches = await admin.SetBranchesAsync("Norte", "Sur");
        var item = await admin.PostJson("/api/inventory/items", Item(), HttpStatusCode.Created);
        await admin.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 7, branches["Sur"]), HttpStatusCode.Created);
        var keeper = (await api.StaffAccountAsync(admin, "inventario", scope: "sedes", branches: [branches["Norte"]])).Client;

        Assert.Equal(0, (await keeper.GetJson($"/api/inventory/items/{item.Id()}"))!["stock"]!.GetValue<int>());
        Assert.Empty((await keeper.GetJson($"/api/inventory/items/{item.Id()}/lots"))!.AsArray());
        await keeper.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("salida", 1, branches["Sur"]), HttpStatusCode.BadRequest);
        await keeper.GetJson($"/api/inventory/items/{item.Id()}?branchId={branches["Sur"]}", HttpStatusCode.BadRequest);
        // En su bodega, sí.
        await keeper.PostJson($"/api/inventory/items/{item.Id()}/movements", Movement("entrada", 2, branches["Norte"]), HttpStatusCode.Created);
        Assert.Equal(2, (await keeper.GetJson($"/api/inventory/items/{item.Id()}"))!["stock"]!.GetValue<int>());
        Assert.Equal(9, (await admin.GetJson($"/api/inventory/items/{item.Id()}"))!["stock"]!.GetValue<int>());
    }

    [Fact]
    public async Task Sin_el_modulo_de_inventario_la_recepcion_no_entra()
    {
        var admin = await api.NewClinicAdminAsync();
        var withoutInventory = (await admin.PostJson("/api/access-roles",
            new { name = $"Recepción sin bodega {TestData.Next()}", modules = new[] { "panel", "pacientes", "citas" }, active = true, description = "" },
            HttpStatusCode.Created)).Id();

        var limited = (await api.StaffAccountAsync(admin, "recepcion", accessRoleIds: [withoutInventory])).Client;
        await limited.GetJson("/api/inventory/items", HttpStatusCode.Forbidden);

        var reception = (await api.StaffAccountAsync(admin, "recepcion")).Client;
        await reception.GetJson("/api/inventory/items");
    }
}
