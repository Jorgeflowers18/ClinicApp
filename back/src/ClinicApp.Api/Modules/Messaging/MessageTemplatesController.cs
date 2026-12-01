using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Messaging;

public record MessageChannelDto(string Code, string Name, bool InUse);

public record MessageVariableDto(string Token, string Label, string Source, string Example, string? Fallback, string Scope);

public record MessageTemplateVariableDto(int Position, string Token);

public record MessageTemplateDto(
    Guid Id, string Type, string Channel, string Name, string? Subject, string Body, bool Editable, bool Active,
    List<MessageTemplateVariableDto> Variables, DateTime UpdatedAt)
{
    public static MessageTemplateDto FromEntity(MessageTemplate template) =>
        new(template.Id, template.Type, template.Channel, template.Name, template.Subject, template.Body, template.Editable, template.Active,
            template.Variables.OrderBy(variable => variable.Position)
                .Select(variable => new MessageTemplateVariableDto(variable.Position, variable.VariableToken)).ToList(),
            template.UpdatedAt);
}

/// <summary>Todo lo que el editor necesita en una sola lectura: canales, catálogo de variables y plantillas.</summary>
public record MessageTemplatesDto(List<MessageChannelDto> Channels, List<MessageVariableDto> Variables, List<MessageTemplateDto> Templates);

/// <summary>Body de <c>PUT /api/messaging/templates/{id}</c>. El asunto solo aplica al correo.</summary>
public class MessageTemplateRequest
{
    public string? Subject { get; set; }
    public string? Body { get; set; }
    public bool Active { get; set; } = true;
}

/// <summary>
/// Las plantillas del servicio de mensajería (MSG-02): /api/messaging/templates. Reemplaza a
/// /api/notifications/template (una sola plantilla para todo).
/// </summary>
[ApiController]
[Route("api/messaging/templates")]
[RequireModule(AccessModules.Mensajeria)]
public class MessageTemplatesController(AppDbContext db, ClinicClock clock) : ControllerBase
{
    public const int SubjectMin = 3, SubjectMax = 150, BodyMin = 10, BodyMax = 2000;

    /// <summary>
    /// GET /api/messaging/templates → todas las plantillas (activas o no, editables o no), cada una con sus variables
    /// en orden; el catálogo de variables y los canales (MSG-02, P2).
    /// </summary>
    [HttpGet]
    public async Task<MessageTemplatesDto> List(CancellationToken cancellationToken)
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

    /// <summary>
    /// PUT /api/messaging/templates/{id} { subject, body, active } → la plantilla guardada, con sus variables
    /// recalculadas. Las variantes con llaves se guardan con corchetes (P8). 400: largo (P11) o una variable que no
    /// existe o no se puede usar en esta plantilla (P7). 404: no existe. 409: es de solo lectura (P3).
    /// </summary>
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<MessageTemplateDto>> Update(Guid id, MessageTemplateRequest request, CancellationToken cancellationToken)
    {
        var template = await db.MessageTemplates.Include(entry => entry.Variables).FirstOrDefaultAsync(entry => entry.Id == id, cancellationToken);
        if (template is null) return Problem(statusCode: StatusCodes.Status404NotFound, title: "Plantilla no encontrada");
        if (!template.Editable) return Problem(statusCode: StatusCodes.Status409Conflict, title: "Esta plantilla es de solo lectura.");

        var usesSubject = template.Channel == MessageChannels.Email;
        var subject = usesSubject ? TemplateVariables.Normalize(Validation.Clean(request.Subject)) : null;
        var body = TemplateVariables.Normalize(Validation.Clean(request.Body).Replace("\r\n", "\n"));

        if (subject is not null && (subject.Length < SubjectMin || subject.Length > SubjectMax))
            ModelState.AddModelError("subject", $"El asunto debe tener entre {SubjectMin} y {SubjectMax} caracteres.");
        if (body.Length < BodyMin || body.Length > BodyMax)
            ModelState.AddModelError("body", $"El mensaje debe tener entre {BodyMin} y {BodyMax} caracteres.");

        var scopes = await db.MessageVariables.AsNoTracking().ToDictionaryAsync(variable => variable.Token, variable => variable.Scope, cancellationToken);
        var fields = new Dictionary<string, string> { ["body"] = body };
        if (subject is not null) fields["subject"] = subject;
        foreach (var issue in TemplateVariables.Validate(template.Type, fields, scopes))
        {
            if (ModelState.ContainsKey(issue.Field)) continue;
            ModelState.AddModelError(issue.Field, issue.Message);
        }
        if (!ModelState.IsValid) return this.ValidationError(ModelState);

        template.Subject = subject;
        template.Body = body;
        template.Active = request.Active;
        template.UpdatedAt = clock.UtcNow;
        template.UpdatedByUserId = User.GetUserId();

        // P6: las posiciones se recalculan. Se borran primero, porque la clave es (template_id, position).
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.MessageTemplateVariables.RemoveRange(template.Variables);
        await db.SaveChangesAsync(cancellationToken);
        template.Variables = TemplateVariables.Positions(template.Id, subject, body, scopes.Keys).ToList();
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return MessageTemplateDto.FromEntity(template);
    }
}
