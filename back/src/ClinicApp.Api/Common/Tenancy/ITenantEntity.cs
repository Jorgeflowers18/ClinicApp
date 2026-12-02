namespace ClinicApp.Api.Common.Tenancy;

/// <summary>
/// Entidad de una clínica (MC-01): lleva <c>institution_id</c>. Toda consulta se limita sola a la clínica de la sesión
/// (filtro global de <see cref="TenantQueryFilters"/>) y, al guardar, <see cref="TenantSaveChangesInterceptor"/> le pone
/// la clínica de la sesión. <c>TenantCoverageTests</c> falla si una entidad con <c>InstitutionId</c> no la implementa.
/// </summary>
public interface ITenantEntity
{
    Guid InstitutionId { get; set; }
}
