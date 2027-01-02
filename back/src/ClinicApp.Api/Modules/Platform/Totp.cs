using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>
/// Los códigos de 6 dígitos de una app autenticadora (TOTP, RFC 6238, con HMAC-SHA1 y pasos de 30 segundos), para el
/// segundo factor de las cuentas de plataforma (PL-02). No usa ningún servicio externo: el teléfono y el servidor
/// calculan el mismo código con el secreto compartido y la hora. Sirve cualquier app (Google Authenticator, Microsoft
/// Authenticator, 1Password, Aegis…), sin cuenta en ellas.
/// </summary>
public static class Totp
{
    public const int StepSeconds = 30;
    public const int Digits = 6;

    /// <summary>El emisor que muestra la app autenticadora.</summary>
    public const string Issuer = "ClinicApp (VALO)";

    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>Un secreto nuevo de 160 bits (el largo que recomienda el RFC 4226 para SHA-1).</summary>
    public static byte[] NewSecret() => RandomNumberGenerator.GetBytes(20);

    /// <summary>El paso de tiempo (cada 30 segundos desde 1970) de un instante.</summary>
    public static long StepAt(DateTimeOffset now) => now.ToUnixTimeSeconds() / StepSeconds;

    /// <summary>El código de un paso, con <paramref name="digits"/> dígitos (6 en la app; 8 en los vectores del RFC).</summary>
    public static string Code(byte[] key, long step, int digits = Digits)
    {
        Span<byte> message = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(message, step);
        var hash = HMACSHA1.HashData(key, message);
        var offset = hash[^1] & 0x0f;
        var binary = ((hash[offset] & 0x7f) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
        var modulus = (int)Math.Pow(10, digits);
        return (binary % modulus).ToString(new string('0', digits));
    }

    /// <summary>
    /// El paso con el que coincide el código, o null. Acepta el paso actual, el anterior y el siguiente (el reloj del
    /// teléfono puede estar un poco corrido), pero nunca uno igual o anterior a <paramref name="lastUsedStep"/>: un
    /// código no sirve dos veces. Compara en tiempo constante.
    /// </summary>
    public static long? Match(byte[] key, string? code, long currentStep, long? lastUsedStep)
    {
        var digits = new string((code ?? "").Where(char.IsAsciiDigit).ToArray());
        if (digits.Length != Digits) return null;
        var given = Encoding.ASCII.GetBytes(digits);
        for (var step = currentStep - 1; step <= currentStep + 1; step++)
        {
            if (lastUsedStep is { } last && step <= last) continue;
            if (CryptographicOperations.FixedTimeEquals(given, Encoding.ASCII.GetBytes(Code(key, step)))) return step;
        }
        return null;
    }

    /// <summary>
    /// El enlace <c>otpauth://</c> que el front muestra como código QR (generado en el navegador: nunca con un sitio web
    /// de QR, que vería el secreto).
    /// </summary>
    public static string OtpAuthUri(string account, string base32Secret) =>
        $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(account)}" +
        $"?secret={base32Secret}&issuer={Uri.EscapeDataString(Issuer)}&algorithm=SHA1&digits={Digits}&period={StepSeconds}";

    /// <summary>Base32 (RFC 4648) sin relleno: así se escribe el secreto a mano en la app.</summary>
    public static string ToBase32(byte[] data)
    {
        var output = new StringBuilder((data.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var value in data)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                output.Append(Base32Alphabet[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) output.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        return output.ToString();
    }

    public static byte[] FromBase32(string text)
    {
        var clean = text.Replace(" ", "").Replace("-", "").TrimEnd('=').ToUpperInvariant();
        var output = new List<byte>(clean.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var character in clean)
        {
            var value = Base32Alphabet.IndexOf(character);
            if (value < 0) throw new FormatException("El secreto no es Base32.");
            buffer = (buffer << 5) | value;
            bits += 5;
            if (bits >= 8)
            {
                output.Add((byte)((buffer >> (bits - 8)) & 0xff));
                bits -= 8;
            }
        }
        return [.. output];
    }
}
