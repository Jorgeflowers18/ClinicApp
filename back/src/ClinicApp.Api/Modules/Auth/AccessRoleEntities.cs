using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Rol de acceso: un nombre y los módulos que permite usar (ADM-03). Una cuenta puede tener varios, y puede usar la
/// unión de los módulos de sus roles activos. Tres son de sistema (<see cref="Builtin"/>) y se siembran con los
/// permisos de los roles fijos de antes. Los roles no se borran: se desactivan.
/// </summary>
public class AccessRole
{
    /// <summary>Ids fijos de los roles de sistema (los siembra la migración RolesModulos).</summary>
    public static readonly Guid AdminId = Guid.Parse("01940000-0000-7000-8000-000000000001");
    public static readonly Guid RecepcionId = Guid.Parse("01940000-0000-7000-8000-000000000002");
    public static readonly Guid MedicoId = Guid.Parse("01940000-0000-7000-8000-000000000003");

    /// <summary>El rol de sistema que corresponde a un rol base (<c>users.role</c>).</summary>
    public static Guid BuiltinIdFor(string role) => role switch
    {
        Roles.Admin => AdminId,
        Roles.Medico => MedicoId,
        _ => RecepcionId,
    };

    public Guid Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary><see cref="Common.CatalogNames.Normalize"/> del nombre: único.</summary>
    public string NormalizedName { get; set; } = "";

    public string Description { get; set; } = "";
    public bool Active { get; set; } = true;

    /// <summary><c>admin</c>, <c>recepcion</c> o <c>medico</c> para los roles de sistema; null para los propios.</summary>
    public string? Builtin { get; set; }

    /// <summary>Ids de <see cref="AccessModules"/>. Se guardan como <c>text[]</c>.</summary>
    public List<string> Modules { get; set; } = [];

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>Rol asignado a una cuenta. Tabla <c>user_access_roles</c>.</summary>
public class UserAccessRole
{
    public Guid UserId { get; set; }
    public Guid AccessRoleId { get; set; }
}

public class AccessRoleConfiguration : IEntityTypeConfiguration<AccessRole>
{
    public void Configure(EntityTypeBuilder<AccessRole> builder)
    {
        builder.ToTable("access_roles", table =>
            table.HasCheckConstraint("ck_access_roles_builtin", "builtin IS NULL OR builtin IN ('admin', 'recepcion', 'medico')"));

        builder.Property(role => role.Name).HasMaxLength(80);
        builder.Property(role => role.NormalizedName).HasMaxLength(80);
        builder.HasIndex(role => role.NormalizedName).IsUnique();
        builder.Property(role => role.Description).HasMaxLength(300);
        builder.Property(role => role.Builtin).HasMaxLength(10);
        builder.HasIndex(role => role.Builtin).IsUnique().HasFilter("builtin IS NOT NULL");
    }
}

public class UserAccessRoleConfiguration : IEntityTypeConfiguration<UserAccessRole>
{
    public void Configure(EntityTypeBuilder<UserAccessRole> builder)
    {
        builder.HasKey(link => new { link.UserId, link.AccessRoleId });
        builder.HasOne<User>().WithMany().HasForeignKey(link => link.UserId).OnDelete(DeleteBehavior.Cascade);
        // Un rol asignado no se puede borrar (tampoco hay endpoint para borrar: se desactivan).
        builder.HasOne<AccessRole>().WithMany().HasForeignKey(link => link.AccessRoleId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(link => link.AccessRoleId);
    }
}
