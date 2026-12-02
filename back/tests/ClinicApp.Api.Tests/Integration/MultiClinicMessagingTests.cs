using System.Net;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MC-04: cada clínica con sus medios de contacto. La primera clínica tiene el WhatsApp copiado del servidor (número
/// 111); las otras son clínicas nuevas con su propia cuenta.
/// </summary>
[Collection(ApiCollection.Name)]
public class MultiClinicMessagingTests(ApiFactory api)
{
    [Fact]
    public async Task Cada_clinica_envia_con_su_numero_y_su_token()
    {
        var clinic = await api.NewMessagingClinicAsync();
        var (phone, waba, token, secret) = ClinicMessagingKit.NewAccount();
        await clinic.Admin.SaveWhatsAppAsync(phone, waba, token, secret);
        await api.ApproveClinicWhatsAppAsync(clinic.Id);

        var booking = await clinic.Admin.BookInAsync();
        var message = Assert.Single(await api.MessagesInAsync(clinic.Id, booking.Appointment.Id()));
        Assert.Equal(MessageChannels.WhatsApp, message.Channel);
        await api.RunDispatcherAsync();

        var request = Assert.Single(api.Meta.Requests, entry => entry.Method == HttpMethod.Post
            && entry.Body?["to"]?.GetValue<string>() == WhatsAppKit.International(booking.Phone).TrimStart('+'));
        Assert.Equal($"/v23.0/{phone}/messages", request.Path);
        Assert.Equal($"Bearer {token}", request.Authorization);
    }

    [Fact]
    public async Task El_webhook_de_una_clinica_solo_acepta_su_firma_y_solo_cambia_sus_mensajes()
    {
        var clinic = await api.NewMessagingClinicAsync();
        var (phone, waba, token, secret) = ClinicMessagingKit.NewAccount();
        var saved = await clinic.Admin.SaveWhatsAppAsync(phone, waba, token, secret);
        var key = saved!["whatsApp"].Str("webhookUrl").Split('/').Last();
        await api.ApproveClinicWhatsAppAsync(clinic.Id);
        var own = await clinic.Admin.BookInAsync();

        // Un mensaje de la primera clínica, ya enviado.
        await using var restore = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var other = await api.BookAsync();
        await api.RunDispatcherAsync();
        var ownMessage = Assert.Single(await api.MessagesInAsync(clinic.Id, own.Appointment.Id()));
        var otherMessage = Assert.Single(await api.MessagesAsync(other.Appointment.Id()), entry => entry.Channel == MessageChannels.WhatsApp);
        Assert.Equal(MessageStatuses.Enviada, ownMessage.Status);
        Assert.Equal(MessageStatuses.Enviada, otherMessage.Status);

        var body = WhatsAppKit.Webhook([
            WhatsAppKit.Status(ownMessage.ProviderMessageId!, "delivered"),
            WhatsAppKit.Status(otherMessage.ProviderMessageId!, "delivered"),
        ]);
        // Con la firma de otra clínica (o la del servidor): 401.
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.PostWebhookAsync(body, ApiFactory.WhatsAppAppSecret, key)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.PostWebhookAsync(body, secret, "no-existe")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await api.PostWebhookAsync(body, secret, key)).StatusCode);
        Assert.Equal(MessageStatuses.Entregada, (await api.MessagesInAsync(clinic.Id, own.Appointment.Id())).Single().Status);
        Assert.Equal(MessageStatuses.Enviada, (await api.MessageAsync(otherMessage.Id)).Status);
        Assert.NotNull((await clinic.Admin.GetJson("/api/messaging/settings"))!["whatsApp"]!["lastWebhookAt"]?.GetValue<DateTime?>());
    }

    [Fact]
    public async Task Sin_whatsapp_el_aviso_sale_por_correo_y_sin_ningun_canal_no_se_registra()
    {
        var clinic = await api.NewMessagingClinicAsync();
        var booking = await clinic.Admin.BookInAsync();
        Assert.Equal(MessageChannels.Email, Assert.Single(await api.MessagesInAsync(clinic.Id, booking.Appointment.Id())).Channel);

        await clinic.Admin.PutJson("/api/messaging/settings/email", new { mode = "apagado", smtpPort = 587 }, HttpStatusCode.OK);
        var silent = await clinic.Admin.BookInAsync(daysAhead: 21);
        Assert.Empty(await api.MessagesInAsync(clinic.Id, silent.Appointment.Id()));
        var status = await clinic.Admin.GetJson("/api/messaging/status");
        Assert.False(status!["email"]!["enabled"]!.GetValue<bool>());
        Assert.False(status["whatsApp"]!["enabled"]!.GetValue<bool>());
    }

    [Fact]
    public async Task El_correo_sale_con_el_de_la_plataforma_o_el_smtp_de_la_clinica_y_al_personal_siempre_con_la_plataforma()
    {
        var clinic = await api.NewMessagingClinicAsync();
        await clinic.Admin.PutJson("/api/messaging/settings/email",
            new { mode = "plataforma", smtpPort = 587, fromName = "Clínica Norte", replyTo = "recepcion@norte.ec" }, HttpStatusCode.OK);
        var platform = await clinic.Admin.BookInAsync();
        await api.RunDispatcherAsync();
        var platformContext = api.Messages.Contexts[(await api.MessagesInAsync(clinic.Id, platform.Appointment.Id())).Single().Id];
        Assert.Equal("Clínica Norte", platformContext.Email!.FromName);
        Assert.Equal("recepcion@norte.ec", platformContext.Email.ReplyTo);

        await clinic.Admin.PutJson("/api/messaging/settings/email", new
        {
            mode = "smtp", smtpHost = "smtp.norte.ec", smtpPort = 465, smtpUsername = "citas", smtpPassword = "clave-norte",
            fromAddress = "citas@norte.ec", fromName = "", replyTo = "",
        }, HttpStatusCode.OK);
        var own = await clinic.Admin.BookInAsync(daysAhead: 22);
        // Una cuenta nueva con su invitación por correo: un correo al personal (D4).
        var invitation = await clinic.Admin.PostJson("/api/users", new
        {
            name = $"Persona Correo {TestData.Next()}", email = $"correo{TestData.Next()}@clinica.com", role = "recepcion", professionalId = (Guid?)null,
        }, HttpStatusCode.Created);
        var link = await clinic.Admin.PostJson($"/api/users/{invitation!["user"].Id()}/password-link", new { sendEmail = true }, HttpStatusCode.OK);
        Assert.True(link!["emailQueued"]!.GetValue<bool>());
        await api.RunDispatcherAsync();

        var smtp = api.Messages.Contexts[(await api.MessagesInAsync(clinic.Id, own.Appointment.Id())).Single().Id].Email!;
        Assert.Equal(("smtp.norte.ec", 465, "citas@norte.ec", "clave-norte"), (smtp.Host, smtp.Port, smtp.FromAddress, smtp.Password));
        var staff = api.Messages.Sent.Last(message => message.Recipient == invitation["user"].Str("email"));
        Assert.NotEqual("smtp.norte.ec", api.Messages.Contexts[staff.Id].Email!.Host);
        Assert.Null(api.Messages.Contexts[staff.Id].Email!.ReplyTo);
    }

    [Fact]
    public async Task La_sincronizacion_de_plantillas_consulta_solo_la_cuenta_de_la_clinica()
    {
        var clinic = await api.NewMessagingClinicAsync();
        var (phone, waba, token, secret) = ClinicMessagingKit.NewAccount();
        await clinic.Admin.SaveWhatsAppAsync(phone, waba, token, secret);
        var before = api.Meta.Requests.Count;

        await clinic.Admin.PostJson("/api/messaging/templates/whatsapp/sync", null, HttpStatusCode.OK);

        var queries = api.Meta.Requests.Skip(before).Where(entry => entry.Path.EndsWith("/message_templates")).ToList();
        Assert.NotEmpty(queries);
        Assert.All(queries, entry => Assert.Equal($"/v23.0/{waba}/message_templates", entry.Path));
        Assert.All(queries, entry => Assert.Equal($"Bearer {token}", entry.Authorization));

        // Sin WhatsApp, no hay nada que sincronizar.
        var empty = await api.NewMessagingClinicAsync();
        await empty.Admin.PostJson("/api/messaging/templates/whatsapp/sync", null, HttpStatusCode.Conflict);
    }
}
