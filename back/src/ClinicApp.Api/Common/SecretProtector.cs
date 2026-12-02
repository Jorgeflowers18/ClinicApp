using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace ClinicApp.Api.Common;

/// <summary>
/// Cifra y descifra los secretos que se guardan en la base (MC-04 D1): la clave SMTP, el token de Meta, la clave
/// secreta de la app y el token del webhook de cada clínica. Usa ASP.NET Data Protection, con las llaves en
/// <c>DataProtection:KeysPath</c> (D8). <b>Si se pierden las llaves, hay que volver a cargar los secretos.</b>
/// </summary>
public sealed class SecretProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("ClinicApp.Messaging.Secrets.v1");

    public string Protect(string secret) => _protector.Protect(secret);

    /// <summary>El secreto, o null si no hay o no se puede descifrar (llaves perdidas o cambiadas).</summary>
    public string? Unprotect(string? protectedSecret)
    {
        if (string.IsNullOrEmpty(protectedSecret)) return null;
        try
        {
            return _protector.Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>Los últimos 4 caracteres, para reconocerlo sin mostrarlo (<c>…a1b2</c>).</summary>
    public static string? Hint(string? secret) => string.IsNullOrEmpty(secret) ? null : "…" + (secret.Length <= 4 ? secret : secret[^4..]);

    /// <summary>Un valor aleatorio para URL (la clave del webhook, el token de verificación).</summary>
    public static string Random(int bytes) =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(bytes)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
