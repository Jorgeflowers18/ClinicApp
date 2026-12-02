using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>
/// MC-01 § 4: toda tabla con <c>institution_id</c> se filtra por la clínica de la sesión. Si alguien agrega una entidad
/// con <c>InstitutionId</c> y se olvida de <see cref="ITenantEntity"/>, esta prueba falla antes de que una clínica vea
/// datos de otra.
/// </summary>
public class TenantCoverageTests
{
    /// <summary>Las que llevan la clínica sin filtro, a propósito.</summary>
    private static readonly Type[] Unfiltered = [typeof(RefreshToken)];

    private static AppDbContext Context() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql("Host=localhost;Database=sin_conexion")
        .UseSnakeCaseNamingConvention()
        .Options);

    [Fact]
    public void Toda_entidad_con_clinica_tiene_su_filtro()
    {
        using var context = Context();
        var missing = context.Model.GetEntityTypes()
            .Where(entity => entity.FindProperty(nameof(ITenantEntity.InstitutionId)) is not null)
            .Where(entity => !Unfiltered.Contains(entity.ClrType))
            .Where(entity => !typeof(ITenantEntity).IsAssignableFrom(entity.ClrType) || entity.GetDeclaredQueryFilters().Count == 0)
            .Select(entity => entity.ClrType.Name)
            .ToList();

        Assert.Empty(missing);
    }
}
