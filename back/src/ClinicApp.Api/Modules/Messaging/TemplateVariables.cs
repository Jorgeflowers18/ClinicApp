using System.Text.RegularExpressions;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>Un problema de una plantilla al guardarla: el campo (<c>subject</c> o <c>body</c>) y el mensaje.</summary>
public sealed record TemplateIssue(string Field, string Message);

/// <summary>
/// Las variables dentro del texto de una plantilla (MSG-02): cuáles usa y en qué orden (P6), las variantes con llaves
/// (P8) y la validación contra el catálogo <c>message_variables</c> (P7).
/// </summary>
public static class TemplateVariables
{
    /// <summary>Una variable con corchetes (<c>[profesional]</c>) o con llaves (<c>{profesional}</c>).</summary>
    public static readonly Regex Pattern = new(@"\[[^\[\]\r\n]+\]|\{[^{}\r\n]+\}", RegexOptions.Compiled);

    /// <summary>
    /// P8: las variantes con llaves que ofrecía el editor antes de MSG-02. Se aceptan al enviar (por si una plantilla
    /// vieja las tiene), y al guardar se convierten a la forma con corchetes.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Aliases = new Dictionary<string, string>
    {
        ["{nombre_paciente}"] = TemplateRenderer.PatientName,
        ["{nombre_institucion}"] = TemplateRenderer.ClinicName,
        ["{fecha_cita}"] = TemplateRenderer.AppointmentDate,
        ["{hora_cita}"] = TemplateRenderer.AppointmentTime,
        ["{profesional}"] = TemplateRenderer.Professional,
        ["{especialidad}"] = TemplateRenderer.Specialty,
        ["{tratamiento}"] = TemplateRenderer.Treatment,
        ["{consultorio}"] = TemplateRenderer.Room,
        ["{sede}"] = TemplateRenderer.Branch,
        ["{direccion_sede}"] = TemplateRenderer.BranchAddress,
    };

    /// <summary>La forma con corchetes de una variable (la misma, si no es una variante con llaves).</summary>
    public static string Canonical(string token) => Aliases.TryGetValue(token, out var canonical) ? canonical : token;

    /// <summary>El texto con las variantes con llaves convertidas a corchetes.</summary>
    public static string Normalize(string text) => Pattern.Replace(text, match => Canonical(match.Value));

    /// <summary>
    /// P6: las variables del catálogo que usa la plantilla, sin repetir, en el orden en que aparecen (primero el
    /// asunto, después el cuerpo). La posición empieza en 1.
    /// </summary>
    public static IEnumerable<MessageTemplateVariable> Positions(Guid templateId, string? subject, string body, IEnumerable<string> catalog)
    {
        var known = catalog.ToHashSet();
        return Pattern.Matches($"{subject}\n{body}")
            .Select(match => Canonical(match.Value))
            .Where(known.Contains)
            .Distinct()
            .Select((token, index) => new MessageTemplateVariable { TemplateId = templateId, Position = index + 1, VariableToken = token });
    }

    /// <summary>
    /// P7: cada variable del texto debe existir en el catálogo y poder usarse en una plantilla del tipo
    /// <paramref name="type"/>. Devuelve el primer problema de cada campo.
    /// </summary>
    public static List<TemplateIssue> Validate(string type, IReadOnlyDictionary<string, string> fields, IReadOnlyDictionary<string, string> scopes)
    {
        var issues = new List<TemplateIssue>();
        foreach (var (field, text) in fields)
        {
            foreach (Match match in Pattern.Matches(text))
            {
                var token = Canonical(match.Value);
                if (!scopes.TryGetValue(token, out var scope))
                {
                    issues.Add(new TemplateIssue(field, $"La variable {match.Value} no existe. Usa las variables del editor."));
                    break;
                }
                if (!VariableScopes.Allows(scope, type))
                {
                    issues.Add(new TemplateIssue(field, $"La variable {token} no se puede usar en esta plantilla."));
                    break;
                }
            }
        }
        return issues;
    }
}
