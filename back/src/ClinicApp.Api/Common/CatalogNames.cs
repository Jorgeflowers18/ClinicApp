using System.Globalization;
using System.Text;

namespace ClinicApp.Api.Common;

/// <summary>
/// Nombres de catálogos que no se pueden repetir sin distinguir mayúsculas ni tildes ("Ortodoncia" = "ortodóncia").
/// Es la misma regla que <c>normalizedCatalogName</c> del frontend. Se guarda en una columna <c>normalized_name</c>
/// con índice único, así no hace falta la extensión <c>unaccent</c> para comparar.
/// </summary>
public static class CatalogNames
{
    /// <summary>Sin espacios al inicio ni al final, espacios internos simples, sin tildes y en minúsculas.</summary>
    public static string Normalize(string name)
    {
        var decomposed = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark) builder.Append(character);
        }
        return builder.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}
