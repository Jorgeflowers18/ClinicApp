using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// La ficha de una persona <b>en una clínica</b> (ADM-05, F1; MC-01 D1). Tabla <c>staff_members</c>. Se vincula con su
/// cuenta (<see cref="UserId"/>, 0..1) y con su profesional (<see cref="ProfessionalId"/>, 0..1), y tiene al menos uno
/// de los dos. Es también el vínculo persona–clínica: guarda el rol base, los roles de acceso
/// (<see cref="StaffMemberAccessRole"/>), el profesional y el estado de esa persona en esta clínica. Una persona que
/// trabaja en dos clínicas tiene dos fichas.
/// </summary>
public class StaffMember : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }
    public Guid? UserId { get; set; }
    public Guid? ProfessionalId { get; set; }

    public string FirstName { get; set; } = "";
    public string LastName { get; set; } = "";

    /// <summary>Uno de <see cref="StaffDocumentTypes"/>.</summary>
    public string DocumentType { get; set; } = StaffDocumentTypes.Otro;

    /// <summary>Vacío si no se registró. Único por tipo cuando no está vacío.</summary>
    public string DocumentNumber { get; set; } = "";

    public string Phone { get; set; } = "";

    /// <summary>Rol base en esta clínica (uno de <see cref="Roles"/>). Antes era <c>users.role</c>.</summary>
    public string Role { get; set; } = Roles.Medico;

    /// <summary>
    /// <see cref="StaffStatuses.Active"/> o <see cref="StaffStatuses.Inactive"/>: dar de baja a la persona <b>solo en esta
    /// clínica</b> (MC-01 D2). Con <c>inactive</c> no entra a esta clínica, y sigue entrando a las otras.
    /// </summary>
    public string Status { get; set; } = StaffStatuses.Active;

    /// <summary>
    /// MC-03: <see cref="StaffScopes.Clinica"/> (toda la clínica) o <see cref="StaffScopes.Sedes"/> (solo sus sedes
    /// asignadas). Limita lo que es de una sede; nunca los pacientes ni su historia. El admin, siempre toda la clínica.
    /// </summary>
    public string Scope { get; set; } = StaffScopes.Clinica;

    /// <summary>Última vez que entró a esta clínica: ordena la lista para elegir (MC-01 § 6).</summary>
    public DateTime? LastSelectedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>El alcance de una ficha (MC-03 D1).</summary>
public static class StaffScopes
{
    public const string Clinica = "clinica";
    public const string Sedes = "sedes";
}

/// <summary>Estados de la ficha en una clínica.</summary>
public static class StaffStatuses
{
    public const string Active = "active";
    public const string Inactive = "inactive";
}

/// <summary>Sede asignada a una persona (F4). Tabla <c>staff_branch_assignments</c>.</summary>
public class StaffBranchAssignment
{
    public Guid StaffMemberId { get; set; }
    public Guid BranchId { get; set; }
}

/// <summary>Tipos de documento: los valores del frontend.</summary>
public static class StaffDocumentTypes
{
    public const string Cedula = "cedula";
    public const string Pasaporte = "pasaporte";
    public const string Extranjero = "extranjero";
    public const string Ruc = "ruc";
    public const string Otro = "otro";
}

public class StaffMemberConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public const string DocumentIndex = "ix_staff_members_document";

    public void Configure(EntityTypeBuilder<StaffMember> builder)
    {
        builder.ToTable("staff_members", table =>
        {
            table.HasCheckConstraint("ck_staff_members_document_type", "document_type IN ('cedula', 'pasaporte', 'extranjero', 'ruc', 'otro')");
            table.HasCheckConstraint("ck_staff_members_account_or_professional", "user_id IS NOT NULL OR professional_id IS NOT NULL");
            table.HasCheckConstraint("ck_staff_members_role", "role IN ('admin', 'recepcion', 'medico', 'inventario')");
            table.HasCheckConstraint("ck_staff_members_scope", "scope IN ('clinica', 'sedes')");
            // D2: el administrador siempre ve toda la clínica.
            table.HasCheckConstraint("ck_staff_members_admin_scope", "scope = 'clinica' OR role <> 'admin'");
            table.HasCheckConstraint("ck_staff_members_status", "status IN ('active', 'inactive')");
        });

        builder.Property(member => member.FirstName).HasMaxLength(80);
        builder.Property(member => member.LastName).HasMaxLength(80);
        builder.Property(member => member.DocumentType).HasMaxLength(12);
        builder.Property(member => member.DocumentNumber).HasMaxLength(20);
        // "+" y hasta 20 caracteres (StaffPhone.Pattern).
        builder.Property(member => member.Phone).HasMaxLength(25);
        builder.Property(member => member.Role).HasMaxLength(20);
        builder.Property(member => member.Status).HasMaxLength(10).HasDefaultValue(StaffStatuses.Active);
        builder.Property(member => member.Scope).HasMaxLength(10).HasDefaultValue(StaffScopes.Clinica);

        builder.HasOne<User>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Professional>().WithMany().HasForeignKey(member => member.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        // Una ficha por persona y clínica (MC-01).
        builder.HasIndex(member => new { member.InstitutionId, member.UserId }).IsUnique().HasFilter("user_id IS NOT NULL");
        builder.HasIndex(member => member.UserId);
        builder.HasIndex(member => member.ProfessionalId).IsUnique().HasFilter("professional_id IS NOT NULL");
        // La misma cédula puede estar en dos clínicas, no dos veces en la misma.
        builder.HasIndex(member => new { member.InstitutionId, member.DocumentType, member.DocumentNumber }).IsUnique()
            .HasFilter("document_number <> ''").HasDatabaseName(DocumentIndex);
    }
}

public class StaffBranchAssignmentConfiguration : IEntityTypeConfiguration<StaffBranchAssignment>
{
    public void Configure(EntityTypeBuilder<StaffBranchAssignment> builder)
    {
        builder.ToTable("staff_branch_assignments");
        builder.HasKey(link => new { link.StaffMemberId, link.BranchId });
        builder.HasOne<StaffMember>().WithMany().HasForeignKey(link => link.StaffMemberId).OnDelete(DeleteBehavior.Cascade);
        // Una sede con personal no se borra (InstitutionController responde 409).
        builder.HasOne<InstitutionBranch>().WithMany().HasForeignKey(link => link.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.BranchId);
    }
}
