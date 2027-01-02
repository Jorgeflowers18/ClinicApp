using ClinicApp.Api.Modules.Appointments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Auth;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users", table =>
        {
            table.HasCheckConstraint("ck_users_status", "status IN ('active', 'inactive', 'blocked')");
            // El índice único distingue mayúsculas: esto garantiza que "CRios" y "crios" no puedan convivir,
            // aunque alguien escriba en la tabla sin pasar por la API.
            table.HasCheckConstraint("ck_users_username_lowercase", "username = lower(username)");
        });

        builder.Property(u => u.Email).HasMaxLength(254);
        builder.HasIndex(u => u.Email).IsUnique();

        // Se guarda en minúsculas (Usernames.Normalize): el índice único ya no distingue mayúsculas.
        builder.Property(u => u.Username).HasMaxLength(Usernames.MaxLength);
        builder.HasIndex(u => u.Username).IsUnique().HasFilter("username IS NOT NULL");

        builder.Property(u => u.Status).HasMaxLength(10).HasDefaultValue(AccountStatuses.Active);
        // Solo lectura: la calcula la base desde status.
        builder.Property(u => u.Active).HasComputedColumnSql("status = 'active'", stored: true);

        builder.Property(u => u.Name).HasMaxLength(120);
        builder.Property(u => u.PasswordHash).HasMaxLength(200);

        // El perfil va en una columna jsonb: se lee y se guarda siempre junto con el usuario.
        builder.OwnsOne(u => u.Profile, profile => profile.ToJson());

        // PL-02: el secreto va cifrado (Data Protection: unos 200 caracteres para 32 de Base32).
        builder.Property(u => u.TotpSecret).HasMaxLength(500);
    }
}

public class UserRecoveryCodeConfiguration : IEntityTypeConfiguration<UserRecoveryCode>
{
    public void Configure(EntityTypeBuilder<UserRecoveryCode> builder)
    {
        builder.ToTable("user_recovery_codes");
        builder.Property(code => code.CodeHash).HasMaxLength(64);
        builder.HasIndex(code => new { code.UserId, code.CodeHash }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(code => code.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.Property(t => t.TokenHash).HasMaxLength(64);
        builder.HasIndex(t => t.TokenHash).IsUnique();

        builder.HasOne(t => t.User).WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Institution.InstitutionProfile>().WithMany().HasForeignKey(t => t.InstitutionId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PasswordResetTokenConfiguration : IEntityTypeConfiguration<PasswordResetToken>
{
    public void Configure(EntityTypeBuilder<PasswordResetToken> builder)
    {
        builder.Property(t => t.TokenHash).HasMaxLength(64);
        builder.HasIndex(t => t.TokenHash).IsUnique();

        builder.HasOne(t => t.User).WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AccessRequestConfiguration : IEntityTypeConfiguration<AccessRequest>
{
    public void Configure(EntityTypeBuilder<AccessRequest> builder)
    {
        builder.ToTable("access_requests", table =>
            table.HasCheckConstraint("ck_access_requests_status", "status IN ('pending', 'reviewed', 'approved', 'rejected', 'created')"));

        builder.Property(r => r.Email).HasMaxLength(254);
        builder.Property(r => r.FullName).HasMaxLength(120);
        builder.Property(r => r.FirstName).HasMaxLength(80);
        builder.Property(r => r.LastName).HasMaxLength(80);
        builder.Property(r => r.RequestedUsername).HasMaxLength(Usernames.MaxLength);
        builder.Property(r => r.Institution).HasMaxLength(160);
        builder.Property(r => r.Message).HasMaxLength(1000);
        builder.Property(r => r.Status).HasMaxLength(20);
        builder.HasIndex(r => r.CreatedAt);
        builder.HasIndex(r => r.UpdatedAt);

        // Como máximo una solicitud abierta por correo: si dos envíos llegan a la vez, la base rechaza el segundo
        // y el endpoint público actualiza la que ganó.
        builder.HasIndex(r => new { r.InstitutionId, r.Email }).IsUnique().HasFilter("status <> 'created'").HasDatabaseName(OpenEmailIndex);

        builder.HasOne<User>().WithMany().HasForeignKey(r => r.ReviewedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.SuggestedUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(r => r.LinkedUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Professional>().WithMany().HasForeignKey(r => r.SuggestedProfessionalId).OnDelete(DeleteBehavior.SetNull);
    }

    public const string OpenEmailIndex = "ix_access_requests_open_email";
}
