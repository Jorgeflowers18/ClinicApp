using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Institution;

/// <summary>
/// Las clínicas al arrancar (MC-01 § 5). Una base recién migrada no tiene ninguna clínica (PL-00): todas se crean con
/// <see cref="InstitutionProvisioning"/>.
/// <list type="bullet">
/// <item><b>En desarrollo:</b> "ClinicApp Odontología" (<c>demo</c>), donde van las cuentas de prueba, y "Clínica prueba"
/// (<c>prueba</c>), para probar la elección de clínica. Las pruebas usan esos nombres y códigos.</item>
/// <item><b>En cualquier entorno, hasta PL-05:</b> con <c>Seed:InstitutionSlug</c>, si esa clínica no existe se crea con
/// <c>Seed:InstitutionName</c> y <c>Seed:InstitutionTimeZone</c>.</item>
/// </list>
/// </summary>
public static class InstitutionSeeder
{
    public const string DevelopmentSlug = "demo";
    public const string DevelopmentName = "ClinicApp Odontología";
    public const string DevelopmentSecondSlug = "prueba";

    public static async Task SeedInstitutionAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<InstitutionProfile>>();

        try
        {
            if (app.Environment.IsDevelopment())
            {
                await CreateIfMissingAsync(db, tenant, logger, DevelopmentName, DevelopmentSlug, Common.ClinicClock.DefaultTimeZone);
                await CreateIfMissingAsync(db, tenant, logger, "Clínica prueba", DevelopmentSecondSlug, Common.ClinicClock.DefaultTimeZone);
            }

            if (app.Configuration["Seed:InstitutionSlug"]?.Trim().ToLowerInvariant() is { Length: > 0 } slug)
            {
                var name = app.Configuration["Seed:InstitutionName"] ?? DevelopmentName;
                var timeZone = app.Configuration["Seed:InstitutionTimeZone"] ?? app.Configuration["Clinic:DefaultTimeZone"] ?? Common.ClinicClock.DefaultTimeZone;
                if (!InstitutionProvisioning.IsValidTimeZone(timeZone))
                {
                    logger.LogError("Seed:InstitutionTimeZone '{TimeZone}' no existe. No se creó la clínica.", timeZone);
                    return;
                }
                await CreateIfMissingAsync(db, tenant, logger, name, slug, timeZone);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "No se pudieron crear las clínicas iniciales. ¿Están aplicadas las migraciones?");
        }
    }

    /// <summary>El id de la clínica con ese código, o <c>null</c> si no existe.</summary>
    public static Task<Guid?> IdBySlugAsync(AppDbContext db, string slug) =>
        db.Institutions.Where(institution => institution.Slug == slug).Select(institution => (Guid?)institution.Id).FirstOrDefaultAsync();

    private static async Task CreateIfMissingAsync(
        AppDbContext db, TenantContext tenant, ILogger logger, string name, string slug, string timeZone)
    {
        if (await db.Institutions.AnyAsync(institution => institution.Slug == slug)) return;
        await InstitutionProvisioning.CreateAsync(db, tenant, name, slug, timeZone, CancellationToken.None);
        logger.LogInformation("Se creó la clínica {Name} ({Slug}).", name, slug);
    }
}
