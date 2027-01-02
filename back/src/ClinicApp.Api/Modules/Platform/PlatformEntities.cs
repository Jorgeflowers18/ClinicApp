using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>
/// Una cuenta de plataforma (P5): la fila de <c>users</c> con el mismo login y contraseña, más esta. No es de ninguna
/// clínica (no pasa por el filtro global) y no puede tener ficha en ninguna (<see cref="PlatformAccounts"/>).
/// </summary>
public class PlatformAdmin
{
    public Guid UserId { get; set; }

    /// <summary>Para quitar el permiso sin borrar la cuenta.</summary>
    public bool Active { get; set; } = true;

    public DateTime CreatedAt { get; set; }

    /// <summary>Quién la invitó. <c>null</c> para la que crea el comando del servidor.</summary>
    public Guid? CreatedByUserId { get; set; }
}

public class PlatformAdminConfiguration : IEntityTypeConfiguration<PlatformAdmin>
{
    public void Configure(EntityTypeBuilder<PlatformAdmin> builder)
    {
        builder.ToTable("platform_admins");
        builder.HasKey(admin => admin.UserId);
        builder.HasOne<User>().WithOne().HasForeignKey<PlatformAdmin>(admin => admin.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(admin => admin.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}
