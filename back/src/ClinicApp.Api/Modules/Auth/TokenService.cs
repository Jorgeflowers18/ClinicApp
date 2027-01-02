using System.Buffers.Text;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>Crea los access tokens (JWT) y los tokens opacos (refresh y recuperación de contraseña).</summary>
public sealed class TokenService(AuthOptions options)
{
    private readonly JsonWebTokenHandler _handler = new();

    /// <summary>
    /// JWT firmado con el id, correo y nombre del usuario, y lo de su ficha en la clínica de la sesión: la clínica
    /// (claim <c>institution_id</c>, MC-01), el rol base y los módulos (claim <c>modules</c>, separados por espacios;
    /// ADM-03). Devuelve también su vida en segundos.
    /// </summary>
    public (string Token, int ExpiresIn) CreateAccessToken(User user, Staff.StaffMember member, IEnumerable<string> modules, IEnumerable<Guid> branchIds)
    {
        var now = DateTime.UtcNow;
        var lifetime = TimeSpan.FromMinutes(options.AccessTokenMinutes);

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(lifetime),
            Subject = new ClaimsIdentity(
            [
                new Claim(AuthClaims.UserId, user.Id.ToString()),
                new Claim(AuthClaims.Email, user.Email),
                new Claim(AuthClaims.Name, user.Name),
                new Claim(AuthClaims.Role, member.Role),
                new Claim(Common.Tenancy.TenantContext.Claim, member.InstitutionId.ToString()),
                // MC-03 D11: el alcance, sus sedes y su profesional.
                new Claim(Common.Tenancy.TenantContext.ScopeClaim, member.Scope),
                new Claim(Common.Tenancy.TenantContext.BranchesClaim, string.Join(' ', branchIds)),
                new Claim(Common.Tenancy.TenantContext.ProfessionalClaim, member.ProfessionalId?.ToString() ?? ""),
                // Siempre presente, aunque esté vacío: así se distingue de un token anterior a ADM-03.
                new Claim(Common.ModuleAuthorization.Claim, string.Join(' ', modules)),
            ]),
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        };

        return (_handler.CreateToken(descriptor), (int)lifetime.TotalSeconds);
    }

    /// <summary>
    /// JWT de una sesión de plataforma (PL-01 § 3): el id, el correo, el nombre y el claim <c>platform</c>. No lleva
    /// clínica, rol, alcance ni sedes, y sus módulos van vacíos: fuera de la plataforma no puede usar nada.
    /// </summary>
    public (string Token, int ExpiresIn) CreatePlatformAccessToken(User user)
    {
        var now = DateTime.UtcNow;
        var lifetime = TimeSpan.FromMinutes(options.AccessTokenMinutes);
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.Add(lifetime),
            Subject = new ClaimsIdentity(
            [
                new Claim(AuthClaims.UserId, user.Id.ToString()),
                new Claim(AuthClaims.Email, user.Email),
                new Claim(AuthClaims.Name, user.Name),
                new Claim(Platform.PlatformClaims.Platform, "1"),
                new Claim(Common.ModuleAuthorization.Claim, ""),
            ]),
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        });
        return (token, (int)lifetime.TotalSeconds);
    }

    /// <summary>
    /// El pase para elegir la clínica (MC-01 D8): un JWT de <see cref="AuthOptions.SelectionTokenMinutes"/> minutos con
    /// otra audiencia, solo con la persona y su "Recordarme". No sirve como token de acceso.
    /// </summary>
    public string CreateSelectionToken(Guid userId, bool persistent)
    {
        var now = DateTime.UtcNow;
        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.SelectionAudience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(options.SelectionTokenMinutes),
            Subject = new ClaimsIdentity([new Claim(AuthClaims.UserId, userId.ToString()), new Claim("persistent", persistent ? "1" : "0")]),
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        });
    }

    /// <summary>La persona y su "Recordarme" del pase, o null si no es válido o venció.</summary>
    public async Task<(Guid UserId, bool Persistent)?> ReadSelectionTokenAsync(string token)
    {
        var result = await _handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.SelectionAudience,
            IssuerSigningKey = options.GetSigningKey(),
            ClockSkew = TimeSpan.Zero,
        });
        if (!result.IsValid || !result.Claims.TryGetValue(AuthClaims.UserId, out var subject) || !Guid.TryParse(subject?.ToString(), out var userId)) return null;
        return (userId, result.Claims.TryGetValue("persistent", out var persistent) && persistent?.ToString() == "1");
    }

    /// <summary>
    /// El pase del segundo factor (PL-02): un JWT de <see cref="AuthOptions.SecondFactorTokenMinutes"/> minutos con su
    /// propia audiencia, con la persona, su "Recordarme" y el id del pase. Solo vale el último que se emitió
    /// (<see cref="User.SecondFactorPassId"/>); eso lo comprueba quien lo lee contra la base.
    /// </summary>
    public string CreateSecondFactorToken(Guid userId, bool persistent, Guid passId)
    {
        var now = DateTime.UtcNow;
        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = options.Issuer,
            Audience = options.SecondFactorAudience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(options.SecondFactorTokenMinutes),
            Subject = new ClaimsIdentity(
            [
                new Claim(AuthClaims.UserId, userId.ToString()),
                new Claim("persistent", persistent ? "1" : "0"),
                new Claim("pass", passId.ToString()),
            ]),
            SigningCredentials = new SigningCredentials(options.GetSigningKey(), SecurityAlgorithms.HmacSha256),
        });
    }

    /// <summary>La persona, su "Recordarme" y el id del pase del segundo factor, o null si no es válido o venció.</summary>
    public async Task<(Guid UserId, bool Persistent, Guid PassId)?> ReadSecondFactorTokenAsync(string token)
    {
        var result = await _handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = options.Issuer,
            ValidAudience = options.SecondFactorAudience,
            IssuerSigningKey = options.GetSigningKey(),
            ClockSkew = TimeSpan.Zero,
        });
        if (!result.IsValid
            || !result.Claims.TryGetValue(AuthClaims.UserId, out var subject) || !Guid.TryParse(subject?.ToString(), out var userId)
            || !result.Claims.TryGetValue("pass", out var pass) || !Guid.TryParse(pass?.ToString(), out var passId)) return null;
        return (userId, result.Claims.TryGetValue("persistent", out var persistent) && persistent?.ToString() == "1", passId);
    }

    /// <summary>Token aleatorio de 256 bits, seguro para usar en una cookie o en una URL.</summary>
    public static string NewOpaqueToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Hash SHA-256 en hexadecimal (64 caracteres). Es lo único que se guarda en la base.</summary>
    public static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}

/// <summary>Nombres de los claims dentro del JWT (nombres cortos estándar, sin el mapeo de Microsoft).</summary>
public static class AuthClaims
{
    public const string UserId = "sub";
    public const string Email = "email";
    public const string Name = "name";
    public const string Role = "role";

    /// <summary>Id del usuario autenticado, o <c>null</c> si el token no lo trae.</summary>
    public static Guid? GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(UserId), out var id) ? id : null;
}
