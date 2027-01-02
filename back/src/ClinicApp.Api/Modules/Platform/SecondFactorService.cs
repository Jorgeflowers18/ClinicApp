using System.Security.Cryptography;
using ClinicApp.Api.Common;
using ClinicApp.Api.Data;
using ClinicApp.Api.Modules.Auth;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Modules.Platform;

/// <summary>
/// El segundo factor de las cuentas de plataforma (PL-02): el pase entre la contraseña y el código, el secreto TOTP
/// (cifrado con <see cref="SecretProtector"/>), los 10 códigos de respaldo y su restablecimiento. Quien lo usa abre una
/// transacción: <see cref="OpenPassAsync"/> y <see cref="LockAsync"/> toman un candado por cuenta, para que dos
/// intentos a la vez no usen el mismo código ni se salten el límite de equivocaciones.
/// </summary>
public sealed class SecondFactorService(AppDbContext db, SecretProtector protector, TimeProvider time, TokenService tokens)
{
    public const int MaxFailures = 5;
    public const int RecoveryCodeCount = 10;

    /// <summary>Con esta cantidad o menos de códigos de respaldo sin usar, la plataforma avisa.</summary>
    public const int LowRecoveryCodes = 2;

    public const string InvalidCode = "El código no es válido";
    public const string TooManyFailures = "Demasiados códigos equivocados. Inicia sesión de nuevo";
    public const string PassExpired = "El tiempo para ingresar el código venció. Inicia sesión de nuevo";

    // Sin letras ni números que se confundan (i, l, o, 0, 1).
    private const string RecoveryAlphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    /// <summary>Un pase nuevo para el segundo paso del login. Anula el anterior y reinicia las equivocaciones. Guarda.</summary>
    public async Task<string> IssuePassAsync(User user, bool persistent, CancellationToken cancellationToken)
    {
        var passId = Guid.NewGuid();
        user.SecondFactorPassId = passId;
        user.SecondFactorFailures = 0;
        await db.SaveChangesAsync(cancellationToken);
        return tokens.CreateSecondFactorToken(user.Id, persistent, passId);
    }

    /// <summary>
    /// La cuenta y su "Recordarme" del pase, con el candado de la cuenta tomado; o null si el pase no vale, venció, no es
    /// el último o la cuenta ya no es de plataforma activa.
    /// </summary>
    public async Task<(User User, bool Persistent)?> OpenPassAsync(string token, CancellationToken cancellationToken)
    {
        if (await tokens.ReadSecondFactorTokenAsync(token) is not { } pass) return null;
        await LockAsync(pass.UserId, cancellationToken);
        var user = await db.Users.FirstOrDefaultAsync(entry => entry.Id == pass.UserId, cancellationToken);
        if (user is null || user.SecondFactorPassId != pass.PassId || !await PlatformAccounts.IsActiveAdminAsync(db, user.Id, cancellationToken))
        {
            return null;
        }
        return (user, pass.Persistent);
    }

    /// <summary>El pase ya se usó: deja de valer.</summary>
    public static void ClosePass(User user)
    {
        user.SecondFactorPassId = null;
        user.SecondFactorFailures = 0;
    }

    /// <summary>Suma una equivocación. A las <see cref="MaxFailures"/>, el pase deja de valer. Guarda y devuelve el mensaje.</summary>
    public async Task<string> FailAsync(User user, CancellationToken cancellationToken)
    {
        user.SecondFactorFailures++;
        var voided = user.SecondFactorFailures >= MaxFailures;
        if (voided) user.SecondFactorPassId = null;
        await db.SaveChangesAsync(cancellationToken);
        return voided ? TooManyFailures : InvalidCode;
    }

    /// <summary>Un secreto nuevo, pendiente de confirmar: el enlace del QR y el secreto para escribirlo a mano.</summary>
    public (string OtpAuthUri, string Secret) NewPendingSecret(User user)
    {
        var secret = Totp.ToBase32(Totp.NewSecret());
        user.TotpSecret = protector.Protect(secret);
        user.TotpEnabledAt = null;
        user.TotpLastStep = null;
        return (Totp.OtpAuthUri(user.Email, secret), secret);
    }

    /// <summary>
    /// ¿El código de la app es válido? Si lo es, guarda su paso en la cuenta (sin guardar en la base): ya no vuelve a
    /// servir. Sin secreto, o si no se puede descifrar (llaves perdidas), nunca es válido.
    /// </summary>
    public bool VerifyCode(User user, string? code)
    {
        if (protector.Unprotect(user.TotpSecret) is not { } secret) return false;
        var step = Totp.Match(Totp.FromBase32(secret), code, Totp.StepAt(time.GetUtcNow()), user.TotpLastStep);
        if (step is null) return false;
        user.TotpLastStep = step;
        return true;
    }

    /// <summary>10 códigos de respaldo nuevos; los anteriores se borran. Se muestran una sola vez. Guarda.</summary>
    public async Task<string[]> NewRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken)
    {
        await db.UserRecoveryCodes.Where(code => code.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        var codes = Enumerable.Range(0, RecoveryCodeCount).Select(_ => NewRecoveryCode()).ToArray();
        db.UserRecoveryCodes.AddRange(codes.Select(code => new UserRecoveryCode
        {
            Id = Guid.CreateVersion7(), UserId = userId, CodeHash = TokenService.Hash(NormalizeRecoveryCode(code)), CreatedAt = now,
        }));
        await db.SaveChangesAsync(cancellationToken);
        return codes;
    }

    /// <summary>Usa un código de respaldo, si es uno sin usar de la cuenta (lo marca, sin guardar en la base).</summary>
    public async Task<bool> UseRecoveryCodeAsync(Guid userId, string? code, CancellationToken cancellationToken)
    {
        var normalized = NormalizeRecoveryCode(code);
        if (normalized.Length == 0) return false;
        var hash = TokenService.Hash(normalized);
        var row = await db.UserRecoveryCodes.FirstOrDefaultAsync(entry => entry.UserId == userId && entry.CodeHash == hash && entry.UsedAt == null, cancellationToken);
        if (row is null) return false;
        row.UsedAt = time.GetUtcNow().UtcDateTime;
        return true;
    }

    public Task<int> RecoveryCodesLeftAsync(Guid userId, CancellationToken cancellationToken) =>
        db.UserRecoveryCodes.CountAsync(code => code.UserId == userId && code.UsedAt == null, cancellationToken);

    /// <summary>Borra el segundo factor de la cuenta: en el próximo ingreso se configura de nuevo. Guarda.</summary>
    public async Task ClearAsync(User user, CancellationToken cancellationToken)
    {
        user.TotpSecret = null;
        user.TotpEnabledAt = null;
        user.TotpLastStep = null;
        ClosePass(user);
        await db.UserRecoveryCodes.Where(code => code.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>El candado de la cuenta (dentro de una transacción).</summary>
    public Task LockAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({"second-factor:" + userId}))", cancellationToken);

    /// <summary>Sin guion ni espacios, en minúsculas: <c>ABCD-EFGH</c> y <c>abcdefgh</c> son el mismo código.</summary>
    public static string NormalizeRecoveryCode(string? code) =>
        new string((code ?? "").Where(char.IsAsciiLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static string NewRecoveryCode()
    {
        var characters = Enumerable.Range(0, 8).Select(_ => RecoveryAlphabet[RandomNumberGenerator.GetInt32(RecoveryAlphabet.Length)]).ToArray();
        return $"{new string(characters, 0, 4)}-{new string(characters, 4, 4)}";
    }
}
