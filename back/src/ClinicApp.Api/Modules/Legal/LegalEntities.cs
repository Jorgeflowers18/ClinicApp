using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Legal;

/// <summary>Los tipos de texto legal (PL-03 § 1).</summary>
public static class LegalKinds
{
    public const string TerminosUso = "terminos_uso";
    public const string PoliticaPrivacidad = "politica_privacidad";

    public static readonly string[] All = [TerminosUso, PoliticaPrivacidad];
}

/// <summary>
/// Qué pasa con las clínicas al publicar una versión nueva (PL-03 § 4). ⚖️ Lo decide la asesoría legal en cada
/// publicación; la primera versión de cada tipo no lleva modo, porque toda clínica nueva la acepta al entrar.
/// </summary>
public static class LegalNoticeModes
{
    /// <summary>Solo el aviso: si la clínica sigue usando el servicio desde <c>effective_from</c>, acepta (aceptación tácita).</summary>
    public const string SoloAviso = "solo_aviso";

    /// <summary>El aviso, y el admin no sigue hasta aceptar desde <c>effective_from</c>.</summary>
    public const string RequiereAceptacion = "requiere_aceptacion";

    public static readonly string[] All = [SoloAviso, RequiereAceptacion];
}

public static class LegalStatuses
{
    public const string Borrador = "borrador";
    public const string Publicada = "publicada";

    /// <summary>Había sido publicada y después se publicó otra del mismo tipo. Sigue rigiendo hasta que rija la nueva.</summary>
    public const string Reemplazada = "reemplazada";
}

/// <summary>
/// Una versión de un texto legal (<c>legal_documents</c>). Global: no es de ninguna clínica. Una versión publicada ya
/// no se edita: para cambiarla se publica otra. El HTML se guarda ya limpio (<see cref="LegalHtml"/>).
/// </summary>
public class LegalDocument
{
    public Guid Id { get; set; }

    /// <summary>Uno de <see cref="LegalKinds"/>.</summary>
    public string Kind { get; set; } = "";

    /// <summary>Texto libre ("1.0", "2027-01"). Único por tipo.</summary>
    public string Version { get; set; } = "";

    public string Title { get; set; } = "";
    public string ContentHtml { get; set; } = "";

    /// <summary>Qué cambió respecto de la versión anterior. Va en el aviso. Vacío en la primera.</summary>
    public string ChangeSummary { get; set; } = "";

    /// <summary>Desde qué día rige, en la zona de la plataforma (<c>Clinic:DefaultTimeZone</c>).</summary>
    public DateOnly EffectiveFrom { get; set; }

    /// <summary>Uno de <see cref="LegalNoticeModes"/>, o null (borrador sin elegir, o la primera versión del tipo).</summary>
    public string? NoticeMode { get; set; }

    /// <summary>Uno de <see cref="LegalStatuses"/>.</summary>
    public string Status { get; set; } = LegalStatuses.Borrador;

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public Guid? PublishedByUserId { get; set; }
}

/// <summary>
/// Una clínica aceptó una versión, por medio de su admin (<c>legal_acceptances</c>). Una por clínica y versión. No se
/// borra.
/// </summary>
public class LegalAcceptance : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid DocumentId { get; set; }

    /// <summary>El admin que aceptó.</summary>
    public Guid UserId { get; set; }

    public DateTime AcceptedAt { get; set; }
}

/// <summary>
/// El aviso de una versión nueva a un admin de una clínica (<c>legal_notifications</c>), creado al publicarla. Se ve
/// en la app hasta que lo cierra (<see cref="SeenAt"/>). ⏸ El aviso por correo, al retomar los correos (P18).
/// </summary>
public class LegalNotification : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid InstitutionId { get; set; }
    public Guid DocumentId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SeenAt { get; set; }
}

public class LegalDocumentConfiguration : IEntityTypeConfiguration<LegalDocument>
{
    public void Configure(EntityTypeBuilder<LegalDocument> builder)
    {
        builder.ToTable("legal_documents", table =>
        {
            table.HasCheckConstraint("ck_legal_documents_kind", "kind IN ('terminos_uso', 'politica_privacidad')");
            table.HasCheckConstraint("ck_legal_documents_status", "status IN ('borrador', 'publicada', 'reemplazada')");
            table.HasCheckConstraint("ck_legal_documents_notice_mode", "notice_mode IS NULL OR notice_mode IN ('solo_aviso', 'requiere_aceptacion')");
            table.HasCheckConstraint("ck_legal_documents_published", "status = 'borrador' OR published_at IS NOT NULL");
        });
        builder.Property(document => document.Kind).HasMaxLength(40);
        builder.Property(document => document.Version).HasMaxLength(LegalRules.VersionMaxLength);
        builder.Property(document => document.Title).HasMaxLength(LegalRules.TitleMaxLength);
        builder.Property(document => document.ChangeSummary).HasMaxLength(LegalRules.ChangeSummaryMaxLength);
        builder.Property(document => document.NoticeMode).HasMaxLength(40);
        builder.Property(document => document.Status).HasMaxLength(20);
        builder.HasIndex(document => new { document.Kind, document.Version }).IsUnique();
        builder.HasOne<User>().WithMany().HasForeignKey(document => document.CreatedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<User>().WithMany().HasForeignKey(document => document.PublishedByUserId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class LegalAcceptanceConfiguration : IEntityTypeConfiguration<LegalAcceptance>
{
    public void Configure(EntityTypeBuilder<LegalAcceptance> builder)
    {
        builder.ToTable("legal_acceptances");
        builder.HasIndex(acceptance => new { acceptance.InstitutionId, acceptance.DocumentId }).IsUnique();
        builder.HasOne<LegalDocument>().WithMany().HasForeignKey(acceptance => acceptance.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(acceptance => acceptance.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class LegalNotificationConfiguration : IEntityTypeConfiguration<LegalNotification>
{
    public void Configure(EntityTypeBuilder<LegalNotification> builder)
    {
        builder.ToTable("legal_notifications");
        builder.HasIndex(notification => new { notification.DocumentId, notification.UserId, notification.InstitutionId }).IsUnique();
        builder.HasIndex(notification => new { notification.UserId, notification.InstitutionId });
        builder.HasOne<LegalDocument>().WithMany().HasForeignKey(notification => notification.DocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(notification => notification.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
