using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Con qué se envía un correo: el SMTP (de la clínica o de la plataforma), el remitente y el "Responder a". En el modo
/// <c>log</c> del servidor (D10) no se usa el SMTP.
/// </summary>
public sealed record EmailSender(string Host, int Port, string Username, string Password, string FromAddress, string FromName, string? ReplyTo);

/// <summary>La cuenta de WhatsApp de una clínica en Meta (MC-04).</summary>
public sealed record WhatsAppAccount(string ApiVersion, string PhoneNumberId, string BusinessAccountId, string AccessToken);

/// <summary>
/// Los canales de una clínica (MC-04 D6): el correo a sus pacientes y su WhatsApp, o null si no los tiene. El correo al
/// personal siempre sale con el de la plataforma (D4).
/// </summary>
public sealed record ClinicChannels(string ClinicName, EmailSender? PatientEmail, WhatsAppAccount? WhatsApp, EmailSender? PlatformEmail)
{
    /// <summary>Hay algún canal para los pacientes. Sin ninguno no se registran sus mensajes.</summary>
    public bool PatientMessagingEnabled => PatientEmail is not null || WhatsApp is not null;
}

/// <summary>
/// Lee la configuración de la clínica de la sesión (MC-04): la guarda en el scope (una petición o una vuelta del
/// despachador por clínica), con los secretos descifrados solo en memoria.
/// </summary>
public sealed class ChannelSettingsProvider(AppDbContext db, MessagingSettings settings, SecretProtector secrets)
{
    private ClinicChannels? _current;

    /// <summary>Después de guardar la configuración, para leerla de nuevo en el mismo scope.</summary>
    public void Invalidate() => _current = null;

    public async Task<ClinicChannels> GetAsync(CancellationToken cancellationToken)
    {
        if (_current is not null) return _current;

        var clinic = await db.Institutions.AsNoTracking().Where(entry => entry.Id == db.CurrentInstitutionId)
            .Select(entry => new { entry.Name, entry.Email }).FirstOrDefaultAsync(cancellationToken);
        var clinicName = clinic?.Name is { Length: > 0 } name ? name : "ClinicApp";
        var email = await db.Set<InstitutionEmailSettings>().AsNoTracking().FirstOrDefaultAsync(cancellationToken);
        var whatsApp = await db.Set<InstitutionWhatsAppSettings>().AsNoTracking().FirstOrDefaultAsync(cancellationToken);

        return _current = new ClinicChannels(
            clinicName,
            PatientEmail(email, clinicName, clinic?.Email),
            Account(whatsApp),
            PlatformEmail(clinicName));
    }

    /// <summary>El correo de la plataforma (D4, D5), si el servidor lo tiene: el remitente con el nombre de la clínica.</summary>
    public EmailSender? PlatformEmail(string clinicName, string? replyTo = null)
    {
        var platform = settings.Email;
        if (!platform.Enabled) return null;
        return new EmailSender(platform.Host, platform.Port, platform.Username, platform.Password, platform.FromAddress,
            platform.FromName.Length > 0 ? platform.FromName : clinicName, string.IsNullOrWhiteSpace(replyTo) ? null : replyTo.Trim());
    }

    private EmailSender? PatientEmail(InstitutionEmailSettings? email, string clinicName, string? clinicEmail)
    {
        var mode = email?.Mode ?? EmailModes.Plataforma;
        var fromName = email?.FromName is { Length: > 0 } custom ? custom : clinicName;
        switch (mode)
        {
            case EmailModes.Plataforma:
                // D5: sale de VALO con el nombre de la clínica y su correo como "Responder a".
                return PlatformEmail(clinicName, email?.ReplyTo is { Length: > 0 } replyTo ? replyTo : clinicEmail) is { } platform
                    ? platform with { FromName = fromName }
                    : null;
            case EmailModes.Smtp:
                var password = secrets.Unprotect(email!.SmtpPasswordProtected);
                if (email.SmtpHost.Length == 0 || email.FromAddress.Length == 0 || password is null) return null;
                return new EmailSender(email.SmtpHost, email.SmtpPort, email.SmtpUsername, password, email.FromAddress, fromName,
                    email.ReplyTo.Length > 0 ? email.ReplyTo : null);
            default:
                return null;
        }
    }

    /// <summary>La cuenta de WhatsApp, si está activa y completa (con el token que se pueda descifrar).</summary>
    public WhatsAppAccount? Account(InstitutionWhatsAppSettings? whatsApp)
    {
        if (whatsApp is not { Active: true } || whatsApp.PhoneNumberId.Length == 0 || whatsApp.BusinessAccountId.Length == 0) return null;
        var token = secrets.Unprotect(whatsApp.AccessTokenProtected);
        if (token is null) return null;
        return new WhatsAppAccount(whatsApp.ApiVersion.Length > 0 ? whatsApp.ApiVersion : settings.WhatsApp.ApiVersion,
            whatsApp.PhoneNumberId, whatsApp.BusinessAccountId, token);
    }
}
