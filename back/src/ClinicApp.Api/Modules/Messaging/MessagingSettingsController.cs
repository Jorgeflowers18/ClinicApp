using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>Un secreto guardado: si está y sus últimos 4 caracteres. Nunca el secreto (MC-04 D1).</summary>
public record SecretStateDto(bool Saved, string? Hint);

public record EmailChannelSettingsDto(
    string Mode, string SmtpHost, int SmtpPort, string SmtpUsername, SecretStateDto SmtpPassword, string FromAddress, string FromName,
    string ReplyTo, bool PlatformAvailable, string? PlatformFromAddress, bool Ready);

public record WhatsAppChannelSettingsDto(
    bool Configured, bool Active, string ApiVersion, string PhoneNumberId, string BusinessAccountId, SecretStateDto AccessToken,
    SecretStateDto AppSecret, bool HasVerifyToken, string? WebhookUrl, DateTime? LastWebhookAt, bool Ready);

public record MessagingChannelSettingsDto(EmailChannelSettingsDto Email, WhatsAppChannelSettingsDto WhatsApp);

/// <summary>
/// La configuración guardada de WhatsApp y, solo cuando se acaba de generar, el token de verificación para pegarlo en
/// Meta (D3): después ya no se muestra.
/// </summary>
public record WhatsAppSettingsSavedDto(WhatsAppChannelSettingsDto WhatsApp, string? VerifyToken);

public record VerifyTokenDto(string VerifyToken, string WebhookUrl);

public class EmailChannelSettingsRequest
{
    [Required(ErrorMessage = "Elige cómo sale el correo")]
    [AllowedValues(EmailModes.Plataforma, EmailModes.Smtp, EmailModes.Apagado, ErrorMessage = "Elige cómo sale el correo")]
    public string Mode { get; set; } = EmailModes.Plataforma;

    [MaxLength(200, ErrorMessage = "Máximo 200 caracteres")]
    public string? SmtpHost { get; set; }

    [Range(1, 65535, ErrorMessage = "El puerto va de 1 a 65535")]
    public int SmtpPort { get; set; } = 587;

    [MaxLength(200, ErrorMessage = "Máximo 200 caracteres")]
    public string? SmtpUsername { get; set; }

    /// <summary>Vacío: se conserva la guardada.</summary>
    [MaxLength(500, ErrorMessage = "Máximo 500 caracteres")]
    public string? SmtpPassword { get; set; }

    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string? FromAddress { get; set; }

    [MaxLength(120, ErrorMessage = "Máximo 120 caracteres")]
    public string? FromName { get; set; }

    [MaxLength(254, ErrorMessage = "Máximo 254 caracteres")]
    public string? ReplyTo { get; set; }
}

public class WhatsAppChannelSettingsRequest
{
    public bool Active { get; set; }

    [MaxLength(10, ErrorMessage = "Máximo 10 caracteres")]
    [RegularExpression(@"^(v\d{1,3}\.\d{1,2})?$", ErrorMessage = "Usa el formato v25.0")]
    public string? ApiVersion { get; set; }

    [MaxLength(40, ErrorMessage = "Máximo 40 caracteres")]
    [RegularExpression(@"^\d*$", ErrorMessage = "Solo números")]
    public string? PhoneNumberId { get; set; }

    [MaxLength(40, ErrorMessage = "Máximo 40 caracteres")]
    [RegularExpression(@"^\d*$", ErrorMessage = "Solo números")]
    public string? BusinessAccountId { get; set; }

    /// <summary>Vacío: se conserva el guardado.</summary>
    [MaxLength(1000, ErrorMessage = "Máximo 1000 caracteres")]
    public string? AccessToken { get; set; }

    /// <summary>Vacío: se conserva la guardada.</summary>
    [MaxLength(200, ErrorMessage = "Máximo 200 caracteres")]
    public string? AppSecret { get; set; }
}

/// <summary>
/// La mensajería de cada clínica (MC-04): su correo y su WhatsApp, desde la app. Módulo <c>administracion</c> (D9).
/// Los secretos se guardan cifrados y nunca se devuelven; para cambiar uno se escribe de nuevo, y vacío se conserva.
/// </summary>
[ApiController]
[Route("api/messaging/settings")]
[RequireModule(AccessModules.Administracion)]
public class MessagingSettingsController(
    AppDbContext db, MessagingSettings settings, SecretProtector secrets, ChannelSettingsProvider channelSettings, WhatsAppClient whatsAppClient,
    ClinicClock clock, ILogger<MessagingSettingsController> logger) : ControllerBase
{
    /// <summary>GET /api/messaging/settings</summary>
    [HttpGet]
    public async Task<MessagingChannelSettingsDto> Get(CancellationToken cancellationToken) =>
        new(await EmailDtoAsync(await EmailRowAsync(cancellationToken), cancellationToken), WhatsAppDto(await WhatsAppRowAsync(cancellationToken)));

    /// <summary>PUT /api/messaging/settings/email: el modo y los datos del correo (D5).</summary>
    [HttpPut("email")]
    public async Task<ActionResult<EmailChannelSettingsDto>> SaveEmail(EmailChannelSettingsRequest request, CancellationToken cancellationToken)
    {
        var row = await EmailRowAsync(cancellationToken);
        var isNew = row is null;
        row ??= new InstitutionEmailSettings { InstitutionId = db.CurrentInstitutionId };

        var host = request.SmtpHost?.Trim() ?? "";
        var username = request.SmtpUsername?.Trim() ?? "";
        var from = request.FromAddress?.Trim() ?? "";
        var replyTo = request.ReplyTo?.Trim() ?? "";
        var password = string.IsNullOrEmpty(request.SmtpPassword) ? null : request.SmtpPassword;
        var email = new EmailAddressAttribute();

        if (from.Length > 0 && !email.IsValid(from)) ModelState.AddModelError("fromAddress", "Ingresa un correo válido");
        if (replyTo.Length > 0 && !email.IsValid(replyTo)) ModelState.AddModelError("replyTo", "Ingresa un correo válido");
        if (request.Mode == EmailModes.Smtp)
        {
            if (host.Length == 0) ModelState.AddModelError("smtpHost", "Ingresa el servidor SMTP");
            if (username.Length == 0) ModelState.AddModelError("smtpUsername", "Ingresa el usuario del SMTP");
            if (from.Length == 0) ModelState.AddModelError("fromAddress", "Ingresa el remitente");
            if (password is null && string.IsNullOrEmpty(row.SmtpPasswordProtected)) ModelState.AddModelError("smtpPassword", "Ingresa la contraseña del SMTP");
        }
        if (request.Mode == EmailModes.Plataforma && !settings.Email.Enabled)
            ModelState.AddModelError("mode", "El servidor no tiene correo de la plataforma: usa el SMTP de la clínica");
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        row.Mode = request.Mode;
        row.SmtpHost = host;
        row.SmtpPort = request.SmtpPort;
        row.SmtpUsername = username;
        if (password is not null) row.SmtpPasswordProtected = secrets.Protect(password);
        row.FromAddress = from;
        row.FromName = request.FromName?.Trim() ?? "";
        row.ReplyTo = replyTo;
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedByUserId = User.GetUserId();
        if (isNew) db.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("La clínica {InstitutionId} cambió su correo a {Mode}.", row.InstitutionId, row.Mode);
        return await EmailDtoAsync(row, cancellationToken);
    }

    /// <summary>
    /// PUT /api/messaging/settings/whatsapp: los datos de la cuenta de Meta (D2, opción A). Activo, antes de guardar
    /// consulta el número en Meta con esos datos: si no sirven, 400 con el error de Meta. La primera vez genera la clave
    /// del webhook y el token de verificación, que se devuelve una sola vez.
    /// </summary>
    [HttpPut("whatsapp")]
    public async Task<ActionResult<WhatsAppSettingsSavedDto>> SaveWhatsApp(WhatsAppChannelSettingsRequest request, CancellationToken cancellationToken)
    {
        var row = await WhatsAppRowAsync(cancellationToken);
        var isNew = row is null;
        row ??= new InstitutionWhatsAppSettings { InstitutionId = db.CurrentInstitutionId };

        var phone = request.PhoneNumberId?.Trim() ?? "";
        var business = request.BusinessAccountId?.Trim() ?? "";
        var version = request.ApiVersion?.Trim() is { Length: > 0 } custom ? custom : settings.WhatsApp.ApiVersion;
        var token = string.IsNullOrWhiteSpace(request.AccessToken) ? secrets.Unprotect(row.AccessTokenProtected) : request.AccessToken.Trim();
        var appSecret = string.IsNullOrWhiteSpace(request.AppSecret) ? secrets.Unprotect(row.AppSecretProtected) : request.AppSecret.Trim();

        if (request.Active)
        {
            if (phone.Length == 0) ModelState.AddModelError("phoneNumberId", "Ingresa el identificador del número");
            if (business.Length == 0) ModelState.AddModelError("businessAccountId", "Ingresa el identificador de la cuenta de WhatsApp Business");
            if (token is null) ModelState.AddModelError("accessToken", "Ingresa el token de acceso");
            if (appSecret is null) ModelState.AddModelError("appSecret", "Ingresa la clave secreta de la app");
        }
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        if (phone.Length > 0 && await db.Set<InstitutionWhatsAppSettings>().IgnoreQueryFilters()
                .AnyAsync(entry => entry.PhoneNumberId == phone && entry.InstitutionId != row.InstitutionId, cancellationToken))
        {
            return this.FieldConflict("phoneNumberId", "Ese número ya está configurado en otra clínica");
        }

        // Con Meta de verdad (no en el modo log, D10), se comprueba antes de guardar.
        if (request.Active && !settings.WhatsApp.IsLog)
        {
            try
            {
                await whatsAppClient.GetPhoneInfoAsync(new WhatsAppAccount(version, phone, business, token!), cancellationToken, fresh: true);
            }
            catch (WhatsAppApiException exception)
            {
                ModelState.AddModelError("accessToken", $"Meta no aceptó estos datos: {exception.Message}");
                return this.ValidationError(ModelState);
            }
        }

        row.Active = request.Active;
        row.ApiVersion = version;
        row.PhoneNumberId = phone;
        row.BusinessAccountId = business;
        if (!string.IsNullOrWhiteSpace(request.AccessToken)) row.AccessTokenProtected = secrets.Protect(request.AccessToken.Trim());
        if (!string.IsNullOrWhiteSpace(request.AppSecret)) row.AppSecretProtected = secrets.Protect(request.AppSecret.Trim());
        string? newVerifyToken = null;
        if (row.WebhookKey.Length == 0) row.WebhookKey = SecretProtector.Random(24);
        if (string.IsNullOrEmpty(row.VerifyTokenProtected))
        {
            newVerifyToken = SecretProtector.Random(24);
            row.VerifyTokenProtected = secrets.Protect(newVerifyToken);
        }
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedByUserId = User.GetUserId();
        if (isNew) db.Add(row);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("La clínica {InstitutionId} guardó su WhatsApp (activo: {Active}).", row.InstitutionId, row.Active);
        return new WhatsAppSettingsSavedDto(WhatsAppDto(row), newVerifyToken);
    }

    /// <summary>POST /api/messaging/settings/whatsapp/verify-token: otro token de verificación, para volver a conectar el webhook.</summary>
    [HttpPost("whatsapp/verify-token")]
    public async Task<ActionResult<VerifyTokenDto>> NewVerifyToken(CancellationToken cancellationToken)
    {
        if (await WhatsAppRowAsync(cancellationToken) is not { } row)
            return this.FieldConflict("whatsApp", "Primero guarda los datos de WhatsApp");
        var token = SecretProtector.Random(24);
        row.VerifyTokenProtected = secrets.Protect(token);
        row.UpdatedAt = clock.UtcNow;
        row.UpdatedByUserId = User.GetUserId();
        await db.SaveChangesAsync(cancellationToken);
        return new VerifyTokenDto(token, WebhookUrl(row.WebhookKey));
    }

    private Task<InstitutionEmailSettings?> EmailRowAsync(CancellationToken cancellationToken) =>
        db.Set<InstitutionEmailSettings>().FirstOrDefaultAsync(cancellationToken);

    private Task<InstitutionWhatsAppSettings?> WhatsAppRowAsync(CancellationToken cancellationToken) =>
        db.Set<InstitutionWhatsAppSettings>().FirstOrDefaultAsync(cancellationToken);

    private async Task<EmailChannelSettingsDto> EmailDtoAsync(InstitutionEmailSettings? row, CancellationToken cancellationToken)
    {
        channelSettings.Invalidate();
        var ready = (await channelSettings.GetAsync(cancellationToken)).PatientEmail is not null;
        return new EmailChannelSettingsDto(
            row?.Mode ?? EmailModes.Plataforma, row?.SmtpHost ?? "", row?.SmtpPort ?? 587, row?.SmtpUsername ?? "",
            Secret(row?.SmtpPasswordProtected), row?.FromAddress ?? "", row?.FromName ?? "", row?.ReplyTo ?? "",
            settings.Email.Enabled, settings.Email.Enabled && settings.Email.FromAddress.Length > 0 ? settings.Email.FromAddress : null, ready);
    }

    private WhatsAppChannelSettingsDto WhatsAppDto(InstitutionWhatsAppSettings? row) =>
        new(
            row is not null, row?.Active ?? false, row?.ApiVersion is { Length: > 0 } version ? version : settings.WhatsApp.ApiVersion,
            row?.PhoneNumberId ?? "", row?.BusinessAccountId ?? "", Secret(row?.AccessTokenProtected), Secret(row?.AppSecretProtected),
            !string.IsNullOrEmpty(row?.VerifyTokenProtected), row is { WebhookKey.Length: > 0 } ? WebhookUrl(row.WebhookKey) : null,
            row?.LastWebhookAt, channelSettings.Account(row) is not null);

    private SecretStateDto Secret(string? protectedSecret)
    {
        var secret = secrets.Unprotect(protectedSecret);
        return new SecretStateDto(secret is not null, SecretProtector.Hint(secret));
    }

    /// <summary>La URL pública del webhook de la clínica (con el esquema y el host que llegan por el proxy).</summary>
    private string WebhookUrl(string key) => $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/messaging/webhooks/whatsapp/{key}";
}
