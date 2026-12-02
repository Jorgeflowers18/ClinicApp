using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Plantilla de un tipo de mensaje para un canal (MSG-02, P1). Tabla <c>message_templates</c>: una fila por
/// <c>(type, channel)</c>. Las del personal son de solo lectura (P3) y siempre activas (P4).
/// </summary>
public class MessageTemplate : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }
    public string Type { get; set; } = "";

    /// <summary>Canal por el que se usa la plantilla (<c>message_channels.code</c>).</summary>
    public string Channel { get; set; } = "";

    /// <summary>Para el front: "Confirmación de cita · Correo".</summary>
    public string Name { get; set; } = "";

    /// <summary>Asunto: obligatorio en correo.</summary>
    public string? Subject { get; set; }

    public string Body { get; set; } = "";

    /// <summary><c>false</c> en las del personal: su texto cambia con una migración.</summary>
    public bool Editable { get; set; } = true;

    /// <summary>Una inactiva no se envía, pero se sigue viendo.</summary>
    public bool Active { get; set; } = true;

    public DateTime UpdatedAt { get; set; }
    public Guid? UpdatedByUserId { get; set; }

    /// <summary>Solo WhatsApp: nombre de la plantilla en Meta (minúsculas, números y <c>_</c>).</summary>
    public string? ProviderTemplateName { get; set; }

    /// <summary>Solo WhatsApp: idioma en Meta (<c>es</c>).</summary>
    public string? ProviderLanguage { get; set; }

    /// <summary>Solo WhatsApp: estado en Meta (<see cref="ProviderStatuses"/>). Solo se envía si está <c>aprobada</c>.</summary>
    public string? ProviderStatus { get; set; }

    /// <summary>Motivo del rechazo, o qué no coincide.</summary>
    public string? ProviderStatusReason { get; set; }

    public DateTime? ProviderSyncedAt { get; set; }

    /// <summary>Las variables que usa, en orden (se recalculan al guardar). En WhatsApp, la posición es el <c>{{n}}</c>.</summary>
    public List<MessageTemplateVariable> Variables { get; set; } = [];
}

/// <summary>
/// Catálogo de variables (MSG-02, P5). Tabla <c>message_variables</c>, sin CRUD: la llena la migración. El servidor
/// sabe resolver exactamente las que están aquí (<see cref="TemplateVariables"/>).
/// </summary>
public class MessageVariable
{
    /// <summary>Con corchetes: <c>[nombre del cliente]</c>.</summary>
    public string Token { get; set; } = "";
    public string Label { get; set; } = "";

    /// <summary>De dónde sale el valor.</summary>
    public string Source { get; set; } = "";

    /// <summary>Valor para la vista previa.</summary>
    public string Example { get; set; } = "";

    /// <summary>Qué se pone si falta el dato; <c>null</c>: el dato siempre existe.</summary>
    public string? Fallback { get; set; }

    /// <summary>En qué plantillas se puede usar (<see cref="VariableScopes"/>).</summary>
    public string Scope { get; set; } = VariableScopes.Cita;

    public int SortOrder { get; set; }
}

/// <summary>Qué variables usa una plantilla y en qué posición (MSG-02, P6). Tabla <c>message_template_variables</c>.</summary>
public class MessageTemplateVariable
{
    public Guid TemplateId { get; set; }

    /// <summary>1, 2, 3…: en correo, el orden en que aparecen en el asunto y el cuerpo. En WhatsApp, el <c>{{n}}</c>.</summary>
    public int Position { get; set; }

    public string VariableToken { get; set; } = "";
}

/// <summary>Estado de una plantilla de WhatsApp en Meta (MSG-03, W3).</summary>
public static class ProviderStatuses
{
    /// <summary>Sin nombre en Meta, o no existe allí.</summary>
    public const string SinConfigurar = "sin_configurar";
    public const string Pendiente = "pendiente";
    public const string Aprobada = "aprobada";
    public const string Rechazada = "rechazada";
    public const string Pausada = "pausada";
    public const string Desactivada = "desactivada";

    /// <summary>El texto de Meta tiene otra cantidad de <c>{{n}}</c> que las variables guardadas.</summary>
    public const string NoCoincide = "no_coincide";

    public static readonly string[] All = [SinConfigurar, Pendiente, Aprobada, Rechazada, Pausada, Desactivada, NoCoincide];
}

public static class VariableScopes
{
    /// <summary>Los 4 avisos de citas.</summary>
    public const string Cita = "cita";

    /// <summary>Solo el aviso de cambio de horario.</summary>
    public const string Reprogramacion = "reprogramacion";

    /// <summary>Los 2 correos del personal.</summary>
    public const string Personal = "personal";

    public const string Todas = "todas";

    public static readonly string[] All = [Cita, Reprogramacion, Personal, Todas];

    /// <summary>Si una variable de <paramref name="scope"/> se puede usar en una plantilla del tipo <paramref name="type"/>.</summary>
    public static bool Allows(string scope, string type) => scope switch
    {
        Todas => true,
        Cita => MessageTypes.Patient.Contains(type),
        Reprogramacion => type == MessageTypes.Reprogramacion,
        Personal => MessageTypes.Staff.Contains(type),
        _ => false,
    };
}

/// <summary>Las plantillas y variables iniciales (MSG-02, § 3.4 y § 3.5). Cambiarlas requiere una migración.</summary>
public static class MessageTemplateSeed
{
    public static readonly DateTime SeededAt = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Las de WhatsApp (MSG-03). Va antes de <see cref="Templates"/>, que la usa al inicializarse.</summary>
    public static readonly DateTime WhatsAppSeededAt = new(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc);

    public static readonly Guid ConfirmacionEmail = Guid.Parse("00000000-0000-7000-8000-0000000000e1");
    public static readonly Guid RecordatorioEmail = Guid.Parse("00000000-0000-7000-8000-0000000000e2");
    public static readonly Guid ReprogramacionEmail = Guid.Parse("00000000-0000-7000-8000-0000000000e3");
    public static readonly Guid CancelacionEmail = Guid.Parse("00000000-0000-7000-8000-0000000000e4");
    public static readonly Guid RecuperacionEmail = Guid.Parse("00000000-0000-7000-8000-0000000000e5");
    public static readonly Guid InvitacionEmail = Guid.Parse("00000000-0000-7000-8000-0000000000e6");
    public static readonly Guid ConfirmacionWhatsApp = Guid.Parse("00000000-0000-7000-8000-0000000000f1");
    public static readonly Guid RecordatorioWhatsApp = Guid.Parse("00000000-0000-7000-8000-0000000000f2");
    public static readonly Guid ReprogramacionWhatsApp = Guid.Parse("00000000-0000-7000-8000-0000000000f3");
    public static readonly Guid CancelacionWhatsApp = Guid.Parse("00000000-0000-7000-8000-0000000000f4");

    /// <summary>El texto predeterminado de la antigua plantilla única; la migración lo reemplaza por el que tenía la clínica.</summary>
    public const string RecordatorioBody =
        "Hola [nombre del cliente], te escribimos desde [nombre de la clínica] para recordarte tu cita del [fecha de la cita] " +
        "a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación. ¡Te esperamos!";

    public static readonly MessageVariable[] Variables =
    [
        new() { Token = TemplateRenderer.ClinicName, Label = "Nombre de la clínica", Source = "Nombre del perfil institucional", Example = "Clínica Sonrisas", Fallback = "la clínica", Scope = VariableScopes.Todas, SortOrder = 1 },
        new() { Token = TemplateRenderer.PatientName, Label = "Nombre del cliente", Source = "Nombres y apellidos del paciente", Example = "María González", Scope = VariableScopes.Cita, SortOrder = 2 },
        new() { Token = TemplateRenderer.AppointmentDate, Label = "Fecha de la cita", Source = "Fecha de inicio de la cita, en la hora de la clínica", Example = "12 de septiembre", Scope = VariableScopes.Cita, SortOrder = 3 },
        new() { Token = TemplateRenderer.AppointmentTime, Label = "Hora de la cita", Source = "Hora de inicio de la cita, en la hora de la clínica", Example = "10:00 am", Scope = VariableScopes.Cita, SortOrder = 4 },
        new() { Token = TemplateRenderer.Professional, Label = "Profesional", Source = "Nombre del profesional de la cita", Example = "Dra. Carla Ríos", Scope = VariableScopes.Cita, SortOrder = 5 },
        new() { Token = TemplateRenderer.Specialty, Label = "Especialidad", Source = "Especialidades del profesional de la cita", Example = "Ortodoncia", Fallback = "", Scope = VariableScopes.Cita, SortOrder = 6 },
        new() { Token = TemplateRenderer.Room, Label = "Consultorio", Source = "Consultorio de la cita", Example = "Consultorio 1", Fallback = "por confirmar", Scope = VariableScopes.Cita, SortOrder = 7 },
        new() { Token = TemplateRenderer.Treatment, Label = "Tratamiento", Source = "Tratamiento de la cita", Example = "Limpieza dental", Fallback = "por confirmar", Scope = VariableScopes.Cita, SortOrder = 8 },
        new() { Token = TemplateRenderer.PreviousDate, Label = "Fecha anterior", Source = "Fecha de la cita que el paciente conocía, antes del cambio", Example = "10 de septiembre", Scope = VariableScopes.Reprogramacion, SortOrder = 9 },
        new() { Token = TemplateRenderer.PreviousTime, Label = "Hora anterior", Source = "Hora de la cita que el paciente conocía, antes del cambio", Example = "3:30 pm", Scope = VariableScopes.Reprogramacion, SortOrder = 10 },
        new() { Token = TemplateRenderer.UserName, Label = "Nombre del usuario", Source = "Nombre de la cuenta del personal", Example = "Ana Torres", Scope = VariableScopes.Personal, SortOrder = 11 },
        new() { Token = TemplateRenderer.Link, Label = "Enlace", Source = "Enlace para elegir la contraseña", Example = "https://clinicapp.ec/restablecer?token=…", Scope = VariableScopes.Personal, SortOrder = 12 },
        new() { Token = TemplateRenderer.Validity, Label = "Vigencia", Source = "Cuánto vale el enlace", Example = "60 minutos", Scope = VariableScopes.Personal, SortOrder = 13 },
        // MC-02 D12: la sede de la cita.
        new() { Token = TemplateRenderer.Branch, Label = "Sede", Source = "Nombre de la sede de la cita", Example = "Sede Norte", Fallback = "", Scope = VariableScopes.Cita, SortOrder = 14 },
        new() { Token = TemplateRenderer.BranchAddress, Label = "Dirección de la sede", Source = "Dirección de la sede de la cita", Example = "Av. Amazonas N24-03", Fallback = "", Scope = VariableScopes.Cita, SortOrder = 15 },
    ];

    public static readonly MessageTemplate[] Templates =
    [
        Email(ConfirmacionEmail, MessageTypes.Confirmacion, "Confirmación de cita · Correo", "Tu cita en [nombre de la clínica]",
            "Hola [nombre del cliente], tu cita en [nombre de la clínica] quedó agendada para el [fecha de la cita] a las [hora de la cita] " +
            "con [profesional]. Si necesitas reprogramar, contáctanos con anticipación."),
        Email(RecordatorioEmail, MessageTypes.Recordatorio, "Recordatorio de cita · Correo", "Recordatorio de tu cita", RecordatorioBody),
        Email(ReprogramacionEmail, MessageTypes.Reprogramacion, "Cambio de horario · Correo", "Tu cita cambió de horario",
            "Hola [nombre del cliente], tu cita en [nombre de la clínica] cambió. Antes: [fecha anterior] a las [hora anterior]. " +
            "Ahora: [fecha de la cita] a las [hora de la cita] con [profesional]."),
        Email(CancelacionEmail, MessageTypes.Cancelacion, "Cancelación de cita · Correo", "Tu cita fue cancelada",
            "Hola [nombre del cliente], te confirmamos que tu cita del [fecha de la cita] a las [hora de la cita] con [profesional] " +
            "en [nombre de la clínica] fue cancelada."),
        Email(RecuperacionEmail, MessageTypes.RecuperacionContrasena, "Recuperación de contraseña · Correo", "Restablecer tu contraseña de ClinicApp",
            "Hola, [nombre del usuario]:\n\nPara elegir una contraseña nueva, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no lo pediste, ignora este correo.",
            editable: false),
        Email(InvitacionEmail, MessageTypes.Invitacion, "Invitación · Correo", "Tu acceso a ClinicApp",
            "Hola, [nombre del usuario]:\n\nTe dieron acceso a ClinicApp en [nombre de la clínica]. Para elegir tu contraseña, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no esperabas este correo, ignóralo.",
            editable: false),

        // MSG-03 (W2): el texto sugerido para registrar en Meta. Inactivas y sin configurar hasta que la clínica las
        // cree en Meta y se sincronicen.
        WhatsApp(ConfirmacionWhatsApp, MessageTypes.Confirmacion, "Confirmación de cita · WhatsApp", "clinicapp_confirmacion_cita",
            "Hola {{1}}, tu cita en {{2}} quedó agendada para el {{3}} a las {{4}} con {{5}}. Si necesitas reprogramar, contáctanos con anticipación."),
        WhatsApp(RecordatorioWhatsApp, MessageTypes.Recordatorio, "Recordatorio de cita · WhatsApp", "clinicapp_recordatorio_cita",
            "Hola {{1}}, te recordamos tu cita en {{2}} el {{3}} a las {{4}} con {{5}}. ¡Te esperamos!"),
        WhatsApp(ReprogramacionWhatsApp, MessageTypes.Reprogramacion, "Cambio de horario · WhatsApp", "clinicapp_reprogramacion_cita",
            "Hola {{1}}, tu cita en {{2}} cambió. Antes: {{3}} a las {{4}}. Ahora: {{5}} a las {{6}} con {{7}}."),
        WhatsApp(CancelacionWhatsApp, MessageTypes.Cancelacion, "Cancelación de cita · WhatsApp", "clinicapp_cancelacion_cita",
            "Hola {{1}}, te confirmamos que tu cita del {{2}} a las {{3}} con {{4}} en {{5}} fue cancelada."),
    ];

    /// <summary>WhatsApp: qué variable de la app va en cada <c>{{n}}</c> (la posición es el n).</summary>
    public static readonly IReadOnlyDictionary<Guid, string[]> WhatsAppVariables = new Dictionary<Guid, string[]>
    {
        [ConfirmacionWhatsApp] = [TemplateRenderer.PatientName, TemplateRenderer.ClinicName, TemplateRenderer.AppointmentDate, TemplateRenderer.AppointmentTime, TemplateRenderer.Professional],
        [RecordatorioWhatsApp] = [TemplateRenderer.PatientName, TemplateRenderer.ClinicName, TemplateRenderer.AppointmentDate, TemplateRenderer.AppointmentTime, TemplateRenderer.Professional],
        [ReprogramacionWhatsApp] = [TemplateRenderer.PatientName, TemplateRenderer.ClinicName, TemplateRenderer.PreviousDate, TemplateRenderer.PreviousTime,
            TemplateRenderer.AppointmentDate, TemplateRenderer.AppointmentTime, TemplateRenderer.Professional],
        [CancelacionWhatsApp] = [TemplateRenderer.PatientName, TemplateRenderer.AppointmentDate, TemplateRenderer.AppointmentTime, TemplateRenderer.Professional, TemplateRenderer.ClinicName],
    };

    /// <summary>Las filas de <c>message_template_variables</c> de las plantillas iniciales.</summary>
    public static IEnumerable<MessageTemplateVariable> TemplateVariableRows() =>
        Templates.SelectMany(template => WhatsAppVariables.TryGetValue(template.Id, out var tokens)
            ? tokens.Select((token, index) => new MessageTemplateVariable { TemplateId = template.Id, Position = index + 1, VariableToken = token })
            : TemplateVariables.Positions(template.Id, template.Subject, template.Body, Variables.Select(variable => variable.Token)));

    private static MessageTemplate Email(Guid id, string type, string name, string subject, string body, bool editable = true) => new()
    {
        Id = id, Type = type, Channel = MessageChannels.Email, Name = name, Subject = subject, Body = body,
        Editable = editable, Active = true, UpdatedAt = SeededAt,
    };

    private static MessageTemplate WhatsApp(Guid id, string type, string name, string providerName, string body) => new()
    {
        Id = id, Type = type, Channel = MessageChannels.WhatsApp, Name = name, Body = body, Editable = true, Active = false,
        UpdatedAt = WhatsAppSeededAt, ProviderTemplateName = providerName, ProviderLanguage = "es", ProviderStatus = ProviderStatuses.SinConfigurar,
    };
}

public class MessageTemplateConfiguration : IEntityTypeConfiguration<MessageTemplate>
{
    private static string InList(IEnumerable<string> values) => string.Join(", ", values.Select(value => $"'{value}'"));

    public void Configure(EntityTypeBuilder<MessageTemplate> builder)
    {
        builder.ToTable("message_templates", table =>
        {
            table.HasCheckConstraint("ck_message_templates_type", $"type IN ({InList(MessageTypes.All)})");
            table.HasCheckConstraint("ck_message_templates_subject", $"channel <> '{MessageChannels.Email}' OR subject IS NOT NULL");
            table.HasCheckConstraint("ck_message_templates_active", "editable OR active");
            table.HasCheckConstraint("ck_message_templates_whatsapp_active",
                $"channel <> '{MessageChannels.WhatsApp}' OR NOT active OR provider_status = '{ProviderStatuses.Aprobada}'");
            table.HasCheckConstraint("ck_message_templates_provider_status", $"provider_status IN ({InList(ProviderStatuses.All)})");
        });
        builder.Property(template => template.Type).HasMaxLength(25);
        builder.Property(template => template.Channel).HasMaxLength(10);
        builder.Property(template => template.Name).HasMaxLength(80);
        builder.Property(template => template.Subject).HasMaxLength(150);
        builder.Property(template => template.Body).HasMaxLength(2000);
        builder.Property(template => template.ProviderTemplateName).HasMaxLength(100);
        builder.Property(template => template.ProviderLanguage).HasMaxLength(10);
        builder.Property(template => template.ProviderStatus).HasMaxLength(15);
        builder.Property(template => template.ProviderStatusReason).HasMaxLength(300);

        builder.HasIndex(template => new { template.InstitutionId, template.Type, template.Channel }).IsUnique();
        builder.HasOne<MessageChannel>().WithMany().HasForeignKey(template => template.Channel).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(template => template.UpdatedByUserId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(template => template.Variables).WithOne().HasForeignKey(variable => variable.TemplateId).OnDelete(DeleteBehavior.Cascade);

        builder.HasData(MessageTemplateSeed.Templates.Select(template => new MessageTemplate
        {
            // Las de la primera clínica; las clínicas nuevas reciben una copia (InstitutionProvisioning, MC-01 D6).
            InstitutionId = Institution.InstitutionProfile.DemoId,
            Id = template.Id, Type = template.Type, Channel = template.Channel, Name = template.Name, Subject = template.Subject,
            Body = template.Body, Editable = template.Editable, Active = template.Active, UpdatedAt = template.UpdatedAt,
            ProviderTemplateName = template.ProviderTemplateName, ProviderLanguage = template.ProviderLanguage, ProviderStatus = template.ProviderStatus,
        }));
    }
}

public class MessageVariableConfiguration : IEntityTypeConfiguration<MessageVariable>
{
    public void Configure(EntityTypeBuilder<MessageVariable> builder)
    {
        builder.ToTable("message_variables", table =>
            table.HasCheckConstraint("ck_message_variables_scope", $"scope IN ({string.Join(", ", VariableScopes.All.Select(scope => $"'{scope}'"))})"));
        builder.HasKey(variable => variable.Token);
        builder.Property(variable => variable.Token).HasMaxLength(40);
        builder.Property(variable => variable.Label).HasMaxLength(60);
        builder.Property(variable => variable.Source).HasMaxLength(200);
        builder.Property(variable => variable.Example).HasMaxLength(100);
        builder.Property(variable => variable.Fallback).HasMaxLength(60);
        builder.Property(variable => variable.Scope).HasMaxLength(15);

        builder.HasData(MessageTemplateSeed.Variables);
    }
}

public class MessageTemplateVariableConfiguration : IEntityTypeConfiguration<MessageTemplateVariable>
{
    public void Configure(EntityTypeBuilder<MessageTemplateVariable> builder)
    {
        builder.ToTable("message_template_variables");
        builder.HasKey(variable => new { variable.TemplateId, variable.Position });
        builder.Property(variable => variable.VariableToken).HasMaxLength(40);
        builder.HasOne<MessageVariable>().WithMany().HasForeignKey(variable => variable.VariableToken).OnDelete(DeleteBehavior.Restrict);

        builder.HasData(MessageTemplateSeed.TemplateVariableRows());
    }
}
