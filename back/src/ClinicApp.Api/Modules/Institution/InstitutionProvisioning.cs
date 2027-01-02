using ClinicApp.Api.Common;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Institution;

/// <summary>
/// Crea una clínica con todo lo que necesita para empezar (MC-01 D6): su sede principal, los roles de sistema, las
/// plantillas de mensajes con sus variables y su correo con el de la plataforma (MC-04; sin WhatsApp). Es la única forma
/// de crear una clínica: una base recién migrada no tiene ninguna (PL-00).
/// <para>Deja la clínica nueva fijada en <see cref="TenantContext"/>: lo que se guarde después en el mismo scope es suyo.</para>
/// </summary>
public static class InstitutionProvisioning
{
    /// <summary>Nombres y descripciones de los roles de sistema, como los sembró la migración RolesModulos.</summary>
    public static readonly (string Builtin, string Name, string Description)[] SystemRoles =
    [
        (Roles.Admin, "Administrador", "Rol de sistema: acceso completo"),
        (Roles.Recepcion, "Recepción", "Rol de sistema"),
        (Roles.Medico, "Personal médico", "Rol de sistema"),
        (Roles.Inventario, "Jefe de inventario", "Rol de sistema: el inventario (MC-03)"),
    ];

    public static async Task<InstitutionProfile> CreateAsync(
        AppDbContext db, TenantContext tenant, string name, string slug, string timeZone, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var institution = new InstitutionProfile
        {
            Id = Guid.CreateVersion7(),
            Name = name.Trim(),
            Slug = slug,
            TimeZone = timeZone,
            LogoText = Initials(name),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.Institutions.Add(institution);
        await db.SaveChangesAsync(cancellationToken);
        tenant.Use(institution.Id);

        db.InstitutionBranches.Add(new InstitutionBranch { Id = Guid.CreateVersion7(), Position = 0, Name = "Sede principal", IsMain = true });
        db.InstitutionEmailSettings.Add(new InstitutionEmailSettings { InstitutionId = institution.Id, Mode = EmailModes.Plataforma, UpdatedAt = now });

        foreach (var (builtin, roleName, description) in SystemRoles)
        {
            db.AccessRoles.Add(new AccessRole
            {
                Id = Guid.CreateVersion7(), Name = roleName, NormalizedName = CatalogNames.Normalize(roleName), Description = description,
                Builtin = builtin, Modules = [.. AccessModules.BuiltinGrants[builtin]], CreatedAt = now, UpdatedAt = now,
            });
        }

        // Una copia de cada plantilla de la semilla, con ids propios, y sus variables.
        var ids = MessageTemplateSeed.Templates.ToDictionary(template => template.Id, _ => Guid.CreateVersion7());
        db.MessageTemplates.AddRange(MessageTemplateSeed.Templates.Select(template => new MessageTemplate
        {
            Id = ids[template.Id], Type = template.Type, Channel = template.Channel, Name = template.Name, Subject = template.Subject,
            Body = template.Body, Editable = template.Editable, Active = template.Active, UpdatedAt = now,
            ProviderTemplateName = template.ProviderTemplateName, ProviderLanguage = template.ProviderLanguage, ProviderStatus = template.ProviderStatus,
        }));
        db.MessageTemplateVariables.AddRange(MessageTemplateSeed.TemplateVariableRows().Select(row => new MessageTemplateVariable
        {
            TemplateId = ids[row.TemplateId], Position = row.Position, VariableToken = row.VariableToken,
        }));

        await db.SaveChangesAsync(cancellationToken);
        return institution;
    }

    /// <summary>¿Es un nombre IANA que el servidor conoce?</summary>
    public static bool IsValidTimeZone(string timeZone)
    {
        try
        {
            TimeZoneInfo.FindSystemTimeZoneById(timeZone);
            return true;
        }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return false;
        }
    }

    private static string Initials(string name)
    {
        var letters = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(word => char.ToUpperInvariant(word[0]));
        return new string([.. letters]);
    }
}
