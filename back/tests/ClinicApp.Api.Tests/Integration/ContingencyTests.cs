using System.Net;
using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>MSG-03, W7 a W9: cuándo un aviso sale por correo en vez de WhatsApp, y cómo queda registrado.</summary>
[Collection(ApiCollection.Name)]
public class ContingencyTests(ApiFactory api)
{
    private static string Intl(WhatsAppKit.Booking booking) => WhatsAppKit.International(booking.Phone);

    private async Task SetRuleActiveAsync(Guid id, bool active)
    {
        await using var scope = api.Db();
        await scope.Context.MessageContingencyRules.Where(rule => rule.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(rule => rule.Active, active));
    }

    [Fact]
    public async Task Sin_celular_valido_sale_directo_por_correo_con_la_regla()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync(phone: "02 234 5678");

        var message = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
        Assert.Equal(MessageChannels.Email, message.Channel);
        Assert.Equal(booking.Email, message.Recipient);
        Assert.Equal(ContingencyRuleSeed.SinDestinatario, message.ContingencyRuleId);
        Assert.Null(message.FallbackOfId);

        await api.RunDispatcherAsync();
        var row = Assert.Single((await booking.Admin.GetJson($"/api/messaging/messages?appointmentId={booking.Appointment.Id()}"))!.AsArray())!;
        Assert.Equal("sin_destinatario", row.Str("contingency"));
    }

    [Fact]
    public async Task Con_la_plantilla_de_whatsapp_sin_aprobar_sale_directo_por_correo()
    {
        var booking = await api.BookAsync();

        var message = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
        Assert.Equal(MessageChannels.Email, message.Channel);
        Assert.Equal(ContingencyRuleSeed.PlantillaNoDisponible, message.ContingencyRuleId);
        Assert.Equal(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail), message.TemplateId);
    }

    [Fact]
    public async Task Un_error_definitivo_de_whatsapp_crea_la_copia_por_correo_y_se_envia_en_la_misma_vuelta()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync();
        api.Meta.FailFor(Intl(booking), () => FakeMetaHandler.Error(HttpStatusCode.BadRequest, 131026, "Message undeliverable"));
        try
        {
            var whatsApp = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
            await api.RunDispatcherAsync();

            var messages = await api.MessagesAsync(booking.Appointment.Id());
            Assert.Equal(2, messages.Count);
            Assert.Equal(MessageStatuses.Fallida, messages.Single(message => message.Id == whatsApp.Id).Status);
            var copy = messages.Single(message => message.Id != whatsApp.Id);
            Assert.Equal(MessageChannels.Email, copy.Channel);
            Assert.Equal(whatsApp.Id, copy.FallbackOfId);
            Assert.Equal(ContingencyRuleSeed.FalloEnvio, copy.ContingencyRuleId);
            Assert.Equal(whatsApp.AppointmentStart, copy.AppointmentStart);
            Assert.Equal(MessageStatuses.Enviada, copy.Status);
            Assert.Contains("quedó agendada", copy.Message);

            // El WhatsApp fallido ya no es una alerta (salió por correo) y no se puede reenviar.
            var alerts = await booking.Admin.GetJson("/api/alerts");
            Assert.DoesNotContain(alerts!["failedDeliveries"]!.AsArray(), entry => entry.Str("id") == whatsApp.Id.ToString());
            var retry = await booking.Admin.PostJson($"/api/messaging/messages/{whatsApp.Id}/retry", null, HttpStatusCode.Conflict);
            Assert.Equal("Este aviso ya salió por correo.", retry.Str("title"));

            var rows = (await booking.Admin.GetJson($"/api/messaging/messages?appointmentId={booking.Appointment.Id()}"))!.AsArray();
            var copyRow = rows.Single(row => row.Str("id") == copy.Id.ToString())!;
            Assert.Equal(whatsApp.Id.ToString(), copyRow.Str("fallbackOfId"));
            Assert.Equal("fallo_envio", copyRow.Str("contingency"));
        }
        finally
        {
            api.Meta.Recover(Intl(booking));
        }
    }

    [Fact]
    public async Task Tres_intentos_fallidos_de_whatsapp_crean_la_copia_por_correo()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync();
        api.Meta.FailFor(Intl(booking), () => FakeMetaHandler.Error(HttpStatusCode.ServiceUnavailable, 2, "Service temporarily unavailable"));
        try
        {
            var whatsApp = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
            for (var attempt = 0; attempt < 3; attempt++)
            {
                await api.MakeDueAsync(whatsApp.Id);
                await api.RunDispatcherAsync();
            }

            Assert.Equal(MessageStatuses.Fallida, (await api.MessageAsync(whatsApp.Id)).Status);
            var copy = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()), message => message.FallbackOfId == whatsApp.Id);
            Assert.Equal(MessageChannels.Email, copy.Channel);
        }
        finally
        {
            api.Meta.Recover(Intl(booking));
        }
    }

    [Fact]
    public async Task Un_failed_del_webhook_deja_fallido_el_whatsapp_enviado_y_crea_la_copia()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync();
        var whatsApp = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
        await api.RunDispatcherAsync();
        var wamid = (await api.MessageAsync(whatsApp.Id)).ProviderMessageId!;

        var failed = WhatsAppKit.Webhook([WhatsAppKit.Status(wamid, "failed", errorCode: 131026)]);
        await api.PostWebhookAsync(failed);
        await api.PostWebhookAsync(failed); // repetido: no crea otra copia

        var stored = await api.MessageAsync(whatsApp.Id);
        Assert.Equal(MessageStatuses.Fallida, stored.Status);
        Assert.Equal("131026", stored.ErrorCode);
        Assert.Contains("Message undeliverable", stored.Error);
        var copy = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()), message => message.FallbackOfId == whatsApp.Id);
        Assert.Equal(MessageStatuses.Pendiente, copy.Status);
    }

    [Fact]
    public async Task Sin_correo_o_con_la_plantilla_de_correo_inactiva_no_hay_copia()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var withoutEmail = await api.BookAsync(withEmail: false);
        api.Meta.FailFor(Intl(withoutEmail), () => FakeMetaHandler.Error(HttpStatusCode.BadRequest, 131026, "Message undeliverable"));
        var withEmail = await api.BookAsync();
        api.Meta.FailFor(Intl(withEmail), () => FakeMetaHandler.Error(HttpStatusCode.BadRequest, 131026, "Message undeliverable"));
        await using (var scope = api.Db())
        {
            await scope.Context.MessageTemplates.Where(template => template.Id == ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail))
                .ExecuteUpdateAsync(setters => setters.SetProperty(template => template.Active, false));
        }
        try
        {
            await api.RunDispatcherAsync();

            foreach (var booking in new[] { withoutEmail, withEmail })
            {
                var message = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
                Assert.Equal(MessageStatuses.Fallida, message.Status);
                Assert.Equal(MessageChannels.WhatsApp, message.Channel);
            }
        }
        finally
        {
            api.Meta.Recover(Intl(withoutEmail));
            api.Meta.Recover(Intl(withEmail));
            await using var scope = api.Db();
            await scope.Context.MessageTemplates.Where(template => template.Id == ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionEmail))
                .ExecuteUpdateAsync(setters => setters.SetProperty(template => template.Active, true));
        }
    }

    [Fact]
    public async Task Una_regla_inactiva_no_se_aplica()
    {
        await SetRuleActiveAsync(ContingencyRuleSeed.PlantillaNoDisponible, false);
        try
        {
            var booking = await api.BookAsync();
            Assert.Empty(await api.MessagesAsync(booking.Appointment.Id()));
        }
        finally
        {
            await SetRuleActiveAsync(ContingencyRuleSeed.PlantillaNoDisponible, true);
        }
    }

    [Fact]
    public async Task Con_whatsapp_apagado_el_correo_es_el_canal_principal_sin_regla()
    {
        // MC-04 D6: la clínica de las pruebas tiene WhatsApp; aquí se apaga un momento (las pruebas de la colección
        // corren de a una) y se vuelve a encender.
        var booking = await api.BookAsync();
        await SetClinicWhatsAppAsync(active: false);
        try
        {
            await using var scope = api.Db();
            var appointment = await scope.Context.Appointments.AsNoTracking().SingleAsync(entry => entry.Id == booking.Appointment.Id());
            var service = scope.Services.GetRequiredService<IMessagingService>();

            var message = await service.EnqueueAsync(new AppointmentMessageRequest(MessageTypes.Recordatorio, appointment), CancellationToken.None);

            Assert.NotNull(message);
            Assert.Equal(MessageChannels.Email, message.Channel);
            Assert.Null(message.ContingencyRuleId);
            scope.Context.ChangeTracker.Clear(); // no se guarda
        }
        finally
        {
            await SetClinicWhatsAppAsync(active: true);
        }
    }

    private async Task SetClinicWhatsAppAsync(bool active)
    {
        await using var scope = api.Db();
        await scope.Context.InstitutionWhatsAppSettings.ExecuteUpdateAsync(set => set.SetProperty(entry => entry.Active, active));
    }
}
