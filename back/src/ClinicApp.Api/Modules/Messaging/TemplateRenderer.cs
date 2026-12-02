using System.Globalization;
using ClinicApp.Api.Common;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Arma el texto reemplazando las variables de la plantilla (<c>[nombre del cliente]</c>…). Fecha y hora en la zona
/// horaria de la clínica: "12 de septiembre" y "10:00 am". Las variables y su texto de respaldo están en
/// <c>message_variables</c> (MSG-02, P5).
/// </summary>
public static class TemplateRenderer
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-EC");

    public const string ClinicName = "[nombre de la clínica]";
    public const string PatientName = "[nombre del cliente]";
    public const string AppointmentDate = "[fecha de la cita]";
    public const string AppointmentTime = "[hora de la cita]";
    public const string Professional = "[profesional]";
    public const string Specialty = "[especialidad]";
    public const string Room = "[consultorio]";
    public const string Treatment = "[tratamiento]";
    public const string PreviousDate = "[fecha anterior]";
    public const string PreviousTime = "[hora anterior]";
    public const string UserName = "[nombre del usuario]";
    public const string Link = "[enlace]";
    public const string Validity = "[vigencia]";
    public const string Branch = "[sede]";
    public const string BranchAddress = "[dirección de la sede]";

    /// <summary>
    /// Reemplaza cada variable, en una sola pasada (un valor nunca se interpreta como otra variable). Las variantes
    /// con llaves (MSG-02, P8) valen igual que su forma con corchetes. Si el valor falta o está vacío, va el texto de
    /// respaldo de <paramref name="fallbacks"/>; una variable sin valor ni respaldo queda tal cual.
    /// </summary>
    public static string Render(string template, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string>? fallbacks = null) =>
        TemplateVariables.Pattern.Replace(template, match =>
        {
            var token = TemplateVariables.Canonical(match.Value);
            var hasValue = values.TryGetValue(token, out var value);
            if (hasValue && !string.IsNullOrWhiteSpace(value)) return value!;
            if (fallbacks?.TryGetValue(token, out var fallback) == true) return fallback;
            return hasValue ? value! : match.Value;
        });

    /// <summary>
    /// Los valores de una cita. Con <paramref name="previousStartUtc"/>, también la fecha y hora anteriores. La
    /// especialidad, el consultorio y el tratamiento pueden faltar: se usa su texto de respaldo.
    /// </summary>
    public static Dictionary<string, string> AppointmentValues(
        string patientName, string clinicName, DateTime startUtc, string professionalName, ClinicClock clock, DateTime? previousStartUtc = null,
        string? specialty = null, string? room = null, string? treatment = null, string? branch = null, string? branchAddress = null)
    {
        var start = clock.ToLocal(startUtc);
        var values = new Dictionary<string, string>
        {
            [PatientName] = patientName,
            [ClinicName] = clinicName,
            [AppointmentDate] = FormatDate(start),
            [AppointmentTime] = FormatTime(start),
            [Professional] = professionalName,
            [Specialty] = specialty ?? "",
            [Room] = room ?? "",
            [Treatment] = treatment ?? "",
            [Branch] = branch ?? "",
            [BranchAddress] = branchAddress ?? "",
        };
        if (previousStartUtc is { } previousUtc)
        {
            var previous = clock.ToLocal(previousUtc);
            values[PreviousDate] = FormatDate(previous);
            values[PreviousTime] = FormatTime(previous);
        }
        return values;
    }

    /// <summary>"12 de septiembre".</summary>
    public static string FormatDate(DateTime local) => $"{local.Day} de {Spanish.DateTimeFormat.GetMonthName(local.Month)}";

    /// <summary>"10:00 am" / "3:30 pm".</summary>
    public static string FormatTime(DateTime local)
    {
        var hour = local.Hour % 12 == 0 ? 12 : local.Hour % 12;
        return $"{hour}:{local.Minute:D2} {(local.Hour < 12 ? "am" : "pm")}";
    }

    /// <summary>Hasta 2 horas en minutos ("60 minutos"); desde ahí, en horas ("72 horas").</summary>
    public static string FormatDuration(TimeSpan duration)
    {
        if (duration.TotalMinutes <= 120) return Plural((int)Math.Round(duration.TotalMinutes), "minuto");
        return Plural((int)Math.Round(duration.TotalHours), "hora");

        static string Plural(int count, string unit) => count == 1 ? $"1 {unit}" : $"{count} {unit}s";
    }
}
