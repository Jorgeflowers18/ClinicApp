using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Institution;

/// <summary>
/// La sede de lo que se crea (MC-02):
/// <list type="bullet">
/// <item><b>D1, la sede por defecto:</b> sin <c>branchId</c>, la <b>sede principal</b> de la clínica (siempre activa). Así
/// una clínica de un solo local no ve ningún cambio, y el frontend sigue funcionando mientras no tenga el selector de
/// sede. (Lo aprobado pedía "Elige la sede" con varias sedes; se cambió al implementar: el perfil ya permite varias
/// sedes, y sin selector cada alta fallaría.)</item>
/// <item><b>De la clínica:</b> una sede de otra clínica no se encuentra (filtro de MC-01): <c>400</c> "La sede no
/// existe".</item>
/// <item><b>D2, activa:</b> una sede inactiva no recibe nada nuevo: <c>409</c> "La sede está inactiva".</item>
/// </list>
/// </summary>
public static class BranchRules
{
    /// <summary>Solo si la clínica no tiene ninguna sede activa.</summary>
    public const string Required = "Elige la sede";
    public const string NotFound = "La sede no existe";
    public const string Inactive = "La sede está inactiva";

    /// <summary>El resultado: la sede, o el error para responder.</summary>
    public sealed record Resolution(Guid BranchId, ObjectResult? Error);

    /// <summary>
    /// La sede de un cuerpo: la pedida (de la clínica y activa) o la principal. <paramref name="field"/> es el campo
    /// del error (<c>branchId</c>).
    /// </summary>
    public static async Task<Resolution> ResolveAsync(
        this AppDbContext db, ControllerBase controller, string? requested, CancellationToken cancellationToken, string field = "branchId")
    {
        // MC-03: con alcance "sedes", solo las suyas.
        var scope = db.CurrentLimitsBranches ? db.CurrentBranchIds : null;
        if (string.IsNullOrWhiteSpace(requested))
        {
            var main = await db.InstitutionBranches.Where(branch => branch.Active && (scope == null || scope.Contains(branch.Id)))
                .OrderByDescending(branch => branch.IsMain).ThenBy(branch => branch.Position)
                .Select(branch => (Guid?)branch.Id).FirstOrDefaultAsync(cancellationToken);
            if (main is { } mainId) return new(mainId, null);
            controller.ModelState.AddModelError(field, Required);
            return new(Guid.Empty, controller.ValidationError(controller.ModelState));
        }

        if (!Guid.TryParse(requested, out var id) || (scope is not null && !scope.Contains(id))
            || await db.InstitutionBranches.FirstOrDefaultAsync(branch => branch.Id == id, cancellationToken) is not { } found)
        {
            controller.ModelState.AddModelError(field, NotFound);
            return new(Guid.Empty, controller.ValidationError(controller.ModelState));
        }
        return found.Active ? new(found.Id, null) : new(Guid.Empty, controller.FieldConflict(field, Inactive));
    }

    /// <summary>Un filtro <c>?branchId=</c>: null sin él; una sede que no es de la clínica da <c>400</c>.</summary>
    public static async Task<(Guid? BranchId, ObjectResult? Error)> FilterAsync(
        this AppDbContext db, ControllerBase controller, Guid? requested, CancellationToken cancellationToken)
    {
        if (requested is not { } id) return (null, null);
        var outOfScope = db.CurrentLimitsBranches && !db.CurrentBranchIds.Contains(id);
        if (!outOfScope && await db.InstitutionBranches.AnyAsync(branch => branch.Id == id, cancellationToken)) return (id, null);
        controller.ModelState.AddModelError("branchId", NotFound);
        return (null, controller.ValidationError(controller.ModelState));
    }
}
