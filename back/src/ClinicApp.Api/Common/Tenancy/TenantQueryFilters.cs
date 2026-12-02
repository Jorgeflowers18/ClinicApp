using System.Linq.Expressions;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Institution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace ClinicApp.Api.Common.Tenancy;

/// <summary>
/// El aislamiento entre clínicas (MC-01 § 4), en un solo lugar:
/// <list type="bullet">
/// <item><b>Al consultar:</b> cada entidad <see cref="ITenantEntity"/> recibe el filtro
/// <c>institution_id = clínica de la sesión</c>, también en <c>Include</c>, <c>Count</c>, <c>Any</c> y <c>FromSql</c>
/// componible. Lo que corre sin sesión usa <c>IgnoreQueryFilters()</c> a propósito.</item>
/// <item><b>Al guardar:</b> lo nuevo sin clínica recibe la de la sesión; algo de otra clínica, o cambiar la clínica de
/// una fila, es un error de programación y no se guarda nada.</item>
/// </list>
/// </summary>
public static class TenantQueryFilters
{
    /// <summary>Filtro, FK a <c>institutions</c> (restrict) e índice para cada entidad de una clínica.</summary>
    public static void Apply(ModelBuilder modelBuilder, AppDbContext context)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (!typeof(ITenantEntity).IsAssignableFrom(entityType.ClrType) || entityType.BaseType is not null) continue;

            var entity = modelBuilder.Entity(entityType.ClrType);

            // e => e.InstitutionId == context.CurrentInstitutionId (EF lee la propiedad del contexto en cada consulta).
            var parameter = Expression.Parameter(entityType.ClrType, "entity");
            var body = Expression.Equal(
                Expression.Property(parameter, nameof(ITenantEntity.InstitutionId)),
                Expression.Property(Expression.Constant(context), nameof(AppDbContext.CurrentInstitutionId)));
            entity.HasQueryFilter(Expression.Lambda(body, parameter));

            var hasForeignKey = entityType.GetForeignKeys()
                .Any(key => key.Properties.Any(property => property.Name == nameof(ITenantEntity.InstitutionId)));
            if (!hasForeignKey)
            {
                entity.HasOne(typeof(InstitutionProfile)).WithMany()
                    .HasForeignKey(nameof(ITenantEntity.InstitutionId))
                    .OnDelete(DeleteBehavior.Restrict);
            }
        }
    }

    /// <summary>Antes de guardar: asigna la clínica a lo nuevo y rechaza lo de otra clínica.</summary>
    public static void Guard(ChangeTracker changeTracker, Guid institutionId)
    {
        foreach (var entry in changeTracker.Entries<ITenantEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added when entry.Entity.InstitutionId == Guid.Empty:
                    if (institutionId == Guid.Empty)
                    {
                        throw new InvalidOperationException(
                            $"{entry.Entity.GetType().Name} sin clínica: la sesión no tiene una (usa TenantContext.Use en las tareas sin sesión).");
                    }
                    entry.Entity.InstitutionId = institutionId;
                    break;
                case EntityState.Added when institutionId != Guid.Empty && entry.Entity.InstitutionId != institutionId:
                    throw new InvalidOperationException($"{entry.Entity.GetType().Name} de otra clínica: no se guarda.");
                case EntityState.Modified when entry.Property(entity => entity.InstitutionId).IsModified:
                    throw new InvalidOperationException($"No se puede cambiar la clínica de {entry.Entity.GetType().Name}.");
            }
        }
    }
}
