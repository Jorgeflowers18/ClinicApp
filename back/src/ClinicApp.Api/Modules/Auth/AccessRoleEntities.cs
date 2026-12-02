using ClinicApp.Api.Common.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Rol de acceso: un nombre y los módulos que permite usar (ADM-03). Una cuenta puede tener varios, y puede usar la
/// unión de los módulos de sus roles activos. Tres son de sistema (<see cref="Builtin"/>) y se siembran con los
/// permisos de los roles fijos de antes. Los roles no se borran: se desactivan.
/// </summary>
public class AccessRole : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    /// <summary>Ids fijos de los roles de sistema de la primera clínica (los siembra la migración RolesModulos). Las clínicas nuevas tienen los suyos.</summary>
    public static readonly Guid AdminId = Guid.Parse("01940000-0000-7000-8000-000000000001");
    public static readonly Guid RecepcionId = Guid.Parse("01940000-0000-7000-8000-000000000002");
    public static readonly Guid MedicoId = Guid.Parse("01940000-0000-7000-8000-000000000003");

    public Guid Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary><see cref="Common.CatalogNames.Normalize"/> del nombre: único.</summary>
    public string NormalizedName { get; set; } = "";

    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;

    /// <summary><c>admin</c>, <c>recepcion</c>, <c>medico</c> o <c>inventario</c> para los roles de sistema; null para los propios.</summary>
    public string? Builtin { get; set; }

    /// <summary>Ids de <see cref="AccessModules"/>. Se guardan como <c>text[]</c>.</summary>
    public List<string> Modules { get; set; } = [];

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Rol asignado a una ficha: la persona en una clínica (MC-01). Tabla <c>staff_member_access_roles</c>.</summary>
public class StaffMemberAccessRole
{
    public Guid StaffMemberId { get; set; }
    public Guid AccessRoleId { get; set; }
}

public class AccessRoleConfiguration : IEntityTypeConfiguration<AccessRole>
{
    public void Configure(EntityTypeBuilder<AccessRole> builder)
    {
        builder.ToTable("access_roles", table =>
            table.HasCheckConstraint("ck_access_roles_builtin", "builtin IS NULL OR builtin IN ('admin', 'recepcion', 'medico', 'inventario')"));

        builder.Property(role => role.Name).HasMaxLength(80);
        builder.Property(role => role.NormalizedName).HasMaxLength(80);
        builder.HasIndex(role => new { role.InstitutionId, role.NormalizedName }).IsUnique();
        builder.Property(role => role.Description).HasMaxLength(300);
        builder.Property(role => role.Builtin).HasMaxLength(10);
        builder.HasIndex(role => new { role.InstitutionId, role.Builtin }).IsUnique().HasFilter("builtin IS NOT NULL");
    }
}

public class StaffMemberAccessRoleConfiguration : IEntityTypeConfiguration<StaffMemberAccessRole>
{
    public void Configure(EntityTypeBuilder<StaffMemberAccessRole> builder)
    {
        builder.HasKey(link => new { link.StaffMemberId, link.AccessRoleId });
        builder.HasOne<Staff.StaffMember>().WithMany().HasForeignKey(link => link.StaffMemberId).OnDelete(DeleteBehavior.Cascade);
        // Un rol asignado no se puede borrar (tampoco hay endpoint para borrar: se desactivan).
        builder.HasOne<AccessRole>().WithMany().HasForeignKey(link => link.AccessRoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.AccessRoleId);
    }
}
