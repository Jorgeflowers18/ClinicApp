using System.Text.RegularExpressions;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Trae de Meta el estado y el texto de las plantillas de WhatsApp (MSG-03, W3): con el botón
/// (<c>POST /messaging/templates/whatsapp/sync</c>) y una vez al día en el despachador.
/// <list type="bullet">
/// <item>sin nombre en Meta, o si no existe con ese nombre e idioma → <c>sin_configurar</c>;</item>
/// <item>el estado de Meta pasa tal cual (<c>APPROVED</c> → <c>aprobada</c>, <c>REJECTED</c> → <c>rechazada</c>…), con el
/// motivo del rechazo;</item>
/// <item>el texto aprobado reemplaza a <c>body</c>; si su cantidad de <c>{{n}}</c> no es la de las variables guardadas,
/// queda <c>no_coincide</c>;</item>
/// <item>una plantilla que deja de estar aprobada se desactiva.</item>
/// </list>
/// Con <c>log</c> (desarrollo) no consulta a Meta: da por aprobada cada plantilla que tiene nombre, con su texto actual.
/// </summary>
public sealed partial class WhatsAppTemplateSync(
    AppDbContext db, WhatsAppClient client, MessagingSettings settings, ChannelSettingsProvider channelSettings, ClinicClock clock, ILogger<WhatsAppTemplateSync> logger)
{
    [GeneratedRegex(@"\{\{(\d+)\}\}")]
    private static partial Regex Placeholder();

    /// <summary>Cuántos <c>{{n}}</c> distintos tiene un texto de Meta.</summary>
    public static int PlaceholderCount(string body) => Placeholder().Matches(body).Select(match => match.Groups[1].Value).Distinct().Count();

    /// <summary>
    /// Sincroniza las plantillas de WhatsApp y guarda. Lanza <see cref="WhatsAppApiException"/> si Meta no responde
    /// (el controlador responde 502).
    /// </summary>
    public async Task<List<MessageTemplate>> SyncAsync(CancellationToken cancellationToken)
    {
        var templates = await db.MessageTemplates.Include(template => template.Variables)
            .Where(template => template.Channel == MessageChannels.WhatsApp).ToListAsync(cancellationToken);
        var now = clock.UtcNow;
        // MC-04: la cuenta de WhatsApp (WABA) de la clínica. Sin ella, no hay nada que consultar.
        var account = (await channelSettings.GetAsync(cancellationToken)).WhatsApp;
        if (account is null && !settings.WhatsApp.IsLog) return templates;

        foreach (var template in templates)
        {
            var language = template.ProviderLanguage ?? settings.WhatsApp.Language;
            if (string.IsNullOrEmpty(template.ProviderTemplateName))
            {
                Apply(template, ProviderStatuses.SinConfigurar, "Falta el nombre de la plantilla en Meta.", null);
            }
            else if (settings.WhatsApp.IsLog)
            {
                Apply(template, ProviderStatuses.Aprobada, null, template.Body);
            }
            else
            {
                var found = (await client.GetTemplatesAsync(account!, template.ProviderTemplateName, cancellationToken))
                    .FirstOrDefault(entry => entry.Name == template.ProviderTemplateName && string.Equals(entry.Language, language, StringComparison.OrdinalIgnoreCase));
                if (found is null)
                {
                    Apply(template, ProviderStatuses.SinConfigurar, $"No existe en Meta una plantilla «{template.ProviderTemplateName}» en el idioma «{language}».", null);
                }
                else
                {
                    var status = MapStatus(found.Status);
                    Apply(template, status, status == ProviderStatuses.Rechazada ? found.RejectedReason ?? "Meta la rechazó." : null, found.Body);
                }
            }
            template.ProviderSyncedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Plantillas de WhatsApp sincronizadas: {Statuses}.",
            string.Join(", ", templates.Select(template => $"{template.Type}={template.ProviderStatus}")));
        return templates;
    }

    /// <summary>
    /// Deja el estado: con el texto de Meta, revisa que tenga tantos <c>{{n}}</c> como variables guardadas. Lo que no
    /// queda aprobado se desactiva (check <c>ck_message_templates_whatsapp_active</c>).
    /// </summary>
    public static void Apply(MessageTemplate template, string status, string? reason, string? body)
    {
        if (!string.IsNullOrEmpty(body) && body.Length <= 2000) template.Body = body;
        if (status == ProviderStatuses.Aprobada && PlaceholderCount(template.Body) is var count && count != template.Variables.Count)
        {
            status = ProviderStatuses.NoCoincide;
            reason = $"El texto de Meta tiene {count} variable(s) y en la app hay {template.Variables.Count}.";
        }
        template.ProviderStatus = status;
        template.ProviderStatusReason = reason is { Length: > 300 } ? reason[..300] : reason;
        if (status != ProviderStatuses.Aprobada) template.Active = false;
    }

    private static string MapStatus(string status) => status.ToUpperInvariant() switch
    {
        "APPROVED" => ProviderStatuses.Aprobada,
        "PENDING" or "IN_APPEAL" => ProviderStatuses.Pendiente,
        "REJECTED" => ProviderStatuses.Rechazada,
        "PAUSED" => ProviderStatuses.Pausada,
        _ => ProviderStatuses.Desactivada, // DISABLED, DELETED, PENDING_DELETION, LIMIT_EXCEEDED…
    };
}
