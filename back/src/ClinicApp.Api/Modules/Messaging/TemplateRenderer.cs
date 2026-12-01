using System.Globalization;
using System.Text.RegularExpressions;
using ClinicApp.Api.Common;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// Arma el texto reemplazando las variables de la plantilla (<c>[nombre del cliente]</c>…). Fecha y hora en la zona
/// horaria de la clínica: "12 de septiembre" y "10:00 am".
/// </summary>
public static class TemplateRenderer
{
    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-EC");

    // Una sola pasada: un valor (por ejemplo, el nombre de un paciente) nunca se interpreta como otra variable.
    private static readonly Regex Variables = new(@"\[[^\[\]\r\n]+\]", RegexOptions.Compiled);

    public const string PatientName = "[nombre del cliente]";
    public const string ClinicName = "[nombre de la clínica]";
    public const string AppointmentDate = "[fecha de la cita]";
    public const string AppointmentTime = "[hora de la cita]";
    public const string Professional = "[profesional]";
    public const string PreviousDate = "[fecha anterior]";
    public const string PreviousTime = "[hora anterior]";
    public const string UserName = "[nombre del usuario]";
    public const string Link = "[enlace]";
    public const string Validity = "[vigencia]";

    /// <summary>Reemplaza las variables que tienen valor; las desconocidas quedan tal cual.</summary>
    public static string Render(string template, IReadOnlyDictionary<string, string> values) =>
        Variables.Replace(template, match => values.TryGetValue(match.Value, out var value) ? value : match.Value);

    /// <summary>Los valores de una cita. Con <paramref name="previousStartUtc"/>, también la fecha y hora anteriores.</summary>
    public static Dictionary<string, string> AppointmentValues(
        string patientName, string clinicName, DateTime startUtc, string professionalName, ClinicClock clock, DateTime? previousStartUtc = null)
    {
        var start = clock.ToLocal(startUtc);
        var values = new Dictionary<string, string>
        {
            [PatientName] = patientName,
            [ClinicName] = clinicName,
            [AppointmentDate] = FormatDate(start),
            [AppointmentTime] = FormatTime(start),
            [Professional] = professionalName,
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
