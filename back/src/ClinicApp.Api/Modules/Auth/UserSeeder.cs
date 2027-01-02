using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Institution;
using ClinicApp.Api.Modules.Staff;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Crea los usuarios iniciales al arrancar, cada uno con su ficha en su clínica (MC-01). Los demás los crea el admin
/// desde /administracion (UsersController).
/// <list type="bullet">
/// <item><b>Desarrollo:</b> si no hay ningún usuario, crea las tres cuentas de prueba del modo mock del
/// frontend (admin@clinica.com / admin123, recepcion@clinica.com / recepcion123, medico@clinica.com / medico123) en la
/// clínica de desarrollo (<c>demo</c>). Sus nombres de usuario son <c>admin</c>, <c>recepcion</c> y <c>medico</c>.
/// Además, en "Clínica prueba": admin2@clinica.com / admin123 (administrador) y una ficha de administrador para
/// medico@clinica.com, para probar la elección y el cambio de clínica.</item>
/// <item><b>Cualquier entorno, hasta PL-05:</b> si están <c>Seed:AdminEmail</c>, <c>Seed:AdminPassword</c> y
/// <c>Seed:InstitutionSlug</c> (en producción, <c>Seed__AdminEmail</c>, <c>Seed__AdminPassword</c> y
/// <c>Seed__InstitutionSlug</c>), ese administrador en esa clínica. Sin la clínica no se crea. Si la cuenta ya existe,
/// solo se crea su ficha.</item>
/// </list>
/// </summary>
public static class UserSeeder
{
    /// <summary>La cuenta de plataforma de desarrollo (PL-01): plataforma@clinica.com / plataforma123.</summary>
    public const string DevelopmentPlatformEmail = "plataforma@clinica.com";

    private static readonly (string Email, string Username, string Password, string Name, string Role)[] DevelopmentAccounts =
    [
        ("admin@clinica.com", "admin", "admin123", "Ana Morales", Roles.Admin),
        ("recepcion@clinica.com", "recepcion", "recepcion123", "Luis Fernández", Roles.Recepcion),
        ("medico@clinica.com", "medico", "medico123", "Dra. Carla Ríos", Roles.Medico),
    ];

    public static async Task SeedUsersAsync(this WebApplication app)
    {
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<User>>();

        try
        {
            if (app.Environment.IsDevelopment() && !await db.Users.AnyAsync()
                && await InstitutionSeeder.IdBySlugAsync(db, InstitutionSeeder.DevelopmentSlug) is { } developmentId)
            {
                tenant.Use(developmentId);
                var users = new Dictionary<string, User>();
                foreach (var (email, username, password, name, role) in DevelopmentAccounts)
                {
                    users[email] = NewUser(hasher, email, password, name, username);
                    db.Users.Add(users[email]);
                }
                await db.SaveChangesAsync();
                foreach (var (email, _, _, _, role) in DevelopmentAccounts) await AddMemberAsync(db, users[email], role);

                // MC-03: un Jefe de inventario que ve solo la sede principal.
                var bodega = NewUser(hasher, "bodega@clinica.com", "bodega123", "Marta Bodega", "bodega");
                db.Users.Add(bodega);
                await db.SaveChangesAsync();
                var bodegaMember = await AddMemberAsync(db, bodega, Roles.Inventario);
                var main = await db.InstitutionBranches.Where(branch => branch.IsMain).Select(branch => branch.Id).FirstAsync();
                db.StaffBranchAssignments.Add(new StaffBranchAssignment { StaffMemberId = bodegaMember.Id, BranchId = main });
                bodegaMember.Scope = StaffScopes.Sedes;
                await db.SaveChangesAsync();

                // La segunda clínica (InstitutionSeeder la crea antes).
                if (await InstitutionSeeder.IdBySlugAsync(db, InstitutionSeeder.DevelopmentSecondSlug) is { } secondId)
                {
                    tenant.Use(secondId);
                    var admin2 = NewUser(hasher, "admin2@clinica.com", "admin123", "Sofía Paredes", "admin2");
                    db.Users.Add(admin2);
                    await db.SaveChangesAsync();
                    await AddMemberAsync(db, admin2, Roles.Admin);
                    await AddMemberAsync(db, users["medico@clinica.com"], Roles.Admin);
                }
                logger.LogInformation("Se crearon las cuentas de prueba de desarrollo.");
            }

            // PL-01: la cuenta de plataforma de desarrollo, sin ficha en ninguna clínica. Aparte del bloque de arriba, así
            // también aparece en una base de desarrollo que ya tenía las demás cuentas.
            if (app.Environment.IsDevelopment() && !await db.Users.AnyAsync(user => user.Email == DevelopmentPlatformEmail))
            {
                var platformUser = NewUser(hasher, DevelopmentPlatformEmail, "plataforma123", "Plataforma VALO", "plataforma");
                db.Users.Add(platformUser);
                db.PlatformAdmins.Add(new Platform.PlatformAdmin { UserId = platformUser.Id, CreatedAt = DateTime.UtcNow });
                await db.SaveChangesAsync();
                logger.LogInformation("Se creó la cuenta de plataforma de desarrollo.");
            }

            var adminEmail = app.Configuration["Seed:AdminEmail"];
            var adminPassword = app.Configuration["Seed:AdminPassword"];

            if (!string.IsNullOrWhiteSpace(adminEmail) && !string.IsNullOrEmpty(adminPassword))
            {
                if (adminPassword.Length < 12)
                {
                    logger.LogError("Seed:AdminPassword debe tener al menos 12 caracteres. No se creó el administrador.");
                    return;
                }

                var slug = app.Configuration["Seed:InstitutionSlug"]?.Trim().ToLowerInvariant();
                if (string.IsNullOrEmpty(slug) || await InstitutionSeeder.IdBySlugAsync(db, slug) is not { } institutionId)
                {
                    logger.LogError("Seed:AdminEmail necesita Seed:InstitutionSlug con una clínica que exista. No se creó el administrador.");
                    return;
                }
                tenant.Use(institutionId);

                var email = AuthController.NormalizeEmail(adminEmail);
                var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
                if (user is null)
                {
                    user = NewUser(hasher, email, adminPassword, app.Configuration["Seed:AdminName"] ?? "Administrador");
                    db.Users.Add(user);
                    await db.SaveChangesAsync();
                }
                if (await StaffPeople.OfUserAsync(db, user.Id, CancellationToken.None) is null)
                {
                    await AddMemberAsync(db, user, Roles.Admin);
                    logger.LogInformation("Se creó el administrador inicial {Email}.", email);
                }
            }
        }
        catch (Exception exception)
        {
            // La API arranca igual: el chequeo de salud y los logs muestran el problema.
            logger.LogError(exception, "No se pudieron crear los usuarios iniciales. ¿Está la base levantada y con las migraciones aplicadas?");
        }
    }

    /// <summary>La ficha de la cuenta en la clínica de la sesión, con el rol de sistema de su rol base (ADM-03).</summary>
    private static async Task<StaffMember> AddMemberAsync(AppDbContext db, User user, string role)
    {
        var member = await StaffPeople.AddForUserAsync(db, user, role, null, null, CancellationToken.None);
        if (await db.BuiltinRoleIdAsync(role, CancellationToken.None) is { } roleId)
        {
            db.StaffMemberAccessRoles.Add(new StaffMemberAccessRole { StaffMemberId = member.Id, AccessRoleId = roleId });
            await db.SaveChangesAsync();
        }
        return member;
    }

    private static User NewUser(IPasswordHasher<User> hasher, string email, string password, string name, string? username = null)
    {
        var user = new User
        {
            Id = Guid.CreateVersion7(),
            Email = email,
            Username = username,
            Name = name,
            CreatedAt = DateTime.UtcNow,
            // Se siembra con contraseña: no queda pendiente.
            PasswordSetAt = DateTime.UtcNow,
        };
        user.PasswordHash = hasher.HashPassword(user, password);
        return user;
    }
}
