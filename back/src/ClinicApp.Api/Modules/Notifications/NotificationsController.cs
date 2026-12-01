using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Notifications;

public record NotificationTemplateDto(Guid Id, string Message, DateTime UpdatedAt);

public class NotificationTemplateRequest
{
    [Required(ErrorMessage = "El mensaje debe tener al menos 10 caracteres")]
    [MaxLength(1000, ErrorMessage = "Máximo 1000 caracteres")]
    public string Message { get; set; } = "";
}

/// <summary>
/// La plantilla única de los avisos de citas: /api/notifications/template. Es lo último de /api/notifications: el
/// historial pasó a /api/messaging/messages (MSG-01, C16), y MSG-02 reemplaza esto por /api/messaging/templates.
/// </summary>
[ApiController]
[Route("api/notifications")]
[RequireModule(AccessModules.Mensajeria)]
public class NotificationsController(AppDbContext db, ClinicClock clock) : ControllerBase
{
    /// <summary>GET /api/notifications/template</summary>
    [HttpGet("template")]
    public async Task<NotificationTemplateDto> GetTemplate(CancellationToken cancellationToken)
    {
        var template = await db.NotificationTemplates.AsNoTracking().FirstAsync(cancellationToken);
        return new NotificationTemplateDto(template.Id, template.Message, template.UpdatedAt);
    }

    /// <summary>PUT /api/notifications/template { message } → la plantilla guardada.</summary>
    [HttpPut("template")]
    public async Task<ActionResult<NotificationTemplateDto>> UpdateTemplate(NotificationTemplateRequest request, CancellationToken cancellationToken)
    {
        var message = request.Message.Trim();
        if (message.Length < 10)
        {
            ModelState.AddModelError("message", "El mensaje debe tener al menos 10 caracteres");
            return this.ValidationError(ModelState);
        }

        var template = await db.NotificationTemplates.FirstAsync(cancellationToken);
        template.Message = message;
        template.UpdatedAt = clock.UtcNow;
        template.UpdatedByUserId = User.GetUserId();
        await db.SaveChangesAsync(cancellationToken);

        return new NotificationTemplateDto(template.Id, template.Message, template.UpdatedAt);
    }
}
