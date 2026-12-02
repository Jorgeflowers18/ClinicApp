using ClinicApp.Api.Common.Tenancy;
using System.Text.Json;
using ClinicApp.Api.Modules.Appointments;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Patients;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Catálogo de canales de envío. Tabla <c>message_channels</c>, sin CRUD: la llena la migración (MSG-00, A8).
/// Que un canal esté configurado lo dice <c>Messaging:*</c>, no esta tabla.
/// </summary>
public class MessageChannel
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";

    /// <summary><c>false</c> en <c>sms</c>: solo existe por el historial.</summary>
    public bool InUse { get; set; }

    public int SortOrder { get; set; }
}

/// <summary>
/// Un mensaje del servicio: es la cola y el historial a la vez. Tabla <c>outbound_messages</c> (antes
/// <c>notification_logs</c>). Se guarda <c>pendiente</c> en la transacción de quien lo pide y lo envía
/// <see cref="MessageDispatcher"/>. Su contenido se guarda siempre completo (MSG-00, A7), y ninguna fila se borra.
/// </summary>
public class OutboundMessage : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }

    /// <summary>Destinatario paciente. Exactamente uno de <see cref="PatientId"/> y <see cref="UserId"/>.</summary>
    public Guid? PatientId { get; set; }

    /// <summary>Destinatario del personal (recuperación de contraseña, invitación).</summary>
    public Guid? UserId { get; set; }

    public Guid? AppointmentId { get; set; }

    /// <summary>Hora de la cita cuando se armó el mensaje: distingue los avisos de una cita reprogramada.</summary>
    public DateTime? AppointmentStart { get; set; }

    public string Type { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Status { get; set; } = MessageStatuses.Pendiente;

    /// <summary>Correo o teléfono usado. No se expone.</summary>
    public string Recipient { get; set; } = "";

    /// <summary>La plantilla con la que se armó (MSG-02, P12). Null en los mensajes anteriores a MSG-02.</summary>
    public Guid? TemplateId { get; set; }

    /// <summary>Asunto (solo correo).</summary>
    public string? Subject { get; set; }

    /// <summary>El texto completo, tal como salió.</summary>
    public string Message { get; set; } = "";

    /// <summary>Solo WhatsApp: los valores de <c>{{1}}…{{n}}</c>, en orden (MSG-03).</summary>
    public List<string>? Parameters { get; set; }

    /// <summary>Solo WhatsApp: nombre de la plantilla en Meta al momento del envío.</summary>
    public string? ProviderTemplateName { get; set; }

    /// <summary>Solo WhatsApp: idioma de la plantilla en Meta (<c>es</c>).</summary>
    public string? ProviderTemplateLanguage { get; set; }

    /// <summary>WhatsApp: cuándo lo entregó Meta (webhook, MSG-03 W10).</summary>
    public DateTime? DeliveredAt { get; set; }

    /// <summary>WhatsApp: cuándo lo leyó el paciente (webhook).</summary>
    public DateTime? ReadAt { get; set; }

    /// <summary>La copia por correo apunta al WhatsApp que falló (MSG-03, W8).</summary>
    public Guid? FallbackOfId { get; set; }

    /// <summary>La regla de contingencia que mandó este mensaje por correo (MSG-03, W8).</summary>
    public Guid? ContingencyRuleId { get; set; }

    /// <summary>Solo en los correos con enlace: si vence sin enviarse, el mensaje queda fallido.</summary>
    public DateTime? ExpiresAt { get; set; }

    public int Attempts { get; set; }
    public DateTime NextAttemptAt { get; set; }

    /// <summary>Id que devuelve el proveedor (Message-ID del correo, wamid de WhatsApp).</summary>
    public string? ProviderMessageId { get; set; }

    /// <summary>Código de error del proveedor (por ejemplo, 550 de SMTP).</summary>
    public string? ErrorCode { get; set; }

    /// <summary>Por qué falló, o por qué se descartó.</summary>
    public string? Error { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Cuándo terminó: enviado, fallido o descartado.</summary>
    public DateTime? SentAt { get; set; }
}

public static class MessageChannels
{
    public const string Email = "email";
    public const string WhatsApp = "whatsapp";

    /// <summary>Ya no se usa: solo por el historial (MSG-00, A5).</summary>
    public const string Sms = "sms";
}

public static class MessageTypes
{
    public const string Confirmacion = "confirmacion_cita";
    public const string Recordatorio = "recordatorio_cita";
    public const string Reprogramacion = "reprogramacion_cita";
    public const string Cancelacion = "cancelacion_cita";
    public const string RecuperacionContrasena = "recuperacion_contrasena";
    public const string Invitacion = "invitacion";

    /// <summary>Los que van a pacientes (los que muestra el historial de Mensajería).</summary>
    public static readonly string[] Patient = [Confirmacion, Recordatorio, Reprogramacion, Cancelacion];

    /// <summary>Los que van al personal (solo por correo; no los muestra ningún endpoint).</summary>
    public static readonly string[] Staff = [RecuperacionContrasena, Invitacion];

    public static readonly string[] All = [.. Patient, .. Staff];
}

public static class MessageStatuses
{
    /// <summary>En la cola. No sale en el historial.</summary>
    public const string Pendiente = "pendiente";
    public const string Enviada = "enviada";
    public const string Fallida = "fallida";

    /// <summary>Ya no correspondía enviarlo (la cita se canceló o se reprogramó). Se conserva con el motivo.</summary>
    public const string Descartada = "descartada";

    /// <summary>WhatsApp: Meta lo entregó al teléfono (webhook). Solo avanza: enviada → entregada → leida.</summary>
    public const string Entregada = "entregada";

    /// <summary>WhatsApp: el paciente lo leyó (webhook).</summary>
    public const string Leida = "leida";

    public static readonly string[] All = [Pendiente, Enviada, Entregada, Leida, Fallida, Descartada];

    /// <summary>El proveedor lo aceptó: enviada, entregada o leída.</summary>
    public static readonly string[] Accepted = [Enviada, Entregada, Leida];
}

public class MessageChannelConfiguration : IEntityTypeConfiguration<MessageChannel>
{
    public void Configure(EntityTypeBuilder<MessageChannel> builder)
    {
        builder.ToTable("message_channels");
        builder.HasKey(channel => channel.Code);
        builder.Property(channel => channel.Code).HasMaxLength(10);
        builder.Property(channel => channel.Name).HasMaxLength(40);
        builder.Property(channel => channel.Description).HasMaxLength(200);

        builder.HasData(
            new MessageChannel { Code = MessageChannels.Email, Name = "Correo", Description = "Correos a pacientes y al personal, por SMTP.", InUse = true, SortOrder = 1 },
            new MessageChannel { Code = MessageChannels.WhatsApp, Name = "WhatsApp", Description = "Avisos de citas a pacientes, con plantillas aprobadas por Meta.", InUse = true, SortOrder = 2 },
            new MessageChannel { Code = MessageChannels.Sms, Name = "SMS", Description = "Ya no se usa: solo por el historial.", InUse = false, SortOrder = 3 });
    }
}

public class OutboundMessageConfiguration : IEntityTypeConfiguration<OutboundMessage>
{
    private static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(value => $"'{value}'"));

    public void Configure(EntityTypeBuilder<OutboundMessage> builder)
    {
        builder.ToTable("outbound_messages", table =>
        {
            table.HasCheckConstraint("ck_outbound_messages_type", $"type IN ({InList(MessageTypes.All)})");
            table.HasCheckConstraint("ck_outbound_messages_status", $"status IN ({InList(MessageStatuses.All)})");
            table.HasCheckConstraint("ck_outbound_messages_recipient", "(patient_id IS NULL) <> (user_id IS NULL)");
        });

        builder.Property(message => message.Type).HasMaxLength(25);
        builder.Property(message => message.Channel).HasMaxLength(10);
        builder.Property(message => message.Status).HasMaxLength(10);
        builder.Property(message => message.Recipient).HasMaxLength(254);
        builder.Property(message => message.Subject).HasMaxLength(200);
        builder.Property(message => message.Message).HasMaxLength(2000);
        builder.Property(message => message.ProviderMessageId).HasMaxLength(128);
        builder.Property(message => message.ErrorCode).HasMaxLength(20);
        builder.Property(message => message.Error).HasMaxLength(500);
        builder.Property(message => message.ProviderTemplateName).HasMaxLength(100);
        builder.Property(message => message.ProviderTemplateLanguage).HasMaxLength(10);
        builder.Property(message => message.Parameters)
            .HasColumnType("jsonb")
            .HasConversion(
                value => value == null ? null : JsonSerializer.Serialize(value, (JsonSerializerOptions?)null),
                value => value == null ? null : JsonSerializer.Deserialize<List<string>>(value, (JsonSerializerOptions?)null),
                new ValueComparer<List<string>?>(
                    (left, right) => left == null ? right == null : right != null && left.SequenceEqual(right),
                    value => value == null ? 0 : value.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
                    value => value == null ? null : value.ToList()));

        builder.HasOne<Patient>().WithMany().HasForeignKey(message => message.PatientId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(message => message.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Appointment>().WithMany().HasForeignKey(message => message.AppointmentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MessageChannel>().WithMany().HasForeignKey(message => message.Channel).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MessageTemplate>().WithMany().HasForeignKey(message => message.TemplateId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<OutboundMessage>().WithMany().HasForeignKey(message => message.FallbackOfId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MessageContingencyRule>().WithMany().HasForeignKey(message => message.ContingencyRuleId).OnDelete(DeleteBehavior.Restrict);

        // El mismo aviso no se repite para la misma hora de una cita (por ejemplo, un solo recordatorio). Los
        // descartados no cuentan: si la cita vuelve a su hora, su aviso se puede crear otra vez. Las copias por correo
        // de un WhatsApp fallido tampoco (MSG-03, W8): son el mismo aviso.
        builder.HasIndex(message => new { message.AppointmentId, message.Type, message.AppointmentStart })
            .IsUnique()
            .HasFilter("appointment_id IS NOT NULL AND status <> 'descartada' AND fallback_of_id IS NULL");
        builder.HasIndex(message => message.FallbackOfId);
        builder.HasIndex(message => new { message.Status, message.NextAttemptAt });
        builder.HasIndex(message => message.SentAt);
        builder.HasIndex(message => message.PatientId);
        builder.HasIndex(message => message.UserId);
        builder.HasIndex(message => message.ProviderMessageId).IsUnique().HasFilter("provider_message_id IS NOT NULL");
    }
}
