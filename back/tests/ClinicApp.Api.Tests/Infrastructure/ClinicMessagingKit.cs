using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Messaging;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Infrastructure;

/// <summary>Ayudas para la mensajería de cada clínica (MC-04), en clínicas nuevas.</summary>
public static class ClinicMessagingKit
{
    /// <summary>Una clínica nueva, su administrador y su id.</summary>
    public sealed record Clinic(HttpClient Admin, Guid Id);

    public static async Task<Clinic> NewMessagingClinicAsync(this ApiFactory api)
    {
        var admin = await api.NewClinicAdminAsync();
        var me = await admin.GetJson("/api/auth/me");
        return new Clinic(admin, me!["institution"]!.Id());
    }

    /// <summary>Un número y una cuenta de Meta que no se repiten entre pruebas.</summary>
    public static (string PhoneNumberId, string BusinessAccountId, string Token, string AppSecret) NewAccount()
    {
        var tag = TestData.Next();
        return ($"333{tag:D6}", $"444{tag:D6}", $"token-{tag}", $"secreto-{tag}");
    }

    /// <summary>Guarda el WhatsApp de la clínica, activo, y devuelve la respuesta (con el token de verificación la primera vez).</summary>
    public static Task<JsonNode?> SaveWhatsAppAsync(this HttpClient admin, string phoneNumberId, string businessAccountId, string token, string appSecret,
        HttpStatusCode expected = HttpStatusCode.OK, bool active = true) =>
        admin.PutJson("/api/messaging/settings/whatsapp", new
        {
            active, apiVersion = "v23.0", phoneNumberId, businessAccountId, accessToken = token, appSecret,
        }, expected);

    /// <summary>Las plantillas de WhatsApp de la clínica, aprobadas y activas (como después de sincronizar con Meta).</summary>
    public static async Task ApproveClinicWhatsAppAsync(this ApiFactory api, Guid clinicId)
    {
        await using var scope = api.Db(clinicId);
        await scope.Context.MessageTemplates.Where(template => template.Channel == MessageChannels.WhatsApp)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(template => template.ProviderStatus, ProviderStatuses.Aprobada)
                .SetProperty(template => template.ProviderStatusReason, (string?)null)
                .SetProperty(template => template.Active, true));
    }

    /// <summary>Un paciente con celular y correo, y una cita futura en la clínica del admin: deja su aviso pendiente.</summary>
    public static async Task<WhatsAppKit.Booking> BookInAsync(this HttpClient admin, int daysAhead = 20)
    {
        var phone = WhatsAppKit.NewMobile();
        var email = $"paciente{TestData.Next()}@correo.com";
        var body = TestData.PatientBody(firstName: "Rosa", lastName: $"Mora {TestData.Next()}");
        body["phone"] = phone;
        body["email"] = email;
        var patient = await admin.PostJson("/api/patients", body, HttpStatusCode.Created);
        var appointment = await admin.PostJson("/api/appointments", new
        {
            patientId = patient.Str("id"), professionalId = (await admin.ProfessionalIdAsync()).ToString(), treatmentId = "", roomId = "",
            date = TestData.TodayInClinic().AddDays(daysAhead).Iso(), startTime = "10:00", endTime = "10:30", notes = "",
        }, HttpStatusCode.Created);
        return new WhatsAppKit.Booking(admin, patient!, appointment!, phone, email);
    }

    /// <summary>Los mensajes de una cita, en la clínica pedida.</summary>
    public static async Task<List<OutboundMessage>> MessagesInAsync(this ApiFactory api, Guid clinicId, Guid appointmentId)
    {
        await using var scope = api.Db(clinicId);
        return await scope.Context.OutboundMessages.AsNoTracking()
            .Where(message => message.AppointmentId == appointmentId).OrderBy(message => message.CreatedAt).ToListAsync();
    }
}
