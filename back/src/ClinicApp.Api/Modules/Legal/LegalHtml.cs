using AngleSharp.Css.Dom;
using AngleSharp.Dom;
using Ganss.Xss;

namespace ClinicApp.Api.Modules.Legal;

/// <summary>
/// La limpieza del HTML de los textos legales (PL-03 § 3), con una lista de lo permitido. Se muestran en páginas
/// públicas, así que un <c>&lt;script&gt;</c> sería una falla de XSS. Se limpia al guardar; el front lo vuelve a
/// limpiar al mostrarlo.
/// <list type="bullet">
/// <item><b>Etiquetas:</b> títulos h1–h4, párrafos, listas, énfasis, enlaces, citas y tablas simples.</item>
/// <item><b>Atributos:</b> solo <c>href</c> en los enlaces, con <c>https:</c> o <c>mailto:</c>. Cada enlace sale con
/// <c>target="_blank"</c> y <c>rel="noopener noreferrer"</c>.</item>
/// <item><b>Lo demás se quita.</b> Las etiquetas no permitidas dejan su texto (un <c>&lt;div&gt;</c> o un
/// <c>&lt;span&gt;</c> pegado desde Word), salvo las que son código o contenido incrustado (<c>script</c>,
/// <c>style</c>, <c>iframe</c>, <c>svg</c>…), que se quitan con todo lo que tienen adentro.</item>
/// </list>
/// </summary>
public static class LegalHtml
{
    private static readonly string[] Tags =
        ["h1", "h2", "h3", "h4", "p", "br", "ul", "ol", "li", "strong", "em", "u", "a", "blockquote", "table", "thead", "tbody", "tr", "th", "td"];

    /// <summary>Etiquetas que se quitan con su contenido: no es texto para leer.</summary>
    private static readonly HashSet<string> DropWithContent = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "style", "iframe", "frame", "frameset", "object", "embed", "applet", "noscript", "template", "svg", "math",
        "textarea", "select", "option", "button", "form", "input", "head", "title", "meta", "link", "base", "video", "audio", "canvas",
    };

    private static readonly HtmlSanitizer Sanitizer = Create();

    /// <summary>El HTML limpio, sin espacios al inicio ni al final.</summary>
    public static string Clean(string? html) => string.IsNullOrWhiteSpace(html) ? "" : Sanitizer.Sanitize(html).Trim();

    /// <summary>¿Queda texto para leer después de limpiarlo? (Un HTML que solo era un script queda vacío.)</summary>
    public static bool HasText(string cleanHtml) =>
        !string.IsNullOrWhiteSpace(System.Text.RegularExpressions.Regex.Replace(cleanHtml, "<[^>]*>", " ").Replace("&nbsp;", " "));

    private static HtmlSanitizer Create()
    {
        var sanitizer = new HtmlSanitizer(new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(Tags, StringComparer.OrdinalIgnoreCase),
            AllowedAttributes = new HashSet<string>(["href"], StringComparer.OrdinalIgnoreCase),
            AllowedSchemes = new HashSet<string>(["https", "mailto"], StringComparer.OrdinalIgnoreCase),
            UriAttributes = new HashSet<string>(["href"], StringComparer.OrdinalIgnoreCase),
            AllowedCssProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            AllowedAtRules = new HashSet<CssRuleType>(),
        })
        {
            KeepChildNodes = true,
            AllowDataAttributes = false,
        };

        // Antes de quitar una etiqueta de código o incrustada, se vacía: así no deja su contenido como texto.
        sanitizer.RemovingTag += (_, args) =>
        {
            if (DropWithContent.Contains(args.Tag.LocalName)) args.Tag.InnerHtml = "";
        };
        // El href de un enlace solo con https: o mailto: (uno relativo o sin esquema también se quita).
        sanitizer.PostProcessNode += (_, args) =>
        {
            if (args.Node is not IElement { LocalName: "a" } anchor) return;
            var href = anchor.GetAttribute("href");
            if (href is null || !(href.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)))
            {
                anchor.RemoveAttribute("href");
                return;
            }
            anchor.SetAttribute("target", "_blank");
            anchor.SetAttribute("rel", "noopener noreferrer");
        };
        return sanitizer;
    }
}
