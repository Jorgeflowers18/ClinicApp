using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Common;

namespace ClinicApp.Api.Modules.Legal;

/// <summary>Una versión publicada, para leerla (<c>/terminos</c>, <c>/privacidad</c>, la aceptación y los avisos).</summary>
public record LegalDocumentPublicDto(
    Guid Id, string Kind, string Version, string Title, string ContentHtml, string ChangeSummary, DateOnly EffectiveFrom);

/// <summary>
/// Lo que el admin de la clínica tiene pendiente de una versión (PL-03 § 4):
/// <list type="bullet">
/// <item><see cref="RequiresAcceptance"/>: la tiene que aceptar (la primera vez de la clínica, o una versión que lo
/// pide).</item>
/// <item><see cref="Blocking"/>: ya rige y no está aceptada: no sigue hasta aceptarla.</item>
/// <item><see cref="Notice"/>: tiene un aviso sin cerrar.</item>
/// </list>
/// </summary>
public record LegalPendingDto(
    Guid Id, string Kind, string Version, string Title, string ContentHtml, string ChangeSummary, DateOnly EffectiveFrom,
    bool RequiresAcceptance, bool Blocking, bool Notice);

/// <summary>Una versión en la lista de "Textos legales" de la plataforma.</summary>
public record LegalDocumentSummaryDto(
    Guid Id, string Kind, string Version, string Title, string ChangeSummary, DateOnly EffectiveFrom, string? NoticeMode,
    string Status, bool InForce, DateTime CreatedAt, DateTime UpdatedAt, DateTime? PublishedAt, string? PublishedByName,
    int Notified, int Seen, int Accepted);

/// <summary>Una versión con su texto, para editar el borrador o leer la publicada.</summary>
public record LegalDocumentDetailDto(LegalDocumentSummaryDto Document, string ContentHtml);

/// <summary>La versión publicada y a cuántos admins se les avisó.</summary>
public record LegalPublishedDto(LegalDocumentSummaryDto Document, int Notified);

/// <summary>El HTML como se va a ver, ya limpio. <see cref="Changed"/>: la limpieza quitó algo.</summary>
public record LegalPreviewDto(string ContentHtml, bool Changed);

public class LegalDocumentRequest
{
    [Required(ErrorMessage = "Elige el tipo de texto")]
    [AllowedValues(LegalKinds.TerminosUso, LegalKinds.PoliticaPrivacidad, ErrorMessage = "Elige un tipo válido")]
    public string Kind { get; set; } = "";

    [Required(ErrorMessage = "Ingresa la versión")]
    [MaxLength(LegalRules.VersionMaxLength, ErrorMessage = "La versión no puede tener más de 40 caracteres")]
    public string Version { get; set; } = "";

    [Required(ErrorMessage = "Ingresa el título")]
    [MaxLength(LegalRules.TitleMaxLength, ErrorMessage = "El título no puede tener más de 200 caracteres")]
    public string Title { get; set; } = "";

    [Required(ErrorMessage = "Ingresa el texto")]
    [MaxLength(LegalRules.ContentMaxLength, ErrorMessage = "El texto es demasiado largo")]
    public string ContentHtml { get; set; } = "";

    [MaxLength(LegalRules.ChangeSummaryMaxLength, ErrorMessage = "El resumen no puede tener más de 2000 caracteres")]
    public string? ChangeSummary { get; set; }

    [Required(ErrorMessage = "Ingresa desde cuándo rige")]
    [IsoDate]
    public string EffectiveFrom { get; set; } = "";

    /// <summary>⚖️ Sin valor por defecto: se elige en cada versión nueva. Se puede dejar vacío en el borrador.</summary>
    [AllowedValues(null, LegalNoticeModes.SoloAviso, LegalNoticeModes.RequiereAceptacion, ErrorMessage = "Elige un modo válido")]
    public string? NoticeMode { get; set; }
}

public class LegalPreviewRequest
{
    [Required(ErrorMessage = "Ingresa el texto")]
    [MaxLength(LegalRules.ContentMaxLength, ErrorMessage = "El texto es demasiado largo")]
    public string ContentHtml { get; set; } = "";
}
