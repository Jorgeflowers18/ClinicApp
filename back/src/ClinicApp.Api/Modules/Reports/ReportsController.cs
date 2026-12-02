using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ClinicApp.Api.Modules.Reports;

/// <summary>
/// Reportes por periodo: /api/reports?from=YYYY-MM-DD&amp;to=YYYY-MM-DD (inclusivos, en hora de la clínica).
///
/// Roles: el resumen y la agenda los usa también la página de Inicio, que ven los tres roles, y no muestran
/// dinero: quedan abiertos a los tres. Productividad, tratamientos (trae ingresos) e inventario: solo admin.
/// </summary>
[ApiController]
[Route("api/reports")]
public class ReportsController(ReportQueries reports, ClinicClock clock, Data.AppDbContext db, Common.Tenancy.TenantContext tenant) : ControllerBase
{
    [HttpGet("summary")]
    [RequireModule(AccessModules.Panel, AccessModules.Reportes)]
    public Task<ActionResult<ReportsSummary>> Summary([FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? branchId, CancellationToken cancellationToken) =>
        Run(from, to, branchId, cancellationToken, period => reports.SummaryAsync(period, cancellationToken));

    [HttpGet("agenda")]
    [RequireModule(AccessModules.Panel, AccessModules.Reportes)]
    public Task<ActionResult<AgendaReport>> Agenda([FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? branchId, CancellationToken cancellationToken) =>
        Run(from, to, branchId, cancellationToken, period => reports.AgendaAsync(period, cancellationToken));

    [HttpGet("productivity")]
    [RequireModule(AccessModules.Reportes)]
    public Task<ActionResult<ProductivityReport>> Productivity([FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? branchId, CancellationToken cancellationToken) =>
        Run(from, to, branchId, cancellationToken, period => reports.ProductivityAsync(period, cancellationToken));

    [HttpGet("treatments")]
    [RequireModule(AccessModules.Reportes)]
    public Task<ActionResult<TreatmentsReport>> Treatments([FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? branchId, CancellationToken cancellationToken) =>
        Run(from, to, branchId, cancellationToken, period => reports.TreatmentsAsync(period, cancellationToken));

    [HttpGet("inventory")]
    [RequireModule(AccessModules.Reportes)]
    public Task<ActionResult<InventoryReport>> Inventory([FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? branchId, CancellationToken cancellationToken) =>
        Run(from, to, branchId, cancellationToken, period => reports.InventoryAsync(period, cancellationToken));

    /// <summary>Valida el periodo (400 por campo) y la sede (MC-02: sin ella, toda la clínica), y calcula el reporte.</summary>
    private async Task<ActionResult<T>> Run<T>(string? from, string? to, Guid? branchId, CancellationToken cancellationToken, Func<ReportPeriod, Task<T>> build)
    {
        var period = ReportPeriod.TryCreate(from, to, clock, out var errors);
        if (period is null)
        {
            foreach (var (field, message) in errors) ModelState.AddModelError(field, message);
            return this.ValidationError(ModelState);
        }
        var (branch, branchError) = await Institution.BranchRules.FilterAsync(db, this, branchId, cancellationToken);
        if (branchError is not null) return branchError;
        reports.Branch = branch;
        // MC-03 D8: el Inicio del médico cuenta solo sus citas.
        if (tenant.LimitsAgenda) reports.OwnProfessional = tenant.ProfessionalId ?? Guid.Empty;
        return await build(period);
    }
}
