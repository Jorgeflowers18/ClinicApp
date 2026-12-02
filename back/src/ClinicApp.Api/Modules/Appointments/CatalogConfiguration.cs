using ClinicApp.Api.Modules.Staff;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Appointments;

public class ProfessionalConfiguration : IEntityTypeConfiguration<Professional>
{
    public void Configure(EntityTypeBuilder<Professional> builder)
    {
        builder.ToTable("professionals", table =>
            table.HasCheckConstraint("ck_professionals_status", "status IN ('ACTIVE', 'INACTIVE', 'RETIRED')"));

        builder.Property(professional => professional.Name).HasMaxLength(120);
        // Varias especialidades unidas con " · " (ADM-04).
        builder.Property(professional => professional.Specialty).HasMaxLength(ProfessionalSpecialtyRules.TextMaxLength);
        builder.HasOne<ProfessionalType>().WithMany().HasForeignKey(professional => professional.ProfessionalTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.Property(professional => professional.RegistrationNumber).HasMaxLength(40);
        builder.Property(professional => professional.Status).HasMaxLength(10).HasDefaultValue(ProfessionalStatuses.Active);
        // Solo lectura (ADM-06): la calcula la base desde status.
        builder.Property(professional => professional.Active).HasComputedColumnSql("status = 'ACTIVE'", stored: true);

        builder.HasIndex(professional => professional.Name);
    }
}

public class RoomConfiguration : IEntityTypeConfiguration<Room>
{
    public void Configure(EntityTypeBuilder<Room> builder)
    {
        builder.ToTable("rooms");

        builder.Property(room => room.Name).HasMaxLength(60);
        builder.Property(room => room.Active).HasDefaultValue(true);

        // Dos consultorios activos no pueden llamarse igual (sin distinguir mayúsculas).
        // El nombre no se repite entre los activos de la sede (MC-02).
        builder.HasIndex(room => new { room.BranchId, room.Name }).IsUnique().HasFilter("active").HasDatabaseName("ix_rooms_name_active");
        builder.HasOne<Institution.InstitutionBranch>().WithMany().HasForeignKey(room => room.BranchId).OnDelete(DeleteBehavior.Restrict);

    }
}
