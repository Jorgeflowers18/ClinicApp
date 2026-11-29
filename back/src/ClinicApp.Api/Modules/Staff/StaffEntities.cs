using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Una persona del personal (ADM-05, F1). Tabla <c>staff_members</c>. Se vincula con su cuenta (<see cref="UserId"/>,
/// 0..1) y con su profesional (<see cref="ProfessionalId"/>, 0..1), y tiene al menos uno de los dos. Una cuenta y un
/// profesional vinculados (<c>users.professional_id</c>) son la misma persona: lo mantiene <see cref="StaffPeople"/>.
/// </summary>
public class StaffMember
{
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
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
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
        });

        builder.Property(member => member.FirstName).HasMaxLength(80);
        builder.Property(member => member.LastName).HasMaxLength(80);
        builder.Property(member => member.DocumentType).HasMaxLength(12);
        builder.Property(member => member.DocumentNumber).HasMaxLength(20);
        // "+" y hasta 20 caracteres (StaffPhone.Pattern).
        builder.Property(member => member.Phone).HasMaxLength(25);

        builder.HasOne<User>().WithMany().HasForeignKey(member => member.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Professional>().WithMany().HasForeignKey(member => member.ProfessionalId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(member => member.UserId).IsUnique().HasFilter("user_id IS NOT NULL");
        builder.HasIndex(member => member.ProfessionalId).IsUnique().HasFilter("professional_id IS NOT NULL");
        builder.HasIndex(member => new { member.DocumentType, member.DocumentNumber }).IsUnique()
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
