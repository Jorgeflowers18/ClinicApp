using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.Extensions.Configuration;

namespace ClinicApp.Api.Tests.Unit;

public class MessagingRulesTests
{
    private static readonly ClinicClock Clock = new("America/Guayaquil", TimeProvider.System);

    [Theory]
    [InlineData(10, 0, "10:00 am")]
    [InlineData(15, 30, "3:30 pm")]
    [InlineData(12, 0, "12:00 pm")]
    [InlineData(0, 5, "12:05 am")]
    public void FormatTime_usa_formato_de_12_horas(int hour, int minute, string expected) =>
        Assert.Equal(expected, TemplateRenderer.FormatTime(new DateTime(2026, 9, 12, hour, minute, 0)));

    [Fact]
    public void FormatDate_en_espanol() =>
        Assert.Equal("12 de septiembre", TemplateRenderer.FormatDate(new DateTime(2026, 9, 12, 10, 0, 0)));

    [Theory]
    [InlineData(60, "60 minutos")]
    [InlineData(1, "1 minuto")]
    [InlineData(72 * 60, "72 horas")]
    public void FormatDuration_en_minutos_hasta_dos_horas_y_luego_en_horas(int minutes, string expected) =>
        Assert.Equal(expected, TemplateRenderer.FormatDuration(TimeSpan.FromMinutes(minutes)));

    [Fact]
    public void Render_reemplaza_todas_las_variables()
    {
        // 15:00 UTC = 10:00 en Guayaquil.
        var values = TemplateRenderer.AppointmentValues("María González", "Sonrisas", new DateTime(2026, 9, 12, 15, 0, 0, DateTimeKind.Utc), "Dra. Carla Ríos", Clock);

        var message = TemplateRenderer.Render(MessageTemplateSeed.RecordatorioBody, values);

        Assert.Equal(
            "Hola María González, te escribimos desde Sonrisas para recordarte tu cita del 12 de septiembre a las 10:00 am con Dra. Carla Ríos. " +
            "Si necesitas reprogramar, contáctanos con anticipación. ¡Te esperamos!",
            message);
    }

    [Fact]
    public void Render_en_una_sola_pasada_un_valor_no_se_toma_como_variable()
    {
        var message = TemplateRenderer.Render("Hola [nombre del cliente], [hora de la cita]", new Dictionary<string, string>
        {
            ["[nombre del cliente]"] = "[hora de la cita]",
            ["[hora de la cita]"] = "10:00 am",
        });

        Assert.Equal("Hola [hora de la cita], 10:00 am", message);
    }

    [Fact]
    public void El_aviso_de_cambio_lleva_la_hora_anterior_y_la_nueva()
    {
        var values = TemplateRenderer.AppointmentValues("Ana", "Sonrisas", new DateTime(2026, 9, 13, 16, 30, 0, DateTimeKind.Utc), "Dr. Paz", Clock,
            previousStartUtc: new DateTime(2026, 9, 12, 15, 0, 0, DateTimeKind.Utc));

        Assert.Equal(
            "Hola Ana, tu cita en Sonrisas cambió. Antes: 12 de septiembre a las 10:00 am. Ahora: 13 de septiembre a las 11:30 am con Dr. Paz.",
            TemplateRenderer.Render(Seed(MessageTypes.Reprogramacion).Body, values));
    }

    private static MessageTemplate Seed(string type) =>
        MessageTemplateSeed.Templates.Single(template => template.Type == type && template.Channel == MessageChannels.Email);

    // ───────────── Plantillas y variables (MSG-02) ─────────────

    private static readonly Dictionary<string, string> Fallbacks =
        MessageTemplateSeed.Variables.Where(variable => variable.Fallback != null).ToDictionary(variable => variable.Token, variable => variable.Fallback!);

    private static readonly Dictionary<string, string> Scopes = MessageTemplateSeed.Variables.ToDictionary(variable => variable.Token, variable => variable.Scope);

    [Fact]
    public void Sin_consultorio_ni_tratamiento_va_el_texto_de_respaldo()
    {
        var values = TemplateRenderer.AppointmentValues("Ana", "", new DateTime(2026, 9, 12, 15, 0, 0, DateTimeKind.Utc), "Dr. Paz", Clock, specialty: "");

        Assert.Equal(
            "Ana: consultorio por confirmar, tratamiento por confirmar, especialidad , en la clínica.",
            TemplateRenderer.Render("[nombre del cliente]: consultorio [consultorio], tratamiento [tratamiento], especialidad [especialidad], en [nombre de la clínica].", values, Fallbacks));
    }

    [Fact]
    public void Con_consultorio_tratamiento_y_especialidad_van_sus_nombres()
    {
        var values = TemplateRenderer.AppointmentValues("Ana", "Sonrisas", new DateTime(2026, 9, 12, 15, 0, 0, DateTimeKind.Utc), "Dr. Paz", Clock,
            specialty: "Ortodoncia", room: "Consultorio 2", treatment: "Limpieza");

        Assert.Equal("Consultorio 2 · Limpieza · Ortodoncia", TemplateRenderer.Render("[consultorio] · [tratamiento] · [especialidad]", values, Fallbacks));
    }

    [Fact]
    public void Las_variantes_con_llaves_se_reemplazan_al_enviar_y_se_convierten_al_guardar()
    {
        var values = TemplateRenderer.AppointmentValues("Ana", "Sonrisas", new DateTime(2026, 9, 12, 15, 0, 0, DateTimeKind.Utc), "Dr. Paz", Clock);

        Assert.Equal("Hola Ana, 10:00 am con Dr. Paz en Sonrisas. {piso}",
            TemplateRenderer.Render("Hola {nombre_paciente}, {hora_cita} con {profesional} en {nombre_institucion}. {piso}", values, Fallbacks));
        Assert.Equal("Hola [nombre del cliente], [consultorio] {piso}", TemplateVariables.Normalize("Hola {nombre_paciente}, {consultorio} {piso}"));
    }

    [Fact]
    public void Las_posiciones_siguen_el_orden_del_asunto_y_el_cuerpo_sin_repetir()
    {
        var id = Guid.NewGuid();
        var positions = TemplateVariables.Positions(id, "Tu cita en [nombre de la clínica]",
            "Hola {nombre_paciente}, [hora de la cita]. [nombre de la clínica] y [nombre del cliente]. [inventada]", Scopes.Keys).ToList();

        Assert.Equal(["[nombre de la clínica]", "[nombre del cliente]", "[hora de la cita]"], positions.Select(entry => entry.VariableToken));
        Assert.Equal([1, 2, 3], positions.Select(entry => entry.Position));
        Assert.All(positions, entry => Assert.Equal(id, entry.TemplateId));
    }

    [Theory]
    [InlineData(MessageTypes.Recordatorio, "Hola [piso]", "La variable [piso] no existe. Usa las variables del editor.")]
    [InlineData(MessageTypes.Recordatorio, "Hola {piso}", "La variable {piso} no existe. Usa las variables del editor.")]
    [InlineData(MessageTypes.Confirmacion, "Abre [enlace]", "La variable [enlace] no se puede usar en esta plantilla.")]
    [InlineData(MessageTypes.Recordatorio, "Antes: [fecha anterior]", "La variable [fecha anterior] no se puede usar en esta plantilla.")]
    [InlineData(MessageTypes.Reprogramacion, "Antes: [fecha anterior], ahora [fecha de la cita] en [nombre de la clínica]", null)]
    [InlineData(MessageTypes.Invitacion, "[nombre del usuario] en [nombre de la clínica]: [enlace]", null)]
    [InlineData(MessageTypes.Invitacion, "[nombre del cliente]", "La variable [nombre del cliente] no se puede usar en esta plantilla.")]
    public void Validar_variables_segun_el_catalogo_y_el_tipo(string type, string body, string? expected)
    {
        var issues = TemplateVariables.Validate(type, new Dictionary<string, string> { ["body"] = body }, Scopes);

        if (expected is null) Assert.Empty(issues);
        else Assert.Equal(new TemplateIssue("body", expected), Assert.Single(issues));
    }

    [Fact]
    public void Las_plantillas_iniciales_solo_usan_variables_permitidas()
    {
        foreach (var template in MessageTemplateSeed.Templates.Where(template => template.Channel == MessageChannels.Email))
        {
            var fields = new Dictionary<string, string> { ["subject"] = template.Subject ?? "", ["body"] = template.Body };
            Assert.Empty(TemplateVariables.Validate(template.Type, fields, Scopes));
        }
        Assert.Equal(MessageTypes.All.Order(), MessageTemplateSeed.Templates.Where(template => template.Channel == MessageChannels.Email).Select(template => template.Type).Order());
        Assert.DoesNotContain("esperamos", Seed(MessageTypes.Cancelacion).Body, StringComparison.OrdinalIgnoreCase);
    }

    // ───────────── Correo ─────────────

    private static EmailSender Sender(string fromName = "", string? replyTo = null) =>
        new("smtp.sonrisas.ec", 587, "usuario", "clave", "no-responder@sonrisas.ec", fromName, replyTo);

    [Fact]
    public void El_correo_lleva_remitente_destinatario_asunto_texto_y_html()
    {
        var message = new OutboundMessage
        {
            Recipient = "ana@correo.com", Subject = "Restablecer tu contraseña",
            Message = "Hola, Ana:\n\nAbre este enlace:\nhttps://clinica.ec/restablecer-contrasena?token=abc&x=1",
        };

        var email = EmailComposer.Build(message, new SendContext("Sonrisas <Quito>"), Sender());

        var from = Assert.Single(email.From.Mailboxes);
        Assert.Equal("no-responder@sonrisas.ec", from.Address);
        Assert.Equal("Sonrisas <Quito>", from.Name); // sin FromName, el nombre de la clínica
        Assert.Equal("ana@correo.com", Assert.Single(email.To.Mailboxes).Address);
        Assert.Equal("Restablecer tu contraseña", email.Subject);
        Assert.EndsWith("@sonrisas.ec", email.MessageId);
        Assert.Contains(EmailComposer.Footer, email.TextBody);
        Assert.Contains("https://clinica.ec/restablecer-contrasena?token=abc&x=1", email.TextBody);
        Assert.Contains("Sonrisas &lt;Quito&gt;", email.HtmlBody); // el nombre va escapado
        Assert.Contains("<a href=\"https://clinica.ec/restablecer-contrasena?token=abc&amp;x=1\">", email.HtmlBody);
        Assert.Empty(email.ReplyTo);
    }

    /// <summary>MC-04 D5: con el correo de la plataforma, el remitente lleva el nombre de la clínica y responde a ella.</summary>
    [Fact]
    public void El_correo_de_la_plataforma_responde_a_la_clinica()
    {
        var message = new OutboundMessage { Recipient = "ana@correo.com", Subject = "Tu cita", Message = "Hola" };

        var email = EmailComposer.Build(message, new SendContext("Sonrisas"), Sender("Clínica Sonrisas", "recepcion@sonrisas.ec"));

        Assert.Equal("Clínica Sonrisas", Assert.Single(email.From.Mailboxes).Name);
        Assert.Equal("recepcion@sonrisas.ec", Assert.Single(email.ReplyTo.Mailboxes).Address);
    }

    [Fact]
    public void Una_direccion_invalida_es_un_error_definitivo()
    {
        var message = new OutboundMessage { Recipient = "no es un correo", Message = "Hola" };

        var error = Assert.Throws<ChannelException>(() => EmailComposer.Build(message, new SendContext("Sonrisas"), Sender()));
        Assert.False(error.Retryable);
    }

    // ───────────── Configuración ─────────────

    private static MessagingSettings Settings(params (string Key, string Value)[] values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(entry => $"Messaging:{entry.Key}", entry => (string?)entry.Value)).Build());

    [Fact]
    public void Smtp_sin_datos_no_arranca_y_dice_cuales_faltan()
    {
        var settings = Settings(("Email:Provider", "smtp"), ("Email:FromAddress", "no-responder@sonrisas.ec"));

        var error = Assert.Throws<InvalidOperationException>(settings.Validate);
        Assert.Contains("Messaging:Email:Host", error.Message);
        Assert.Contains("SMTP_PASSWORD", error.Message);
        Assert.DoesNotContain("FromAddress", error.Message);
    }

    [Fact]
    public void Proveedor_desconocido_no_arranca() =>
        Assert.Throws<InvalidOperationException>(Settings(("Email:Provider", "fax")).Validate);

    [Fact]
    public void Sin_configurar_no_hay_correo_de_la_plataforma_y_se_reintenta_dos_veces()
    {
        var settings = Settings();
        settings.Validate();

        Assert.False(settings.Email.Enabled);
        Assert.False(settings.WhatsApp.IsLog);
        Assert.False(settings.WhatsApp.HasLegacyAccount);
        Assert.Equal(WhatsAppSettings.DefaultApiVersion, settings.WhatsApp.ApiVersion);
        Assert.Equal(3, settings.MaxAttempts);
        Assert.Equal([1, 5], settings.RetryDelaysMinutes);
        Assert.True(settings.RunDispatcher);
    }
}
