using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Appointments;

/// <summary>
/// En desarrollo, si la clínica de desarrollo (<c>demo</c>) no tiene profesionales ni consultorios, crea los del modo mock del frontend
/// (appointments.mock-data.ts) y vincula la cuenta medico@clinica.com con la Dra. Carla Ríos.
/// </summary>
public static class CatalogSeeder
{
    private static readonly (string Name, string Specialty, string Registration)[] DevelopmentProfessionals =
    [
        ("Dra. Carla Ríos", "Odontología general", "MSP-17-04581"),
        ("Dr. Andrés Vega", "Ortodoncia", "MSP-17-03922"),
        ("Dra. Paula Nieto", "Endodoncia", "MSP-09-01157"),
    ];

    private static readonly string[] DevelopmentRooms = ["Consultorio 1", "Consultorio 2", "Consultorio 3"];

    public static async Task SeedCatalogsAsync(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment()) return;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Professional>>();

        try
        {
            // Sin sesión: se trabaja en la clínica de desarrollo (PL-00: se busca por su código, no tiene id fijo).
            if (await Institution.InstitutionSeeder.IdBySlugAsync(db, Institution.InstitutionSeeder.DevelopmentSlug) is not { } developmentId) return;
            scope.ServiceProvider.GetRequiredService<Common.Tenancy.TenantContext>().Use(developmentId);
            var now = DateTime.UtcNow;

            if (!await db.Professionals.AnyAsync())
            {
                var created = DevelopmentProfessionals
                    .Select(item => new Professional
                    {
                        Id = Guid.CreateVersion7(),
                        Name = item.Name,
                        Specialty = item.Specialty,
                        RegistrationNumber = item.Registration,
                        CreatedAt = now,
                    })
                    .ToList();
                db.Professionals.AddRange(created);
                // Cada especialidad del texto queda en el catálogo y vinculada (ADM-04).
                foreach (var professional in created)
                {
                    var ids = await Staff.ProfessionalSpecialtyRules.FromTextAsync(db, professional.Specialty, CancellationToken.None);
                    await Staff.ProfessionalSpecialtyRules.ApplyAsync(db, professional, ids, CancellationToken.None);
                }

                await db.SaveChangesAsync();
                var medico = await db.StaffMembers.FirstOrDefaultAsync(member => member.ProfessionalId == null
                    && db.Users.Any(user => user.Id == member.UserId && user.Email == "medico@clinica.com"));
                if (medico is not null) await Staff.StaffPeople.LinkAsync(db, medico, created[0].Id, CancellationToken.None);
            }

            if (!await db.Rooms.AnyAsync())
            {
                // En la sede principal (MC-02).
                var main = await db.InstitutionBranches.Where(branch => branch.IsMain).Select(branch => branch.Id).FirstAsync();
                db.Rooms.AddRange(DevelopmentRooms.Select(name => new Room { Id = Guid.CreateVersion7(), BranchId = main, Name = name, CreatedAt = now }));
            }

            await db.SaveChangesAsync();
            // ADM-05: cada profesional con su ficha (la Dra. Carla Ríos, la misma que la cuenta del médico).
            foreach (var professionalId in await db.Professionals.Select(professional => professional.Id).ToListAsync())
            {
                await Staff.StaffPeople.EnsureProfessionalAsync(db, professionalId, CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "No se pudieron crear los profesionales y consultorios de desarrollo.");
        }
    }
}
