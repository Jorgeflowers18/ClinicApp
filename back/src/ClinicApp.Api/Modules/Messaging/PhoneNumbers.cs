using System.Text.RegularExpressions;

namespace ClinicApp.Api.Modules.Messaging;

/// <summary>
/// El número de WhatsApp de un paciente, en formato internacional (MSG-03, W4), sin cambiar sus datos. El front tiene
/// la misma regla en <c>shared/lib/phone.ts</c>.
/// </summary>
public static partial class PhoneNumbers
{
    [GeneratedRegex(@"[\s\-().]")]
    private static partial Regex Separators();

    [GeneratedRegex(@"^\d+$")]
    private static partial Regex Digits();

    /// <summary>
    /// <list type="bullet">
    /// <item><c>09XXXXXXXX</c>, <c>9XXXXXXXX</c>, <c>+593 9…</c>, <c>593 9…</c> (y <c>+593 09…</c>) → <c>+5939XXXXXXXX</c>;</item>
    /// <item><c>+&lt;país&gt;…</c> de otro país, con 8 a 15 dígitos → tal cual, sin separadores;</item>
    /// <item>los fijos (<c>02…</c> a <c>07…</c>) y todo lo demás → <c>null</c>: no es un celular.</item>
    /// </list>
    /// </summary>
    public static string? ToWhatsApp(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var value = Separators().Replace(phone.Trim(), "");
        var international = value.StartsWith('+');
        var digits = international ? value[1..] : value;
        if (!Digits().IsMatch(digits)) return null;

        if (digits.StartsWith("593"))
        {
            var national = digits[3..];
            if (national.StartsWith('0')) national = national[1..];
            return national.Length == 9 && national.StartsWith('9') ? $"+593{national}" : null;
        }
        if (international) return digits.Length is >= 8 and <= 15 ? $"+{digits}" : null;
        if (digits.Length == 10 && digits.StartsWith("09")) return $"+593{digits[1..]}";
        if (digits.Length == 9 && digits.StartsWith('9')) return $"+593{digits}";
        return null;
    }
}
