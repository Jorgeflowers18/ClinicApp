using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Messaging;
using ClinicApp.Api.Modules.Messaging.Channels;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>MSG-01: cola única, canal de correo, avisos de citas (con el cambio de horario) y correos del personal.</summary>
[Collection(ApiCollection.Name)]
public class MessagingTests(ApiFactory api)
{
    private MessageDispatcher Dispatcher => api.Services.GetRequiredService<MessageDispatcher>();

    private Task RunAsync() => Dispatcher.RunOnceAsync(CancellationToken.None);

    private sealed record Booking(HttpClient Admin, JsonNode Patient, JsonNode Appointment, Guid ProfessionalId, string Email);

    /// <summary>Paciente nuevo con correo (salvo <paramref name="withEmail"/> = false) y una cita.</summary>
    private async Task<Booking> BookAsync(
        bool withEmail = true, bool notificationsEnabled = true, int daysAhead = 20, string start = "09:00", string end = "09:30", DateOnly? date = null)
    {
        var admin = await api.As("admin");
        var email = $"paciente{TestData.Next()}@correo.com";
        var body = TestData.PatientBody(firstName: "Rosa", lastName: $"Mena {TestData.Next()}");
        body["email"] = withEmail ? email : "";
        body["notificationsEnabled"] = notificationsEnabled;
        var patient = await admin.PostJson("/api/patients", body, HttpStatusCode.Created);
        var professional = await admin.ProfessionalIdAsync();

        var appointment = await admin.PostJson("/api/appointments", AppointmentBody(
            patient!, professional, date ?? TestData.TodayInClinic().AddDays(daysAhead), start, end), HttpStatusCode.Created);
        return new Booking(admin, patient!, appointment!, professional, email);
    }

    private static object AppointmentBody(JsonNode patient, Guid professional, DateOnly date, string start, string end, string roomId = "", string notes = "") => new
    {
        patientId = patient.Str("id"), professionalId = professional.ToString(), treatmentId = "", roomId,
        date = date.Iso(), startTime = start, endTime = end, notes,
    };

    /// <summary>Una hora en punto que empieza dentro de <paramref name="hoursAhead"/> horas (y antes de medianoche).</summary>
    private (DateOnly Date, string Start, string End) Soon(int hoursAhead)
    {
        var clock = api.Clock;
        var local = clock.LocalNow.AddHours(hoursAhead);
        if (local.Hour == 23) local = local.AddHours(-1);
        return (DateOnly.FromDateTime(local), $"{local.Hour:D2}:00", $"{local.Hour:D2}:30");
    }

    private async Task<List<OutboundMessage>> MessagesAsync(Guid appointmentId)
    {
        await using var scope = api.Db();
        return await scope.Context.OutboundMessages.AsNoTracking()
            .Where(message => message.AppointmentId == appointmentId).OrderBy(message => message.CreatedAt).ToListAsync();
    }

    private async Task<OutboundMessage> MessageAsync(Guid id)
    {
        await using var scope = api.Db();
        return await scope.Context.OutboundMessages.AsNoTracking().SingleAsync(message => message.Id == id);
    }

    /// <summary>Adelanta el próximo intento, para no esperar el minuto del reintento.</summary>
    private async Task MakeDueAsync(Guid id)
    {
        await using var scope = api.Db();
        await scope.Context.OutboundMessages.Where(message => message.Id == id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.NextAttemptAt, DateTime.UtcNow.AddSeconds(-1)));
    }

    // ───────────── Cola y envío ─────────────

    [Fact]
    public async Task Crear_una_cita_encola_la_confirmacion_por_correo_y_luego_se_envia()
    {
        var booking = await BookAsync();

        var pending = Assert.Single(await MessagesAsync(booking.Appointment.Id()));
        Assert.Equal(MessageTypes.Confirmacion, pending.Type);
        Assert.Equal(MessageStatuses.Pendiente, pending.Status);
        Assert.Equal(MessageChannels.Email, pending.Channel);
        Assert.Equal(booking.Email, pending.Recipient);
        Assert.Contains(booking.Patient.Str("lastName"), pending.Message);
        Assert.Contains("9:00 am", pending.Message);
        Assert.DoesNotContain("[", pending.Message);
        Assert.False(string.IsNullOrEmpty(pending.Subject));
        Assert.Equal(booking.Appointment!["start"]!.GetValue<DateTime>().ToUniversalTime(), pending.AppointmentStart);

        // Pendiente: todavía no aparece en la API.
        Assert.Empty((await booking.Admin.GetJson($"/api/messaging/messages?appointmentId={booking.Appointment.Id()}"))!.AsArray());

        await RunAsync();

        var sent = Assert.Single((await (await api.As("medico")).GetJson($"/api/messaging/messages?appointmentId={booking.Appointment.Id()}"))!.AsArray());
        Assert.Equal("enviada", sent.Str("status"));
        Assert.Equal("confirmacion_cita", sent.Str("type"));
        Assert.Equal("email", sent.Str("channel"));
        Assert.Equal(1, api.Messages.SentCount(pending.Id));
        var stored = await MessageAsync(pending.Id);
        Assert.Equal($"fake-{pending.Id:N}", stored.ProviderMessageId);
        Assert.Equal(1, stored.Attempts);
    }

    [Fact]
    public async Task Sin_correo_o_sin_avisos_no_se_registra_nada()
    {
        // Solo celular y la plantilla de WhatsApp sin aprobar: la regla manda el aviso por correo, y no tiene.
        var phoneOnly = await BookAsync(withEmail: false);
        var disabled = await BookAsync(notificationsEnabled: false);

        Assert.Empty(await MessagesAsync(phoneOnly.Appointment.Id()));
        Assert.Empty(await MessagesAsync(disabled.Appointment.Id()));
    }

    [Fact]
    public async Task Un_error_reintentable_se_reintenta_a_1_y_5_minutos_y_al_tercero_queda_fallido()
    {
        var booking = await BookAsync();
        var id = Assert.Single(await MessagesAsync(booking.Appointment.Id())).Id;
        api.Messages.FailFor(booking.Email, new InvalidOperationException("Proveedor caído"));
        try
        {
            var before = DateTime.UtcNow;
            await RunAsync();
            var first = await MessageAsync(id);
            Assert.Equal(MessageStatuses.Pendiente, first.Status);
            Assert.Equal(1, first.Attempts);
            Assert.InRange(first.NextAttemptAt, before.AddSeconds(55), DateTime.UtcNow.AddMinutes(1).AddSeconds(5));

            // Antes del minuto no se vuelve a intentar.
            await RunAsync();
            Assert.Equal(1, (await MessageAsync(id)).Attempts);

            await MakeDueAsync(id);
            await RunAsync();
            var second = await MessageAsync(id);
            Assert.Equal(2, second.Attempts);
            Assert.InRange(second.NextAttemptAt, DateTime.UtcNow.AddMinutes(4), DateTime.UtcNow.AddMinutes(5).AddSeconds(5));

            await MakeDueAsync(id);
            await RunAsync();
            var failed = await MessageAsync(id);
            Assert.Equal(MessageStatuses.Fallida, failed.Status);
            Assert.Equal(3, failed.Attempts);
            Assert.Equal("Proveedor caído", failed.Error);
            Assert.NotNull(failed.SentAt);
            Assert.Contains(booking.Patient.Str("lastName"), failed.Message); // el contenido se conserva
        }
        finally
        {
            api.Messages.Recover(booking.Email);
        }
    }

    [Fact]
    public async Task Un_error_definitivo_queda_fallido_al_primer_intento_con_su_codigo()
    {
        var booking = await BookAsync();
        api.Messages.FailFor(booking.Email, new ChannelException("Buzón inexistente", retryable: false, "550"));
        try
        {
            await RunAsync();

            var failed = Assert.Single(await MessagesAsync(booking.Appointment.Id()));
            Assert.Equal(MessageStatuses.Fallida, failed.Status);
            Assert.Equal(1, failed.Attempts);
            Assert.Equal("550", failed.ErrorCode);
            Assert.Equal("Buzón inexistente", failed.Error);
        }
        finally
        {
            api.Messages.Recover(booking.Email);
        }
    }

    [Fact]
    public async Task Dos_despachadores_a_la_vez_no_envian_dos_veces_el_mismo_mensaje()
    {
        var bookings = new List<Booking>();
        for (var index = 0; index < 4; index++) bookings.Add(await BookAsync());
        var ids = new List<Guid>();
        foreach (var booking in bookings) ids.Add(Assert.Single(await MessagesAsync(booking.Appointment.Id())).Id);

        MessageDispatcher Other() => new(
            api.Services.GetRequiredService<IServiceScopeFactory>(), [api.Messages], api.Services.GetRequiredService<MessagingSettings>(),
            api.Services.GetRequiredService<TimeProvider>(), NullLogger<MessageDispatcher>.Instance);

        await Task.WhenAll(Other().RunOnceAsync(CancellationToken.None), Other().RunOnceAsync(CancellationToken.None));

        Assert.All(ids, id => Assert.Equal(1, api.Messages.SentCount(id)));
    }

    // ───────────── Recordatorios (C8) ─────────────

    [Fact]
    public async Task Una_cita_agendada_a_menos_de_24_horas_solo_recibe_la_confirmacion()
    {
        var (date, start, end) = Soon(3);
        var booking = await BookAsync(date: date, start: start, end: end);

        await RunAsync();
        await RunAsync();

        var message = Assert.Single(await MessagesAsync(booking.Appointment.Id()));
        Assert.Equal(MessageTypes.Confirmacion, message.Type);
    }

    [Fact]
    public async Task Una_cita_agendada_con_anticipacion_recibe_un_solo_recordatorio_al_entrar_en_las_24_horas()
    {
        var (date, start, end) = Soon(5);
        var booking = await BookAsync(date: date, start: start, end: end);
        // Como si se hubiera agendado hace dos días.
        await using (var scope = api.Db())
        {
            await scope.Context.OutboundMessages.Where(message => message.AppointmentId == booking.Appointment.Id())
                .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.CreatedAt, DateTime.UtcNow.AddDays(-2)));
        }

        await RunAsync();
        await RunAsync();

        var messages = await MessagesAsync(booking.Appointment.Id());
        var reminder = Assert.Single(messages, message => message.Type == MessageTypes.Recordatorio);
        Assert.Equal(MessageStatuses.Enviada, reminder.Status);
        Assert.Equal("Recordatorio de tu cita", reminder.Subject);
    }

    // ───────────── Cambio de horario (C7) y cancelación (C20) ─────────────

    [Fact]
    public async Task Cambiar_la_hora_de_una_cita_confirmada_avisa_la_hora_anterior_y_la_nueva()
    {
        var booking = await BookAsync(daysAhead: 15);
        await RunAsync(); // la confirmación sale

        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}",
            AppointmentBody(booking.Patient, booking.ProfessionalId, TestData.TodayInClinic().AddDays(16), "11:30", "12:00"), HttpStatusCode.OK);

        var notice = Assert.Single(await MessagesAsync(booking.Appointment.Id()), message => message.Type == MessageTypes.Reprogramacion);
        Assert.Equal(MessageStatuses.Pendiente, notice.Status);
        Assert.Equal("Tu cita cambió de horario", notice.Subject);
        Assert.Contains("Antes: ", notice.Message);
        Assert.Contains("a las 9:00 am", notice.Message);
        Assert.Contains("a las 11:30 am", notice.Message);
        Assert.Contains(TemplateRenderer.FormatDate(TestData.TodayInClinic().AddDays(16).ToDateTime(TimeOnly.MinValue)), notice.Message);
    }

    [Fact]
    public async Task Cambiar_el_profesional_avisa_y_cambiar_el_consultorio_o_las_notas_no()
    {
        var booking = await BookAsync(daysAhead: 15);
        await RunAsync();
        var date = TestData.TodayInClinic().AddDays(15);

        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}",
            AppointmentBody(booking.Patient, booking.ProfessionalId, date, "09:00", "09:30", roomId: (await booking.Admin.RoomIdAsync()).ToString(), notes: "Traer radiografía"),
            HttpStatusCode.OK);
        Assert.Single(await MessagesAsync(booking.Appointment.Id()));

        var other = await booking.Admin.ProfessionalIdAsync();
        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}",
            AppointmentBody(booking.Patient, other, date, "09:00", "09:30"), HttpStatusCode.OK);
        Assert.Single(await MessagesAsync(booking.Appointment.Id()), message => message.Type == MessageTypes.Reprogramacion);
    }

    [Fact]
    public async Task Reprogramar_antes_de_que_salga_la_confirmacion_la_descarta_y_envia_una_nueva()
    {
        var booking = await BookAsync(daysAhead: 15);

        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}",
            AppointmentBody(booking.Patient, booking.ProfessionalId, TestData.TodayInClinic().AddDays(15), "10:00", "10:30"), HttpStatusCode.OK);
        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}",
            AppointmentBody(booking.Patient, booking.ProfessionalId, TestData.TodayInClinic().AddDays(15), "10:30", "11:00"), HttpStatusCode.OK);

        var messages = await MessagesAsync(booking.Appointment.Id());
        Assert.Equal(3, messages.Count);
        Assert.All(messages, message => Assert.Equal(MessageTypes.Confirmacion, message.Type));
        var discarded = messages.Where(message => message.Status == MessageStatuses.Descartada).ToList();
        Assert.Equal(2, discarded.Count);
        Assert.All(discarded, message => Assert.Equal(AppointmentMessages.RescheduledReason, message.Error));
        Assert.All(discarded, message => Assert.False(string.IsNullOrEmpty(message.Message))); // nada se borra
        var current = Assert.Single(messages, message => message.Status == MessageStatuses.Pendiente);
        Assert.Contains("10:30 am", current.Message);

        await RunAsync();
        Assert.Equal(0, api.Messages.SentCount(discarded[0].Id));
        Assert.Equal(1, api.Messages.SentCount(current.Id));
    }

    [Fact]
    public async Task Dos_cambios_seguidos_dejan_un_solo_aviso_con_la_hora_que_el_paciente_conocia()
    {
        var booking = await BookAsync(daysAhead: 15);
        await RunAsync();
        var date = TestData.TodayInClinic().AddDays(15);

        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}", AppointmentBody(booking.Patient, booking.ProfessionalId, date, "10:00", "10:30"), HttpStatusCode.OK);
        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}", AppointmentBody(booking.Patient, booking.ProfessionalId, date, "14:00", "14:30"), HttpStatusCode.OK);

        var notices = (await MessagesAsync(booking.Appointment.Id())).Where(message => message.Type == MessageTypes.Reprogramacion).ToList();
        Assert.Equal(2, notices.Count);
        var pending = Assert.Single(notices, message => message.Status == MessageStatuses.Pendiente);
        Assert.Contains("a las 9:00 am", pending.Message); // la que conocía, no la intermedia
        Assert.Contains("a las 2:00 pm", pending.Message);
        Assert.DoesNotContain("10:00 am", pending.Message);
        Assert.Single(notices, message => message.Status == MessageStatuses.Descartada);

        // Volver a la hora que conocía: el aviso pendiente se descarta y no sale otro.
        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}", AppointmentBody(booking.Patient, booking.ProfessionalId, date, "09:00", "09:30"), HttpStatusCode.OK);
        Assert.DoesNotContain(await MessagesAsync(booking.Appointment.Id()), message => message.Status == MessageStatuses.Pendiente);
    }

    [Fact]
    public async Task Reprogramar_a_menos_de_24_horas_no_crea_recordatorio()
    {
        var booking = await BookAsync(daysAhead: 15);
        await RunAsync();
        var (date, start, end) = Soon(4);

        await booking.Admin.PutJson($"/api/appointments/{booking.Appointment.Id()}", AppointmentBody(booking.Patient, booking.ProfessionalId, date, start, end), HttpStatusCode.OK);
        await RunAsync();

        var messages = await MessagesAsync(booking.Appointment.Id());
        Assert.DoesNotContain(messages, message => message.Type == MessageTypes.Recordatorio);
        Assert.Equal(MessageStatuses.Enviada, Assert.Single(messages, message => message.Type == MessageTypes.Reprogramacion).Status);
    }

    [Fact]
    public async Task Cancelar_descarta_la_confirmacion_pendiente_sin_borrarla_y_avisa_la_cancelacion()
    {
        var booking = await BookAsync();

        await booking.Admin.PatchJson($"/api/appointments/{booking.Appointment.Id()}/status", new { status = "cancelada" }, HttpStatusCode.OK);

        var messages = await MessagesAsync(booking.Appointment.Id());
        Assert.Equal(2, messages.Count);
        var confirmation = Assert.Single(messages, message => message.Type == MessageTypes.Confirmacion);
        Assert.Equal(MessageStatuses.Descartada, confirmation.Status);
        Assert.Equal(AppointmentMessages.CancelledReason, confirmation.Error);
        Assert.Equal("Tu cita fue cancelada", Assert.Single(messages, message => message.Type == MessageTypes.Cancelacion).Subject);

        // Las descartadas solo salen si se piden.
        var admin = booking.Admin;
        var search = Uri.EscapeDataString(booking.Patient.Str("lastName"));
        Assert.Equal(0, (await admin.GetJson($"/api/messaging/messages?search={search}"))!["totalItems"]!.GetValue<int>());
        var onlyDiscarded = await admin.GetJson($"/api/messaging/messages?search={search}&status=descartada");
        Assert.Equal("descartada", Assert.Single(onlyDiscarded!["items"]!.AsArray()).Str("status"));
    }

    // ───────────── Correos del personal (C4, C11) ─────────────

    private static async Task<JsonNode> CreateUserAsync(HttpClient admin, bool sendEmail) =>
        (await admin.PostJson("/api/users", new
        {
            name = $"Persona Prueba {TestData.Next()}", email = $"persona{TestData.Next()}@clinica.com", role = "recepcion", sendEmail,
        }, HttpStatusCode.Created))!;

    private async Task<List<OutboundMessage>> StaffMessagesAsync(Guid userId)
    {
        await using var scope = api.Db();
        return await scope.Context.OutboundMessages.AsNoTracking().Where(message => message.UserId == userId).OrderBy(message => message.CreatedAt).ToListAsync();
    }

    [Fact]
    public async Task La_recuperacion_sale_por_la_cola_en_el_momento_y_guarda_el_texto_completo()
    {
        var admin = await api.As("admin");
        var user = (await CreateUserAsync(admin, sendEmail: false))["user"];
        var wakes = Dispatcher.WakeSignals;

        await api.Anonymous().PostJson("/api/auth/password-recovery", new { identifier = user.Str("email") }, HttpStatusCode.Accepted);

        Assert.True(Dispatcher.WakeSignals > wakes); // C5: no espera la vuelta de 10 s
        var message = Assert.Single(await StaffMessagesAsync(user.Id()));
        Assert.Equal(MessageTypes.RecuperacionContrasena, message.Type);
        Assert.Equal(ApiFactory.TemplateId(MessageTemplateSeed.RecuperacionEmail), message.TemplateId); // MSG-02: sale de la tabla
        Assert.Equal("Restablecer tu contraseña de ClinicApp", message.Subject);
        Assert.Equal(user.Str("email"), message.Recipient);
        Assert.Contains("/restablecer-contrasena?token=", message.Message);
        Assert.Contains("60 minutos", message.Message);
        Assert.Contains(user.Str("name"), message.Message);
        Assert.NotNull(message.ExpiresAt);
        Assert.Null(message.PatientId);

        await RunAsync();

        var sent = await MessageAsync(message.Id);
        Assert.Equal(MessageStatuses.Enviada, sent.Status);
        Assert.Equal(message.Message, sent.Message); // C4: el contenido se guarda siempre completo
        Assert.Equal(1, api.Messages.SentCount(message.Id));

        // Una cuenta inexistente responde igual y no encola nada.
        await using var scope = api.Db();
        var total = await scope.Context.OutboundMessages.CountAsync();
        await api.Anonymous().PostJson("/api/auth/password-recovery", new { identifier = $"nadie{TestData.Next()}@clinica.com" }, HttpStatusCode.Accepted);
        Assert.Equal(total, await scope.Context.OutboundMessages.CountAsync());
    }

    [Fact]
    public async Task Un_correo_con_el_enlace_vencido_no_se_envia_y_conserva_su_contenido()
    {
        var admin = await api.As("admin");
        var user = (await CreateUserAsync(admin, sendEmail: false))["user"];
        await api.Anonymous().PostJson("/api/auth/password-recovery", new { identifier = user.Str("email") }, HttpStatusCode.Accepted);
        var message = Assert.Single(await StaffMessagesAsync(user.Id()));
        await using (var scope = api.Db())
        {
            await scope.Context.OutboundMessages.Where(entry => entry.Id == message.Id)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        }

        await RunAsync();

        var expired = await MessageAsync(message.Id);
        Assert.Equal(MessageStatuses.Fallida, expired.Status);
        Assert.Equal(MessageDispatcher.ExpiredError, expired.Error);
        Assert.Equal(message.Message, expired.Message);
        Assert.Equal(0, api.Messages.SentCount(message.Id));
    }

    [Fact]
    public async Task La_invitacion_se_envia_por_correo_solo_si_se_pide()
    {
        var admin = await api.As("admin");

        var withEmail = await CreateUserAsync(admin, sendEmail: true);
        Assert.True(withEmail["passwordLink"]!["emailQueued"]!.GetValue<bool>());
        var invitation = Assert.Single(await StaffMessagesAsync(withEmail["user"].Id()));
        Assert.Equal(MessageTypes.Invitacion, invitation.Type);
        Assert.Equal(ApiFactory.TemplateId(MessageTemplateSeed.InvitacionEmail), invitation.TemplateId);
        Assert.DoesNotContain("[", invitation.Message);
        Assert.Contains(withEmail["passwordLink"].Str("url"), invitation.Message);
        Assert.Contains("72 horas", invitation.Message);

        var withoutEmail = await CreateUserAsync(admin, sendEmail: false);
        Assert.False(withoutEmail["passwordLink"]!["emailQueued"]!.GetValue<bool>());
        Assert.Empty(await StaffMessagesAsync(withoutEmail["user"].Id()));

        // Un enlace nuevo para quien todavía no eligió su contraseña: otra invitación.
        var link = await admin.PostJson($"/api/users/{withoutEmail["user"].Id()}/password-link", new { sendEmail = true }, HttpStatusCode.OK);
        Assert.True(link!["emailQueued"]!.GetValue<bool>());
        Assert.Equal(MessageTypes.Invitacion, Assert.Single(await StaffMessagesAsync(withoutEmail["user"].Id())).Type);
        Assert.False((await admin.PostJson($"/api/users/{withoutEmail["user"].Id()}/password-link", null, HttpStatusCode.OK))!["emailQueued"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Los_correos_del_personal_no_salen_en_el_historial_ni_en_el_resumen()
    {
        var admin = await api.As("admin");
        var created = await CreateUserAsync(admin, sendEmail: true);
        var staffMessage = Assert.Single(await StaffMessagesAsync(created["user"].Id()));
        await RunAsync();

        var byId = await admin.GetJson($"/api/messaging/messages?id={staffMessage.Id}");
        Assert.Equal(0, byId!["totalItems"]!.GetValue<int>());

        var summary = await admin.GetJson("/api/messaging/messages/summary");
        await using var scope = api.Db();
        var patientMessages = scope.Context.OutboundMessages.AsNoTracking().Where(message => message.PatientId != null);
        Assert.Equal(await patientMessages.CountAsync(message => MessageStatuses.Accepted.Contains(message.Status)), summary!["sent"]!.GetValue<int>());

        await admin.PostJson($"/api/messaging/messages/{staffMessage.Id}/retry", null, HttpStatusCode.NotFound);
    }

    // ───────────── Historial ─────────────

    [Fact]
    public async Task El_historial_paso_a_la_ruta_del_servicio()
    {
        var admin = await api.As("admin");
        await admin.GetJson("/api/notifications?page=1&pageSize=5", HttpStatusCode.NotFound);
        await admin.GetJson("/api/notifications/summary", HttpStatusCode.NotFound);
        await admin.GetJson("/api/notifications/template", HttpStatusCode.NotFound); // MSG-02: /api/messaging/templates
    }

    [Fact]
    public async Task Historial_paginado_con_busqueda_y_rango_de_fechas_solo_con_mensajeria()
    {
        var booking = await BookAsync();
        await RunAsync();
        var admin = booking.Admin;
        var patient = booking.Patient;
        var today = TestData.TodayInClinic().Iso();

        var byName = await admin.GetJson($"/api/messaging/messages?search={Uri.EscapeDataString(patient.Str("lastName"))}&dateFrom={today}&dateTo={today}");
        Assert.Equal(1, byName!["totalItems"]!.GetValue<int>());
        var row = byName["items"]![0]!;
        Assert.Equal($"{patient.Str("firstName")} {patient.Str("lastName")}", row.Str("patientName"));
        Assert.Contains(patient.Str("lastName"), row.Str("message"));
        Assert.Null(row["recipient"]); // el teléfono o correo no se expone

        var byDocument = await (await api.As("recepcion")).GetJson($"/api/messaging/messages?search={patient.Str("documentId")}");
        Assert.Equal(1, byDocument!["totalItems"]!.GetValue<int>());

        var yesterday = TestData.TodayInClinic().AddDays(-1).Iso();
        var none = await admin.GetJson($"/api/messaging/messages?search={patient.Str("documentId")}&dateFrom={yesterday}&dateTo={yesterday}");
        Assert.Equal(0, none!["totalItems"]!.GetValue<int>());

        await (await api.As("medico")).GetJson("/api/messaging/messages", HttpStatusCode.Forbidden);
        await admin.GetJson("/api/messaging/messages?dateFrom=17-11-2026", HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Historial_filtra_por_canal_estado_tipo_e_id_en_el_servidor()
    {
        var sentBooking = await BookAsync();
        await RunAsync();
        var failedBooking = await BookAsync();
        api.Messages.FailFor(failedBooking.Email, new ChannelException("Rechazado", retryable: false, "550"));
        try
        {
            await RunAsync();
        }
        finally
        {
            api.Messages.Recover(failedBooking.Email);
        }
        var admin = sentBooking.Admin;

        async Task<JsonNode> Page(Booking booking, string filters) =>
            (await admin.GetJson($"/api/messaging/messages?search={Uri.EscapeDataString(booking.Patient.Str("lastName"))}&{filters}"))!;
        int Total(JsonNode page) => page["totalItems"]!.GetValue<int>();

        Assert.Equal(1, Total(await Page(sentBooking, "status=enviada")));
        Assert.Equal(0, Total(await Page(sentBooking, "status=fallida")));
        var failed = await Page(failedBooking, "status=fallida&type=confirmacion_cita");
        Assert.Equal(1, Total(failed));
        Assert.Equal(0, Total(await Page(failedBooking, "type=cancelacion_cita")));
        Assert.Equal(1, Total(await Page(failedBooking, "channel=email")));
        Assert.Equal(0, Total(await Page(failedBooking, "channel=whatsapp")));

        var row = failed["items"]![0]!;
        var byId = await admin.GetJson($"/api/messaging/messages?id={row.Str("id")}");
        Assert.Equal(row.Str("id"), Assert.Single(byId!["items"]!.AsArray())!.Str("id"));

        var invalid = await admin.GetJson("/api/messaging/messages?channel=fax&status=pendiente&type=invitacion", HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("channel"));
        Assert.True(invalid.HasError("status")); // las pendientes no salen en el historial
        Assert.True(invalid.HasError("type")); // los correos del personal tampoco
    }

    [Fact]
    public async Task Resumen_cuenta_los_mensajes_a_pacientes_sin_pendientes_ni_descartados()
    {
        await BookAsync();
        await RunAsync();
        await BookAsync(); // queda pendiente: no cuenta

        var summary = await (await api.As("recepcion")).GetJson("/api/messaging/messages/summary");

        await using var scope = api.Db();
        var messages = scope.Context.OutboundMessages.AsNoTracking().Where(message => message.PatientId != null);
        var sent = await messages.CountAsync(message => MessageStatuses.Accepted.Contains(message.Status));
        var failed = await messages.CountAsync(message => message.Status == MessageStatuses.Fallida);
        Assert.Equal(sent + failed, summary!["total"]!.GetValue<int>());
        Assert.Equal(sent, summary["sent"]!.GetValue<int>());
        Assert.Equal(failed, summary["failed"]!.GetValue<int>());

        await (await api.As("medico")).GetJson("/api/messaging/messages/summary", HttpStatusCode.Forbidden);
    }

    // ───────────── Reenviar (C12) ─────────────

    [Fact]
    public async Task Reenviar_un_fallido_lo_vuelve_a_encolar_con_los_intentos_en_cero()
    {
        var booking = await BookAsync();
        api.Messages.FailFor(booking.Email, new ChannelException("Rechazado", retryable: false));
        await RunAsync();
        api.Messages.Recover(booking.Email);
        var id = Assert.Single(await MessagesAsync(booking.Appointment.Id())).Id;

        await (await api.As("medico")).PostJson($"/api/messaging/messages/{id}/retry", null, HttpStatusCode.Forbidden);
        var retried = await (await api.As("recepcion")).PostJson($"/api/messaging/messages/{id}/retry", null, HttpStatusCode.OK);
        Assert.Equal("pendiente", retried.Str("status"));
        var pending = await MessageAsync(id);
        Assert.Equal(0, pending.Attempts);
        Assert.Null(pending.Error);

        await RunAsync();
        Assert.Equal(MessageStatuses.Enviada, (await MessageAsync(id)).Status);

        var again = await booking.Admin.PostJson($"/api/messaging/messages/{id}/retry", null, HttpStatusCode.Conflict);
        Assert.Equal("Solo se puede reenviar un mensaje fallido.", again.Str("title"));
        await booking.Admin.PostJson($"/api/messaging/messages/{Guid.NewGuid()}/retry", null, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task No_se_reenvia_el_aviso_de_una_cita_cancelada()
    {
        var booking = await BookAsync();
        api.Messages.FailFor(booking.Email, new ChannelException("Rechazado", retryable: false));
        try
        {
            await RunAsync();
        }
        finally
        {
            api.Messages.Recover(booking.Email);
        }
        var confirmation = Assert.Single(await MessagesAsync(booking.Appointment.Id()));
        await booking.Admin.PatchJson($"/api/appointments/{booking.Appointment.Id()}/status", new { status = "cancelada" }, HttpStatusCode.OK);

        var conflict = await booking.Admin.PostJson($"/api/messaging/messages/{confirmation.Id}/retry", null, HttpStatusCode.Conflict);
        Assert.Contains("canceló", conflict.Str("title"));
    }

    // ───────────── Estado y prueba (C13) ─────────────

    [Fact]
    public async Task Estado_del_servicio_sin_secretos()
    {
        var status = await (await api.As("recepcion")).GetJson("/api/messaging/status");

        Assert.True(status!["email"]!["enabled"]!.GetValue<bool>());
        Assert.Equal("log", status["email"].Str("provider"));
        Assert.True(status["whatsApp"]!["enabled"]!.GetValue<bool>()); // MSG-03: en las pruebas, cloud contra un Meta falso
        Assert.DoesNotContain("password", status.ToJsonString(), StringComparison.OrdinalIgnoreCase);

        await (await api.As("medico")).GetJson("/api/messaging/status", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Envio_de_prueba_inmediato_solo_con_administracion()
    {
        var admin = await api.As("admin");
        var to = $"prueba{TestData.Next()}@clinica.com";

        var ok = await admin.PostJson("/api/messaging/test", new { channel = "email", to }, HttpStatusCode.OK);
        Assert.StartsWith("fake-", ok.Str("providerMessageId"));
        var sent = Assert.Single(api.Messages.Sent, message => message.Recipient == to);
        Assert.Equal("Prueba de ClinicApp", sent.Subject);
        await using (var scope = api.Db())
        {
            Assert.False(await scope.Context.OutboundMessages.AnyAsync(message => message.Recipient == to)); // no pasa por la cola
        }

        var failing = $"falla{TestData.Next()}@clinica.com";
        api.Messages.FailFor(failing, new ChannelException("Relay denegado", retryable: false, "550"));
        var rejected = await admin.PostJson("/api/messaging/test", new { channel = "email", to = failing }, HttpStatusCode.BadGateway);
        Assert.Equal("El proveedor de correo rechazó el envío", rejected.Str("title"));
        Assert.Equal("Relay denegado", rejected.Str("detail"));

        var whatsApp = await admin.PostJson("/api/messaging/test", new { channel = "whatsapp", to = "0991234567" }, HttpStatusCode.Conflict);
        Assert.True(whatsApp.HasError("channel"));
        var invalid = await admin.PostJson("/api/messaging/test", new { channel = "email", to = "no-es-correo" }, HttpStatusCode.BadRequest);
        Assert.True(invalid.HasError("to"));

        await (await api.As("recepcion")).PostJson("/api/messaging/test", new { channel = "email", to }, HttpStatusCode.Forbidden);
    }
}
