using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Staff;

/// <summary>
/// Tipo de profesional ("Odontólogo", "Higienista"). Tabla <c>professional_types</c> (ADM-04). No se borra: se
/// desactiva, y un tipo inactivo no se ofrece para asignaciones nuevas.
/// </summary>
public class ProfessionalType : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary><see cref="Common.CatalogNames.Normalize"/> del nombre: único (sin mayúsculas ni tildes).</summary>
    public string NormalizedName { get; set; } = "";

    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Especialidad ("Ortodoncia"). Tabla <c>specialties</c> (ADM-04). Un profesional tiene una o varias
/// (<see cref="ProfessionalSpecialty"/>). No se borra: se desactiva.
/// </summary>
public class Specialty : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>
/// Tipo de profesional que usa una especialidad. Una especialidad sin tipos sirve para cualquiera (E4). Tabla
/// <c>specialty_professional_types</c>.
/// </summary>
public class SpecialtyProfessionalType
{
    public Guid SpecialtyId { get; set; }
    public Guid ProfessionalTypeId { get; set; }
}

/// <summary>Especialidad de un profesional. Tabla <c>professional_specialties</c>.</summary>
public class ProfessionalSpecialty
{
    public Guid ProfessionalId { get; set; }
    public Guid SpecialtyId { get; set; }
}

public class ProfessionalTypeConfiguration : IEntityTypeConfiguration<ProfessionalType>
{
    public void Configure(EntityTypeBuilder<ProfessionalType> builder)
    {
        builder.ToTable("professional_types");
        builder.Property(type => type.Name).HasMaxLength(80);
        builder.Property(type => type.NormalizedName).HasMaxLength(80);
        builder.HasIndex(type => new { type.InstitutionId, type.NormalizedName }).IsUnique();
        builder.Property(type => type.Description).HasMaxLength(300);
    }
}

public class SpecialtyConfiguration : IEntityTypeConfiguration<Specialty>
{
    public void Configure(EntityTypeBuilder<Specialty> builder)
    {
        builder.ToTable("specialties");
        builder.Property(specialty => specialty.Name).HasMaxLength(80);
        builder.Property(specialty => specialty.NormalizedName).HasMaxLength(80);
        builder.HasIndex(specialty => new { specialty.InstitutionId, specialty.NormalizedName }).IsUnique();
        builder.Property(specialty => specialty.Description).HasMaxLength(300);
    }
}

public class SpecialtyProfessionalTypeConfiguration : IEntityTypeConfiguration<SpecialtyProfessionalType>
{
    public void Configure(EntityTypeBuilder<SpecialtyProfessionalType> builder)
    {
        builder.ToTable("specialty_professional_types");
        builder.HasKey(link => new { link.SpecialtyId, link.ProfessionalTypeId });
        builder.HasOne<Specialty>().WithMany().HasForeignKey(link => link.SpecialtyId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ProfessionalType>().WithMany().HasForeignKey(link => link.ProfessionalTypeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.ProfessionalTypeId);
    }
}

public class ProfessionalSpecialtyConfiguration : IEntityTypeConfiguration<ProfessionalSpecialty>
{
    public void Configure(EntityTypeBuilder<ProfessionalSpecialty> builder)
    {
        builder.ToTable("professional_specialties");
        builder.HasKey(link => new { link.ProfessionalId, link.SpecialtyId });
        builder.HasOne<Professional>().WithMany().HasForeignKey(link => link.ProfessionalId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Specialty>().WithMany().HasForeignKey(link => link.SpecialtyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.SpecialtyId);
    }
}
