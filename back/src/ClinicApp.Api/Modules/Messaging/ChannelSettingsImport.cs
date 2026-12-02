using ClinicApp.Api.Common;
using ClinicApp.Api.Common.Tenancy;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Institution;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// MC-04 D7: el WhatsApp que antes estaba en el <c>.env</c> (<c>Messaging:WhatsApp:PhoneNumberId</c>,
/// <c>BusinessAccountId</c>, <c>AccessToken</c>, <c>AppSecret</c> y <c>VerifyToken</c>) se copia, una sola vez, a la
/// clínica existente: la de <c>Seed:InstitutionSlug</c>, o la primera. Los secretos quedan cifrados. Si esa clínica ya
/// tiene WhatsApp, o el número ya está en otra, no se copia nada. Queda activo solo si el servidor lo tenía encendido
/// (<c>Provider</c> <c>cloud</c>, o <c>log</c> en desarrollo): con el proveedor vacío se copia apagado, para no empezar a
/// enviar lo que antes no salía. El correo no se copia: cada clínica empieza con el de la plataforma (la migración).
/// <para>No va en la migración porque el cifrado usa las llaves del servidor (D8).</para>
/// </summary>
public static class ChannelSettingsImport
{
    public static async Task ImportChannelSettingsAsync(this WebApplication app)
    {
        var settings = app.Services.GetRequiredService<MessagingSettings>().WhatsApp;
        if (!settings.HasLegacyAccount) return;

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>();
        var secrets = scope.ServiceProvider.GetRequiredService<SecretProtector>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<InstitutionWhatsAppSettings>>();

        try
        {
            var slug = app.Configuration["Seed:InstitutionSlug"]?.Trim().ToLowerInvariant();
            var institutionId = await db.Institutions.AsNoTracking()
                .Where(institution => string.IsNullOrEmpty(slug) || institution.Slug == slug)
                .OrderBy(institution => institution.CreatedAt).Select(institution => (Guid?)institution.Id).FirstOrDefaultAsync();
            if (institutionId is not { } id) return;

            var whatsApp = db.Set<InstitutionWhatsAppSettings>().IgnoreQueryFilters();
            if (await whatsApp.AnyAsync(entry => entry.InstitutionId == id || entry.PhoneNumberId == settings.PhoneNumberId)) return;

            tenant.Use(id);
            db.Add(new InstitutionWhatsAppSettings
            {
                InstitutionId = id,
                Active = settings.Provider is WhatsAppSettings.Cloud or WhatsAppSettings.Log,
                ApiVersion = settings.ApiVersion,
                PhoneNumberId = settings.PhoneNumberId,
                BusinessAccountId = settings.BusinessAccountId,
                AccessTokenProtected = secrets.Protect(settings.AccessToken),
                AppSecretProtected = settings.AppSecret.Length > 0 ? secrets.Protect(settings.AppSecret) : null,
                VerifyTokenProtected = settings.VerifyToken.Length > 0 ? secrets.Protect(settings.VerifyToken) : null,
                WebhookKey = SecretProtector.Random(24),
                UpdatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
            logger.LogWarning(
                "MC-04: el WhatsApp del servidor (número {PhoneNumberId}) se copió a la clínica {InstitutionId}. La URL del webhook sin clave sigue " +
                "funcionando mientras estén WHATSAPP_APP_SECRET y WHATSAPP_VERIFY_TOKEN; cambia la URL en Meta por la de la clínica y después " +
                "borra WHATSAPP_* del .env.", settings.PhoneNumberId, id);
        }
        catch (Exception exception)
        {
            // La API arranca igual; la clínica puede cargar su WhatsApp desde la app.
            logger.LogError(exception, "No se pudo copiar el WhatsApp del servidor a la clínica (MC-04 D7).");
        }
    }
}
