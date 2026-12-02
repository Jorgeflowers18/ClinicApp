using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Institution;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>Cómo sale el correo a los pacientes de una clínica (MC-04 D5).</summary>
public static class EmailModes
{
    /// <summary>Con el correo de la plataforma (VALO): el remitente es el del servidor, con el nombre de la clínica.</summary>
    public const string Plataforma = "plataforma";

    /// <summary>Con el SMTP de la clínica.</summary>
    public const string Smtp = "smtp";

    /// <summary>Sin correo a los pacientes.</summary>
    public const string Apagado = "apagado";

    public static readonly string[] All = [Plataforma, Smtp, Apagado];
}

/// <summary>El correo de una clínica (MC-04 D1). Una fila por clínica; la clave SMTP, cifrada.</summary>
public class InstitutionEmailSettings : ITenantEntity
{
    public Guid InstitutionId { get; set; }
    public string Mode { get; set; } = EmailModes.Plataforma;
    public string SmtpHost { get; set; } = "";
    public int SmtpPort { get; set; } = 587;
    public string SmtpUsername { get; set; } = "";
    public string? SmtpPasswordProtected { get; set; }
    public string FromAddress { get; set; } = "";

    /// <summary>Vacío: el nombre de la clínica.</summary>
    public string FromName { get; set; } = "";

    /// <summary>"Responder a". Con el correo de la plataforma y vacío, el correo de la clínica.</summary>
    public string ReplyTo { get; set; } = "";

    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

/// <summary>El WhatsApp de una clínica (MC-04 D1, D3). Los secretos, cifrados.</summary>
public class InstitutionWhatsAppSettings : ITenantEntity
{
    public Guid InstitutionId { get; set; }

    /// <summary>Apagado, los avisos salen por correo (D6).</summary>
    public bool Active { get; set; }

    public string ApiVersion { get; set; } = "";
    public string PhoneNumberId { get; set; } = "";
    public string BusinessAccountId { get; set; } = "";
    public string? AccessTokenProtected { get; set; }
    public string? AppSecretProtected { get; set; }
    public string? VerifyTokenProtected { get; set; }

    /// <summary>La parte final de la URL del webhook de la clínica (D3). Aleatoria.</summary>
    public string WebhookKey { get; set; } = "";

    public DateTime? LastWebhookAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

public class InstitutionEmailSettingsConfiguration : IEntityTypeConfiguration<InstitutionEmailSettings>
{
    public void Configure(EntityTypeBuilder<InstitutionEmailSettings> builder)
    {
        builder.ToTable("institution_email_settings", table =>
        {
            table.HasCheckConstraint("ck_institution_email_settings_mode", "mode IN ('plataforma', 'smtp', 'apagado')");
            table.HasCheckConstraint("ck_institution_email_settings_port", "smtp_port BETWEEN 1 AND 65535");
        });
        builder.HasKey(settings => settings.InstitutionId);
        builder.Property(settings => settings.Mode).HasMaxLength(12).HasDefaultValue(EmailModes.Plataforma);
        builder.Property(settings => settings.SmtpHost).HasMaxLength(200).HasDefaultValue("");
        builder.Property(settings => settings.SmtpPort).HasDefaultValue(587);
        builder.Property(settings => settings.SmtpUsername).HasMaxLength(200).HasDefaultValue("");
        builder.Property(settings => settings.FromAddress).HasMaxLength(254).HasDefaultValue("");
        builder.Property(settings => settings.FromName).HasMaxLength(120).HasDefaultValue("");
        builder.Property(settings => settings.ReplyTo).HasMaxLength(254).HasDefaultValue("");
        builder.HasOne<InstitutionProfile>().WithOne().HasForeignKey<InstitutionEmailSettings>(settings => settings.InstitutionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(settings => settings.UpdatedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class InstitutionWhatsAppSettingsConfiguration : IEntityTypeConfiguration<InstitutionWhatsAppSettings>
{
    public void Configure(EntityTypeBuilder<InstitutionWhatsAppSettings> builder)
    {
        builder.ToTable("institution_whatsapp_settings");
        builder.HasKey(settings => settings.InstitutionId);
        builder.Property(settings => settings.ApiVersion).HasMaxLength(10);
        builder.Property(settings => settings.PhoneNumberId).HasMaxLength(40);
        builder.Property(settings => settings.BusinessAccountId).HasMaxLength(40);
        builder.Property(settings => settings.WebhookKey).HasMaxLength(40);
        // Un número no se carga en dos clínicas; la clave del webhook encuentra a su clínica.
        builder.HasIndex(settings => settings.PhoneNumberId).IsUnique().HasFilter("phone_number_id <> ''");
        builder.HasIndex(settings => settings.WebhookKey).IsUnique();
        builder.HasOne<InstitutionProfile>().WithOne().HasForeignKey<InstitutionWhatsAppSettings>(settings => settings.InstitutionId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<User>().WithMany().HasForeignKey(settings => settings.UpdatedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}
