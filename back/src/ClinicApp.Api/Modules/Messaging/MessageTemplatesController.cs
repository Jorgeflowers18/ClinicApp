using System.Text.RegularExpressions;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Messaging.Channels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

public record MessageChannelDto(string Code, string Name, bool InUse);

public record MessageVariableDto(string Token, string Label, string Source, string Example, string? Fallback, string Scope);

public record MessageTemplateVariableDto(int Position, string Token);

/// <summary>Solo WhatsApp: la plantilla en Meta (MSG-03).</summary>
public record MessageTemplateProviderDto(string? TemplateName, string? Language, string Status, string? StatusReason, DateTime? SyncedAt);

public record MessageTemplateDto(
    Guid Id, string Type, string Channel, string Name, string? Subject, string Body, bool Editable, bool Active,
    List<MessageTemplateVariableDto> Variables, DateTime UpdatedAt, MessageTemplateProviderDto? Provider)
{
    public static MessageTemplateDto FromEntity(MessageTemplate template) =>
        new(template.Id, template.Type, template.Channel, template.Name, template.Subject, template.Body, template.Editable, template.Active,
            template.Variables.OrderBy(variable => variable.Position)
                .Select(variable => new MessageTemplateVariableDto(variable.Position, variable.VariableToken)).ToList(),
            template.UpdatedAt,
            template.Channel == MessageChannels.WhatsApp
                ? new MessageTemplateProviderDto(template.ProviderTemplateName, template.ProviderLanguage,
                    template.ProviderStatus ?? ProviderStatuses.SinConfigurar, template.ProviderStatusReason, template.ProviderSyncedAt)
                : null);
}

/// <summary>Todo lo que el editor necesita en una sola lectura: canales, catálogo de variables y plantillas.</summary>
public record MessageTemplatesDto(List<MessageChannelDto> Channels, List<MessageVariableDto> Variables, List<MessageTemplateDto> Templates);

/// <summary>
/// Body de <c>PUT /api/messaging/templates/{id}</c>. Correo: <c>subject</c>, <c>body</c> y <c>active</c>. WhatsApp:
/// <c>templateName</c>, <c>language</c>, <c>variables</c> (la de cada <c>{{n}}</c>, en orden) y <c>active</c>; el texto
/// lo fija Meta.
/// </summary>
public class MessageTemplateRequest
{
    public string? Subject { get; set; }
    public string? Body { get; set; }
    public bool Active { get; set; } = true;
    public string? TemplateName { get; set; }
    public string? Language { get; set; }
    public List<string>? Variables { get; set; }
}

/// <summary>
/// Las plantillas del servicio de mensajería (MSG-02 y MSG-03): /api/messaging/templates. Reemplaza a
/// /api/notifications/template (una sola plantilla para todo).
/// </summary>
[ApiController]
[Route("api/messaging/templates")]
public partial class MessageTemplatesController(AppDbContext db, ClinicClock clock) : ControllerBase
{
    public const int SubjectMin = 3, SubjectMax = 150, BodyMin = 10, BodyMax = 2000;

    [GeneratedRegex("^[a-z0-9_]{1,100}$")]
    private static partial Regex ProviderName();

    [GeneratedRegex("^[a-z]{2,3}(_[A-Z]{2})?$")]
    private static partial Regex ProviderLanguage();

    /// <summary>
    /// GET /api/messaging/templates → todas las plantillas (activas o no, editables o no), cada una con sus variables
    /// en orden; el catálogo de variables y los canales (MSG-02, P2). Las de WhatsApp traen <c>provider</c>.
    /// </summary>
    [HttpGet]
    [RequireModule(AccessModules.Mensajeria)]
    public Task<MessageTemplatesDto> List(CancellationToken cancellationToken) => CatalogAsync(cancellationToken);

    /// <summary>
    /// PUT /api/messaging/templates/{id} → la plantilla guardada, con sus variables recalculadas.
    /// <list type="bullet">
    /// <item>Correo, <c>{ subject, body, active }</c>: las variantes con llaves se guardan con corchetes (P8). 400 por
    /// largo (P11) o por una variable que no existe o no se puede usar en esta plantilla (P7).</item>
    /// <item>WhatsApp, <c>{ templateName, language, variables, active }</c>: 400 si el nombre o el idioma no tienen el
    /// formato de Meta, o por una variable. Cambiar el nombre o el idioma la deja <c>sin_configurar</c> hasta
    /// sincronizar. 409 al activar una que no está <c>aprobada</c>.</item>
    /// </list>
    /// 404: no existe. 409: es de solo lectura (P3).
    /// </summary>
    [HttpPut("{id:guid}")]
    [RequireModule(AccessModules.Mensajeria)]
    public async Task<ActionResult<MessageTemplateDto>> Update(Guid id, MessageTemplateRequest request, CancellationToken cancellationToken)
    {
        var template = await db.MessageTemplates.Include(entry => entry.Variables).FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (template is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Plantilla no encontrada");
        if (!template.Editable) return Problem(statusCode: StatusCodes.Status409Conflict, title: "Esta plantilla es de solo lectura.");

        var scopes = await db.MessageVariables.AsNoTracking().ToDictionaryAsync(variable => variable.Token, variable => variable.Scope, cancellationToken);
        List<MessageTemplateVariable> variables;
        if (template.Channel == MessageChannels.WhatsApp)
        {
            if (ValidateWhatsApp(template, request, scopes) is not { } tokens) return this.ValidationError(ModelState);
            if (request.Active && template.ProviderStatus != ProviderStatuses.Aprobada)
                return Problem(statusCode: StatusCodes.Status409Conflict, title: "Solo se puede activar una plantilla aprobada por Meta.",
                    detail: template.ProviderStatusReason);
            template.Active = request.Active;
            variables = tokens.Select((token, index) => new MessageTemplateVariable { TemplateId = template.Id, Position = index + 1, VariableToken = token }).ToList();
        }
        else
        {
            if (!ValidateText(template, request, scopes)) return this.ValidationError(ModelState);
            template.Active = request.Active;
            variables = TemplateVariables.Positions(template.Id, template.Subject, template.Body, scopes.Keys).ToList();
        }
        template.UpdatedAt = clock.UtcNow;
        template.UpdatedByUserId = User.GetUserId();

        // P6: las posiciones se recalculan. Se borran primero, porque la clave es (template_id, position).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.MessageTemplateVariables.RemoveRange(template.Variables);
        await db.SaveChangesAsync(cancellationToken);
        template.Variables = variables;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return MessageTemplateDto.FromEntity(template);
    }

    /// <summary>
    /// POST /api/messaging/templates/whatsapp/sync → consulta a Meta las plantillas de WhatsApp y devuelve la lista
    /// actualizada (MSG-03, W3). 409 si WhatsApp no está configurado; 502 si Meta no responde. Módulo
    /// <c>administracion</c>.
    /// </summary>
    [HttpPost("whatsapp/sync")]
    [RequireModule(AccessModules.Administracion)]
    public async Task<ActionResult<MessageTemplatesDto>> SyncWhatsApp(
        [FromServices] WhatsAppTemplateSync sync, [FromServices] ChannelSettingsProvider channelSettings, CancellationToken cancellationToken)
    {
        // MC-04: el WhatsApp de la clínica.
        if ((await channelSettings.GetAsync(cancellationToken)).WhatsApp is null)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "WhatsApp no está configurado en esta clínica.");
        try
        {
            await sync.SyncAsync(cancellationToken);
        }
        catch (WhatsAppApiException exception)
        {
            return Problem(statusCode: StatusCodes.Status502BadGateway, title: "Meta no respondió a la consulta de plantillas", detail: exception.Message);
        }
        return await CatalogAsync(cancellationToken);
    }

    private async Task<MessageTemplatesDto> CatalogAsync(CancellationToken cancellationToken)
    {
        var channels = await db.MessageChannels.AsNoTracking().OrderBy(channel => channel.SortOrder).ToListAsync(cancellationToken);
        var variables = await db.MessageVariables.AsNoTracking().OrderBy(variable => variable.SortOrder).ToListAsync(cancellationToken);
        var templates = await db.MessageTemplates.AsNoTracking().Include(template => template.Variables).ToListAsync(cancellationToken);

        var channelOrder = channels.Select(channel => channel.Code).ToList();
        return new MessageTemplatesDto(
            channels.Select(channel => new MessageChannelDto(channel.Code, channel.Name, channel.InUse)).ToList(),
            variables.Select(variable => new MessageVariableDto(variable.Token, variable.Label, variable.Source, variable.Example, variable.Fallback, variable.Scope)).ToList(),
            templates
                .OrderBy(template => Array.IndexOf(MessageTypes.All, template.Type))
                .ThenBy(template => channelOrder.IndexOf(template.Channel))
                .Select(MessageTemplateDto.FromEntity).ToList());
    }

    /// <summary>Correo: valida y aplica el asunto y el cuerpo (MSG-02). <c>false</c> con los errores en <c>ModelState</c>.</summary>
    private bool ValidateText(MessageTemplate template, MessageTemplateRequest request, IReadOnlyDictionary<string, string> scopes)
    {
        var usesSubject = template.Channel == MessageChannels.Email;
        var subject = usesSubject ? TemplateVariables.Normalize(Validation.Clean(request.Subject)) : null;
        var body = TemplateVariables.Normalize(Validation.Clean(request.Body).Replace("\r\n", "\n"));

        if (subject is not null && (subject.Length < SubjectMin || subject.Length > SubjectMax))
            ModelState.AddModelError("subject", $"El asunto debe tener entre {SubjectMin} y {SubjectMax} caracteres.");
        if (body.Length < BodyMin || body.Length > BodyMax)
            ModelState.AddModelError("body", $"El mensaje debe tener entre {BodyMin} y {BodyMax} caracteres.");

        var fields = new Dictionary<string, string> { ["body"] = body };
        if (subject is not null) fields["subject"] = subject;
        foreach (var issue in TemplateVariables.Validate(template.Type, fields, scopes))
        {
            if (ModelState.ContainsKey(issue.Field)) continue;
            ModelState.AddModelError(issue.Field, issue.Message);
        }
        if (!ModelState.IsValid) return false;

        template.Subject = subject;
        template.Body = body;
        return true;
    }

    /// <summary>
    /// WhatsApp (MSG-03): valida y aplica el nombre, el idioma y las variables. Devuelve las variables en orden, o
    /// <c>null</c> con los errores en <c>ModelState</c>. Cambiar el nombre o el idioma pide sincronizar otra vez; si
    /// solo cambian las variables, se compara de nuevo con el texto de Meta.
    /// </summary>
    private List<string>? ValidateWhatsApp(MessageTemplate template, MessageTemplateRequest request, IReadOnlyDictionary<string, string> scopes)
    {
        var name = Validation.Clean(request.TemplateName);
        var language = Validation.Clean(request.Language);
        if (!ProviderName().IsMatch(name))
            ModelState.AddModelError("templateName", "El nombre en Meta solo admite minúsculas, números y guion bajo (hasta 100).");
        if (!ProviderLanguage().IsMatch(language))
            ModelState.AddModelError("language", "Usa el código de idioma de Meta, por ejemplo es o es_EC.");

        var tokens = (request.Variables ?? []).Select(token => TemplateVariables.Canonical(token.Trim())).ToList();
        foreach (var issue in TemplateVariables.Validate(template.Type, new Dictionary<string, string> { ["variables"] = string.Join(" ", tokens) }, scopes))
            ModelState.AddModelError(issue.Field, issue.Message);
        if (tokens.Any(token => !TemplateVariables.Pattern.IsMatch(token)))
            ModelState.AddModelError("variables", "Cada variable va con corchetes, por ejemplo [nombre del cliente].");
        if (!ModelState.IsValid) return null;

        if (name != template.ProviderTemplateName || language != template.ProviderLanguage)
        {
            template.ProviderTemplateName = name;
            template.ProviderLanguage = language;
            template.ProviderStatus = ProviderStatuses.SinConfigurar;
            template.ProviderStatusReason = "Sincroniza con Meta para comprobar la plantilla.";
        }
        else if (template.ProviderStatus is ProviderStatuses.Aprobada or ProviderStatuses.NoCoincide)
        {
            var count = WhatsAppTemplateSync.PlaceholderCount(template.Body);
            template.ProviderStatus = count == tokens.Count ? ProviderStatuses.Aprobada : ProviderStatuses.NoCoincide;
            template.ProviderStatusReason = count == tokens.Count ? null : $"El texto de Meta tiene {count} variable(s) y en la app hay {tokens.Count}.";
        }
        if (template.ProviderStatus != ProviderStatuses.Aprobada) template.Active = false;
        return tokens;
    }
}
