using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Notifications;

/// <summary>
/// Plantilla del mensaje (una sola para confirmación, recordatorio y cancelación). Tabla <c>notification_templates</c>.
/// MSG-02 la reemplaza por <c>message_templates</c>: una por tipo y canal.
/// </summary>
public class NotificationTemplate
{
    public static readonly Guid SingleId = Guid.Parse("00000000-0000-7000-8000-0000000000d1");

    public const string DefaultMessage =
        "Hola [nombre del cliente], te escribimos desde [nombre de la clínica] para recordarte tu cita del [fecha de la cita] " +
        "a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación. ¡Te esperamos!";

    public Guid Id { get; set; }
    public string Message { get; set; } = "";
    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }
}

public class NotificationTemplateConfiguration : IEntityTypeConfiguration<NotificationTemplate>
{
    public void Configure(EntityTypeBuilder<NotificationTemplate> builder)
    {
        builder.ToTable("notification_templates");
        builder.Property(template => template.Message).HasMaxLength(1000);
        builder.HasOne<User>().WithMany().HasForeignKey(template => template.UpdatedByUserId).OnDelete(DeleteBehavior.SetNull);

        // La migración inserta la plantilla predeterminada del mock.
        builder.HasData(new NotificationTemplate
        {
            Id = NotificationTemplate.SingleId,
            Message = NotificationTemplate.DefaultMessage,
            UpdatedAt = new DateTime(2026, 11, 17, 0, 0, 0, DateTimeKind.Utc),
        });
    }
}
