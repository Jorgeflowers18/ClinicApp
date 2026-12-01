using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Messaging.Channels;
using ClinicApp.Api.Modules.Notifications;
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

        var message = TemplateRenderer.Render(NotificationTemplate.DefaultMessage, values);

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
            TemplateRenderer.Render(AppointmentTexts.Reprogramacion, values));
    }

    // ───────────── Correo ─────────────

    private static EmailSettings Email(params (string Key, string Value)[] values) =>
        new(new ConfigurationBuilder().AddInMemoryCollection(values.ToDictionary(entry => $"Email:{entry.Key}", entry => (string?)entry.Value)).Build().GetSection("Email"));

    [Fact]
    public void El_correo_lleva_remitente_destinatario_asunto_texto_y_html()
    {
        var settings = Email(("Provider", "smtp"), ("FromAddress", "no-responder@sonrisas.ec"), ("FromName", ""));
        var message = new OutboundMessage
        {
            Recipient = "ana@correo.com", Subject = "Restablecer tu contraseña",
            Message = "Hola, Ana:\n\nAbre este enlace:\nhttps://clinica.ec/restablecer-contrasena?token=abc&x=1",
        };

        var email = EmailComposer.Build(message, new SendContext("Sonrisas <Quito>"), settings);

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
    }

    [Fact]
    public void Una_direccion_invalida_es_un_error_definitivo()
    {
        var settings = Email(("Provider", "smtp"), ("FromAddress", "no-responder@sonrisas.ec"));
        var message = new OutboundMessage { Recipient = "no es un correo", Message = "Hola" };

        var error = Assert.Throws<ChannelException>(() => EmailComposer.Build(message, new SendContext("Sonrisas"), settings));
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
    public void Sin_proveedor_no_hay_mensajes_a_pacientes_y_se_reintenta_dos_veces()
    {
        var settings = Settings();
        settings.Validate();

        Assert.False(settings.PatientMessagingEnabled);
        Assert.Equal(3, settings.MaxAttempts);
        Assert.Equal([1, 5], settings.RetryDelaysMinutes);
        Assert.True(settings.RunDispatcher);
    }
}
