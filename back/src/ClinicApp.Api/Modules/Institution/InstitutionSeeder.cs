using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Institution;

/// <summary>
/// Las clínicas al arrancar (MC-01 § 5). La primera clínica (<see cref="InstitutionProfile.DemoId"/>) la crea la
/// migración <c>MultiClinica</c>, así la API nunca tiene que manejar "sin clínica".
/// <list type="bullet">
/// <item><b>En cualquier entorno:</b> con <c>Seed:InstitutionSlug</c>, si esa clínica no existe se crea con
/// <c>Seed:InstitutionName</c> y <c>Seed:InstitutionTimeZone</c>. Si la primera clínica todavía está vacía (sin personal
/// ni pacientes), se usa esa en lugar de crear otra: es una instalación nueva.</item>
/// <item><b>En desarrollo:</b> además, "Clínica prueba" (<c>prueba</c>), para probar la elección de clínica.</item>
/// </list>
/// </summary>
public static class InstitutionSeeder
{
    public const string DevelopmentSecondSlug = "prueba";

    public static async Task SeedInstitutionAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<InstitutionProfile>>();

        try
        {
            if (app.Configuration["Seed:InstitutionSlug"]?.Trim().ToLowerInvariant() is { Length: > 0 } slug
                && !await db.Institutions.AnyAsync(institution => institution.Slug == slug))
            {
                var name = app.Configuration["Seed:InstitutionName"] ?? "ClinicApp Odontología";
                var timeZone = app.Configuration["Seed:InstitutionTimeZone"] ?? app.Configuration["Clinic:DefaultTimeZone"] ?? Common.ClinicClock.DefaultTimeZone;
                if (!InstitutionProvisioning.IsValidTimeZone(timeZone))
                {
                    logger.LogError("Seed:InstitutionTimeZone '{TimeZone}' no existe. No se creó la clínica.", timeZone);
                    return;
                }

                var first = await db.Institutions.FirstAsync(institution => institution.Id == InstitutionProfile.DemoId);
                if (await IsUntouchedAsync(db, first.Id))
                {
                    first.Name = name.Trim();
                    first.Slug = slug;
                    first.TimeZone = timeZone;
                    await db.SaveChangesAsync();
                    logger.LogInformation("La primera clínica pasó a ser {Name} ({Slug}).", name, slug);
                }
                else
                {
                    await InstitutionProvisioning.CreateAsync(db, tenant, name, slug, timeZone, CancellationToken.None);
                    logger.LogInformation("Se creó la clínica {Name} ({Slug}).", name, slug);
                }
            }

            if (app.Environment.IsDevelopment() && !await db.Institutions.AnyAsync(institution => institution.Slug == DevelopmentSecondSlug))
            {
                await InstitutionProvisioning.CreateAsync(db, tenant, "Clínica prueba", DevelopmentSecondSlug, Common.ClinicClock.DefaultTimeZone, CancellationToken.None);
                logger.LogInformation("Se creó la clínica de desarrollo Clínica prueba.");
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "No se pudieron crear las clínicas iniciales. ¿Están aplicadas las migraciones?");
        }
    }

    /// <summary>Sin personal ni pacientes: nadie la usó todavía.</summary>
    private static async Task<bool> IsUntouchedAsync(AppDbContext db, Guid institutionId) =>
        !await db.StaffMembers.IgnoreQueryFilters().AnyAsync(member => member.InstitutionId == institutionId)
        && !await db.Patients.IgnoreQueryFilters().AnyAsync(patient => patient.InstitutionId == institutionId);
}
