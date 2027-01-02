using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// MSG-03: el canal de WhatsApp contra una API de Meta en memoria (<see cref="FakeMetaHandler"/>): envío, errores,
/// webhook, plantillas, estado, prueba, consentimiento y resumen. La contingencia está en <see cref="ContingencyTests"/>.
/// </summary>
[Collection(ApiCollection.Name)]
public class WhatsAppTests(ApiFactory api)
{
    // ───────────── Envío ─────────────

    [Fact]
    public async Task El_aviso_sale_por_whatsapp_con_la_plantilla_y_los_parametros_en_orden()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync();
        var phone = WhatsAppKit.International(booking.Phone);

        var message = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
        Assert.Equal(MessageChannels.WhatsApp, message.Channel);
        Assert.Equal(phone, message.Recipient);
        Assert.Equal(ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionWhatsApp), message.TemplateId);
        Assert.Equal("clinicapp_confirmacion_cita", message.ProviderTemplateName);
        Assert.Equal("es", message.ProviderTemplateLanguage);
        Assert.Null(message.ContingencyRuleId);
        var parameters = message.Parameters!;
        Assert.Equal(5, parameters.Count);
        Assert.Equal($"Lucía {booking.Patient.Str("lastName")}", parameters[0]);
        Assert.Equal("9:00 am", parameters[3]);
        Assert.DoesNotContain("{{", message.Message);
        Assert.StartsWith($"Hola {parameters[0]}, tu cita en {parameters[1]} quedó agendada para el {parameters[2]} a las 9:00 am", message.Message);

        await api.RunDispatcherAsync();

        var sent = await api.MessageAsync(message.Id);
        Assert.Equal(MessageStatuses.Enviada, sent.Status);
        Assert.StartsWith("wamid.fake-", sent.ProviderMessageId);
        var request = Assert.Single(api.Meta.Requests, entry => entry.Body?["to"]?.GetValue<string>() == phone.TrimStart('+'));
        Assert.Equal("/v23.0/111/messages", request.Path);
        Assert.Equal("Bearer test-token", request.Authorization);
        Assert.Equal("template", request.Body!.Str("type"));
        Assert.Equal("clinicapp_confirmacion_cita", request.Body!["template"].Str("name"));
        Assert.Equal("es", request.Body!["template"]!["language"].Str("code"));
        Assert.Equal(parameters, request.Body!["template"]!["components"]![0]!["parameters"]!.AsArray().Select(entry => entry.Str("text")));
    }

    [Theory]
    [InlineData(500, 1, "Error interno")]
    [InlineData(429, 130429, "Rate limit hit")]
    [InlineData(401, 190, "Error validating access token")]
    public async Task Un_error_temporal_o_el_token_vencido_se_reintentan(int status, int code, string text)
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync(withEmail: false);
        api.Meta.FailFor(WhatsAppKit.International(booking.Phone), () => FakeMetaHandler.Error((HttpStatusCode)status, code, text));
        try
        {
            var id = Assert.Single(await api.MessagesAsync(booking.Appointment.Id())).Id;
            await api.RunDispatcherAsync();

            var retried = await api.MessageAsync(id);
            Assert.Equal(MessageStatuses.Pendiente, retried.Status);
            Assert.Equal(1, retried.Attempts);
            Assert.Equal(code.ToString(), retried.ErrorCode);
            Assert.Contains(text, retried.Error);
            Assert.True(retried.NextAttemptAt > DateTime.UtcNow.AddSeconds(30));
        }
        finally
        {
            api.Meta.Recover(WhatsAppKit.International(booking.Phone));
        }
    }

    [Fact]
    public async Task Sin_respuesta_de_meta_se_reintenta()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync(withEmail: false);
        api.Meta.FailFor(WhatsAppKit.International(booking.Phone), () => throw new TaskCanceledException("timeout"));
        try
        {
            var id = Assert.Single(await api.MessagesAsync(booking.Appointment.Id())).Id;
            await api.RunDispatcherAsync();

            var retried = await api.MessageAsync(id);
            Assert.Equal(MessageStatuses.Pendiente, retried.Status);
            Assert.Equal("timeout", retried.ErrorCode);
        }
        finally
        {
            api.Meta.Recover(WhatsAppKit.International(booking.Phone));
        }
    }

    [Fact]
    public async Task Un_error_de_plantilla_queda_fallido_al_primer_intento_con_su_codigo()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var booking = await api.BookAsync(withEmail: false);
        api.Meta.FailFor(WhatsAppKit.International(booking.Phone),
            () => FakeMetaHandler.Error(HttpStatusCode.BadRequest, 132000, "Number of parameters does not match the expected number of params"));
        try
        {
            var id = Assert.Single(await api.MessagesAsync(booking.Appointment.Id())).Id;
            await api.RunDispatcherAsync();

            var failed = await api.MessageAsync(id);
            Assert.Equal(MessageStatuses.Fallida, failed.Status);
            Assert.Equal(1, failed.Attempts);
            Assert.Equal("132000", failed.ErrorCode);
            Assert.Contains("Number of parameters", failed.Error);
            Assert.Single(await api.MessagesAsync(booking.Appointment.Id())); // sin correo, no hay copia
        }
        finally
        {
            api.Meta.Recover(WhatsAppKit.International(booking.Phone));
        }
    }

    // ───────────── Webhook ─────────────

    [Fact]
    public async Task La_verificacion_del_webhook_responde_el_challenge_solo_con_el_token()
    {
        var anonymous = api.Anonymous();
        var ok = await anonymous.GetAsync($"/api/messaging/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token={ApiFactory.WhatsAppVerifyToken}&hub.challenge=12345");
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("12345", await ok.Content.ReadAsStringAsync());

        var wrong = await anonymous.GetAsync("/api/messaging/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token=otro&hub.challenge=12345");
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
    }

    private async Task<OutboundMessage> SentWhatsAppAsync()
    {
        var booking = await api.BookAsync(withEmail: false);
        var message = Assert.Single(await api.MessagesAsync(booking.Appointment.Id()));
        await api.RunDispatcherAsync();
        return await api.MessageAsync(message.Id);
    }

    [Fact]
    public async Task El_webhook_avanza_a_entregado_y_leido_sin_retroceder()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var sent = await SentWhatsAppAsync();
        var wamid = sent.ProviderMessageId!;
        var at = DateTimeOffset.UtcNow.AddMinutes(-2);

        var delivered = await api.PostWebhookAsync(WhatsAppKit.Webhook([WhatsAppKit.Status(wamid, "delivered", at)]));
        Assert.Equal(HttpStatusCode.OK, delivered.StatusCode);
        var afterDelivered = await api.MessageAsync(sent.Id);
        Assert.Equal(MessageStatuses.Entregada, afterDelivered.Status);
        Assert.Equal(at.ToUnixTimeSeconds(), new DateTimeOffset(afterDelivered.DeliveredAt!.Value).ToUnixTimeSeconds());

        await api.PostWebhookAsync(WhatsAppKit.Webhook([WhatsAppKit.Status(wamid, "read", at.AddMinutes(1))], incoming: 1));
        Assert.Equal(MessageStatuses.Leida, (await api.MessageAsync(sent.Id)).Status);

        // Un "delivered" que llega tarde no lo devuelve a entregado.
        await api.PostWebhookAsync(WhatsAppKit.Webhook([WhatsAppKit.Status(wamid, "delivered", at.AddMinutes(2))]));
        var final = await api.MessageAsync(sent.Id);
        Assert.Equal(MessageStatuses.Leida, final.Status);
        Assert.NotNull(final.ReadAt);

        // En el historial: entregado y leído.
        var admin = await api.As("admin");
        var row = (await admin.GetJson($"/api/messaging/messages?appointmentId={sent.AppointmentId}"))!.AsArray().Single()!;
        Assert.Equal("leida", row.Str("status"));
        Assert.False(string.IsNullOrEmpty(row.Str("deliveredAt")));
        Assert.False(string.IsNullOrEmpty(row.Str("readAt")));
    }

    [Fact]
    public async Task Una_firma_invalida_responde_401_y_no_cambia_nada()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var sent = await SentWhatsAppAsync();

        var response = await api.PostWebhookAsync(WhatsAppKit.Webhook([WhatsAppKit.Status(sent.ProviderMessageId!, "read")]), secret: "otro-secreto");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(MessageStatuses.Enviada, (await api.MessageAsync(sent.Id)).Status);
    }

    [Fact]
    public async Task Un_id_desconocido_responde_200_sin_cambios()
    {
        var response = await api.PostWebhookAsync(WhatsAppKit.Webhook([WhatsAppKit.Status("wamid.no-existe", "delivered")]));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var notJson = await api.PostWebhookAsync(JsonValue.Create("no es un objeto")!);
        Assert.Equal(HttpStatusCode.OK, notJson.StatusCode);
    }

    // ───────────── Plantillas ─────────────

    private const string Templates = "/api/messaging/templates";

    private static JsonNode TemplateOf(JsonNode catalog, Guid id) =>
        catalog["templates"]!.AsArray().Single(template => template.Str("id") == id.ToString())!;

    [Fact]
    public async Task Las_4_plantillas_de_whatsapp_salen_aunque_esten_inactivas()
    {
        var catalog = await (await api.As("recepcion")).GetJson(Templates);

        var whatsApp = catalog!["templates"]!.AsArray().Where(template => template.Str("channel") == "whatsapp").ToList();
        Assert.Equal(MessageTypes.Patient, whatsApp.Select(template => template.Str("type")));
        var reminder = TemplateOf(catalog, ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioWhatsApp));
        Assert.False(reminder["active"]!.GetValue<bool>());
        Assert.Equal("clinicapp_recordatorio_cita", reminder["provider"].Str("templateName"));
        Assert.Equal("sin_configurar", reminder["provider"].Str("status"));
        Assert.Equal([1, 2, 3, 4, 5], reminder["variables"]!.AsArray().Select(variable => variable!["position"]!.GetValue<int>()));
        Assert.Null(TemplateOf(catalog, ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioEmail))["provider"]);
    }

    [Fact]
    public async Task Guardar_una_de_whatsapp_valida_el_nombre_las_variables_y_no_activa_sin_aprobar()
    {
        var admin = await api.As("admin");
        var url = $"{Templates}/{ApiFactory.TemplateId(MessageTemplateSeed.CancelacionWhatsApp)}";
        var variables = new[] { "[nombre del cliente]", "[fecha de la cita]", "[hora de la cita]", "[profesional]", "[nombre de la clínica]" };

        var badName = await admin.PutJson(url, new { templateName = "Cancelación Cita", language = "es", variables, active = false }, HttpStatusCode.BadRequest);
        Assert.True(badName.HasError("templateName"));
        var badVariable = await admin.PutJson(url, new { templateName = "clinicapp_cancelacion_cita", language = "es", variables = new[] { "[enlace]" }, active = false }, HttpStatusCode.BadRequest);
        Assert.Equal("La variable [enlace] no se puede usar en esta plantilla.", badVariable!["errors"]!["variables"]![0]!.GetValue<string>());

        var notApproved = await admin.PutJson(url, new { templateName = "clinicapp_cancelacion_cita", language = "es", variables, active = true }, HttpStatusCode.Conflict);
        Assert.Equal("Solo se puede activar una plantilla aprobada por Meta.", notApproved.Str("title"));

        var saved = await admin.PutJson(url, new { templateName = "clinicapp_cancelacion_cita", language = "es", variables = variables.Append("{consultorio}"), active = false }, HttpStatusCode.OK);
        Assert.Equal("[consultorio]", saved!["variables"]![5].Str("token"));
        await admin.PutJson(url, new { templateName = "clinicapp_cancelacion_cita", language = "es", variables, active = false }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Sincronizar_trae_el_estado_y_el_texto_de_meta()
    {
        var admin = await api.As("admin");
        api.Meta.Templates["clinicapp_recordatorio_cita"] = FakeMetaHandler.Template("clinicapp_recordatorio_cita", "APPROVED",
            "Hola {{1}}, recuerda tu cita en {{2}} el {{3}} a las {{4}} con {{5}}.");
        api.Meta.Templates["clinicapp_confirmacion_cita"] = FakeMetaHandler.Template("clinicapp_confirmacion_cita", "REJECTED", "Hola {{1}}", "INVALID_FORMAT");
        api.Meta.Templates["clinicapp_reprogramacion_cita"] = FakeMetaHandler.Template("clinicapp_reprogramacion_cita", "APPROVED", "Hola {{1}}, cambió a {{2}} {{3}}.");
        await using var restore = await api.SnapshotWhatsAppAsync();
        try
        {
            var catalog = await admin.PostJson($"{Templates}/whatsapp/sync", null, HttpStatusCode.OK);

            var reminder = TemplateOf(catalog!, ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioWhatsApp));
            Assert.Equal("aprobada", reminder["provider"].Str("status"));
            Assert.StartsWith("Hola {{1}}, recuerda tu cita", reminder.Str("body"));
            Assert.False(string.IsNullOrEmpty(reminder["provider"].Str("syncedAt")));

            var confirmation = TemplateOf(catalog!, ApiFactory.TemplateId(MessageTemplateSeed.ConfirmacionWhatsApp));
            Assert.Equal("rechazada", confirmation["provider"].Str("status"));
            Assert.Equal("INVALID_FORMAT", confirmation["provider"].Str("statusReason"));
            Assert.False(confirmation["active"]!.GetValue<bool>());

            var reschedule = TemplateOf(catalog!, ApiFactory.TemplateId(MessageTemplateSeed.ReprogramacionWhatsApp));
            Assert.Equal("no_coincide", reschedule["provider"].Str("status"));
            Assert.Contains("3 variable(s)", reschedule["provider"].Str("statusReason"));

            Assert.Equal("sin_configurar", TemplateOf(catalog!, ApiFactory.TemplateId(MessageTemplateSeed.CancelacionWhatsApp))["provider"].Str("status"));

            // La rechazada sale en las alertas (módulo mensajería).
            var alerts = await admin.GetJson("/api/alerts");
            var problem = Assert.Single(alerts!["templateProblems"]!.AsArray());
            Assert.Equal("rechazada", problem.Str("status"));
            Assert.Empty((await (await api.As("medico")).GetJson("/api/alerts"))!["templateProblems"]!.AsArray());

            // Una aprobada se puede activar.
            var url = $"{Templates}/{ApiFactory.TemplateId(MessageTemplateSeed.RecordatorioWhatsApp)}";
            var activated = await admin.PutJson(url, new
            {
                templateName = "clinicapp_recordatorio_cita", language = "es", active = true,
                variables = reminder["variables"]!.AsArray().Select(variable => variable.Str("token")),
            }, HttpStatusCode.OK);
            Assert.True(activated!["active"]!.GetValue<bool>());

            await (await api.As("recepcion")).PostJson($"{Templates}/whatsapp/sync", null, HttpStatusCode.Forbidden);
        }
        finally
        {
            api.Meta.Templates.Clear();
            await using var scope = api.Db();
            await scope.Context.MessageTemplates.Where(template => template.Channel == MessageChannels.WhatsApp)
                .ExecuteUpdateAsync(setters => setters.SetProperty(template => template.ProviderSyncedAt, (DateTime?)null));
        }
    }

    // ───────────── Estado y prueba ─────────────

    [Fact]
    public async Task El_estado_muestra_el_numero_y_el_ultimo_evento_del_webhook()
    {
        await api.PostWebhookAsync(WhatsAppKit.Webhook([]));

        var status = await (await api.As("recepcion")).GetJson("/api/messaging/status");

        var whatsApp = status!["whatsApp"]!;
        Assert.True(whatsApp["enabled"]!.GetValue<bool>());
        Assert.Equal("cloud", whatsApp.Str("provider"));
        Assert.Equal("+593 99 000 0000", whatsApp.Str("displayPhoneNumber"));
        Assert.Equal("Clínica de prueba", whatsApp.Str("verifiedName"));
        Assert.Equal("GREEN", whatsApp.Str("qualityRating"));
        Assert.False(string.IsNullOrEmpty(whatsApp.Str("lastWebhookAt")));
        Assert.DoesNotContain("test-token", status.ToJsonString());
        Assert.DoesNotContain(ApiFactory.WhatsAppAppSecret, status.ToJsonString());
    }

    [Fact]
    public async Task La_prueba_por_whatsapp_envia_el_recordatorio_aprobado_con_valores_de_ejemplo()
    {
        var admin = await api.As("admin");
        var to = WhatsAppKit.NewMobile();

        var notApproved = await admin.PostJson("/api/messaging/test", new { channel = "whatsapp", to }, HttpStatusCode.Conflict);
        Assert.True(notApproved.HasError("channel"));
        var invalid = await admin.PostJson("/api/messaging/test", new { channel = "whatsapp", to = "022345678" }, HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("to"));

        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Recordatorio);
        var ok = await admin.PostJson("/api/messaging/test", new { channel = "whatsapp", to }, HttpStatusCode.OK);

        Assert.StartsWith("wamid.fake-", ok.Str("providerMessageId"));
        var sent = Assert.Single(api.Meta.SentTo(WhatsAppKit.International(to)));
        Assert.Equal("clinicapp_recordatorio_cita", sent["template"].Str("name"));
        Assert.Equal("María González", sent["template"]!["components"]![0]!["parameters"]![0].Str("text"));
        await using var scope = api.Db();
        Assert.False(await scope.Context.OutboundMessages.AnyAsync(message => message.Recipient == WhatsAppKit.International(to))); // no pasa por la cola
    }

    // ───────────── Consentimiento y resumen ─────────────

    [Fact]
    public async Task Marcar_avisos_guarda_la_fecha_del_consentimiento_y_desmarcarlos_la_borra()
    {
        var admin = await api.As("admin");
        var body = TestData.PatientBody(lastName: $"Consentimiento {TestData.Next()}");
        var created = await admin.PostJson("/api/patients", body, HttpStatusCode.Created);
        Assert.False(string.IsNullOrEmpty(created.Str("notificationsConsentAt")));

        body["notificationsEnabled"] = false;
        var off = await admin.PutJson($"/api/patients/{created.Id()}", body, HttpStatusCode.OK);
        Assert.Null(off!["notificationsConsentAt"]?.GetValue<DateTime?>());

        body["notificationsEnabled"] = true;
        var on = await admin.PutJson($"/api/patients/{created.Id()}", body, HttpStatusCode.OK);
        Assert.NotNull(on!["notificationsConsentAt"]?.GetValue<DateTime?>());
    }

    [Fact]
    public async Task El_resumen_cuenta_por_canal_y_entre_dos_fechas()
    {
        await using var approved = await api.ApproveWhatsAppAsync(MessageTypes.Confirmacion);
        var sent = await SentWhatsAppAsync();
        await api.PostWebhookAsync(WhatsAppKit.Webhook([WhatsAppKit.Status(sent.ProviderMessageId!, "read")]));
        var admin = await api.As("admin");
        var today = TestData.TodayInClinic().Iso();

        var summary = await admin.GetJson($"/api/messaging/messages/summary?dateFrom={today}&dateTo={today}");

        Assert.True(summary!["read"]!.GetValue<int>() >= 1);
        Assert.True(summary["delivered"]!.GetValue<int>() >= summary["read"]!.GetValue<int>());
        Assert.Equal(summary["total"]!.GetValue<int>(), summary["sent"]!.GetValue<int>() + summary["failed"]!.GetValue<int>());
        var whatsApp = summary["byChannel"]!.AsArray().Single(entry => entry.Str("channel") == "whatsapp")!;
        Assert.True(whatsApp["sent"]!.GetValue<int>() >= 1);
        Assert.Equal(summary["sent"]!.GetValue<int>(), summary["byChannel"]!.AsArray().Sum(entry => entry!["sent"]!.GetValue<int>()));

        var past = await admin.GetJson("/api/messaging/messages/summary?dateFrom=2020-01-01&dateTo=2020-01-31");
        Assert.Equal(0, past!["total"]!.GetValue<int>());
        Assert.Empty(past["byChannel"]!.AsArray());

        var invalid = await admin.GetJson("/api/messaging/messages/summary?dateFrom=ayer", HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("dateFrom"));
    }
}
