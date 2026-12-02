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
            var self = Expression.Constant(context);
            Expression body = Expression.Equal(
                Expression.Property(parameter, nameof(ITenantEntity.InstitutionId)),
                Expression.Property(self, nameof(AppDbContext.CurrentInstitutionId)));

            // MC-03 D1: con alcance "sedes", solo las de la sesión. Las citas, salvo en la agenda propia (D7).
            if (typeof(IBranchEntity).IsAssignableFrom(entityType.ClrType))
            {
                var limits = entityType.ClrType == typeof(Modules.Appointments.Appointment)
                    ? nameof(AppDbContext.CurrentLimitsAgendaBranches)
                    : nameof(AppDbContext.CurrentLimitsBranches);
                body = Expression.AndAlso(body, Limited(self, limits, nameof(AppDbContext.CurrentBranchIds),
                    Expression.Property(parameter, nameof(IBranchEntity.BranchId))));
            }
            // Los bloqueos: el de un profesional (sin sede) vale en todas.
            if (entityType.ClrType == typeof(Modules.Appointments.ScheduleBlock))
            {
                var branch = Expression.Property(parameter, nameof(Modules.Appointments.ScheduleBlock.BranchId));
                body = Expression.AndAlso(body, Expression.OrElse(
                    Expression.Equal(branch, Expression.Constant(null, typeof(Guid?))),
                    Limited(self, nameof(AppDbContext.CurrentLimitsAgendaBranches), nameof(AppDbContext.CurrentBranchIds), Expression.Property(branch, "Value"))));
            }
            // MC-03 D6: la historia clínica, solo la de sus pacientes.
            if (typeof(IClinicalHistoryEntity).IsAssignableFrom(entityType.ClrType))
            {
                body = Expression.AndAlso(body, Limited(self, nameof(AppDbContext.CurrentLimitsHistory), nameof(AppDbContext.CurrentOwnPatientIds),
                    Expression.Property(parameter, nameof(IClinicalHistoryEntity.PatientId))));
            }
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

    /// <summary><c>!context.{limits} || context.{ids}.Contains(value)</c>.</summary>
    private static Expression Limited(Expression context, string limits, string ids, Expression value)
    {
        var contains = typeof(Enumerable).GetMethods().Single(method => method.Name == nameof(Enumerable.Contains) && method.GetParameters().Length == 2)
            .MakeGenericMethod(typeof(Guid));
        return Expression.OrElse(
            Expression.Not(Expression.Property(context, limits)),
            Expression.Call(contains, Expression.Property(context, ids), value));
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
