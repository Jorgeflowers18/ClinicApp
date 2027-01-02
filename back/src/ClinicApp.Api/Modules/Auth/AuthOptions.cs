using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Sección "Auth" de la configuración. La clave de firma (<c>Auth:SigningKey</c>) es un secreto:
/// en desarrollo está en appsettings.Development.json y en producción va en la variable de entorno
/// <c>Auth__SigningKey</c>.
/// </summary>
public sealed class AuthOptions
{
    public const string Section = "Auth";

    public string Issuer { get; init; } = "clinicapp";
    public string Audience { get; init; } = "clinicapp";

    /// <summary>Clave HMAC para firmar los JWT. Mínimo 32 caracteres, aleatoria.</summary>
    public string SigningKey { get; init; } = "";

    /// <summary>Vida del access token. Corta: si alguien lo roba, deja de servir pronto.</summary>
    public int AccessTokenMinutes { get; init; } = 15;

    /// <summary>Vida de la sesión sin actividad con "Recordarme". Cada renovación la extiende.</summary>
    public int RefreshTokenDays { get; init; } = 7;

    /// <summary>
    /// Vida de la sesión sin actividad sin "Recordarme". Además la cookie es de sesión: se borra al cerrar el
    /// navegador. Pensado para equipos compartidos (recepción, consultorios).
    /// </summary>
    public int SessionRefreshHours { get; init; } = 12;

    /// <summary>Vida del enlace de recuperación de contraseña.</summary>
    public int PasswordResetMinutes { get; init; } = 60;

    /// <summary>
    /// Vida del enlace que genera el admin (cuenta nueva o "Generar enlace nuevo"). Más larga que la de
    /// recuperación: el admin se lo pasa a la persona por su cuenta.
    /// </summary>
    public int InvitationHours { get; init; } = 72;

    /// <summary>Vida del pase para elegir la clínica después del login (MC-01 D8).</summary>
    public int SelectionTokenMinutes { get; init; } = 5;

    /// <summary>Audiencia del pase: distinta de <see cref="Audience"/>, así no sirve como token de acceso.</summary>
    public string SelectionAudience => Audience + "-select";

    /// <summary>Vida del pase para el segundo factor de la plataforma (PL-02).</summary>
    public int SecondFactorTokenMinutes { get; init; } = 5;

    /// <summary>Audiencia del pase del segundo factor: no sirve como token de acceso ni como pase para elegir clínica.</summary>
    public string SecondFactorAudience => Audience + "-2fa";

    /// <summary>URL del frontend, para armar el enlace de recuperación de contraseña.</summary>
    public string FrontendBaseUrl { get; init; } = "";

    public SymmetricSecurityKey GetSigningKey() => new(Encoding.UTF8.GetBytes(SigningKey));

    /// <summary>Lee y valida la sección al arrancar: si falta algo, la API no arranca.</summary>
    public static AuthOptions Load(IConfiguration configuration)
    {
        var options = configuration.GetSection(Section).Get<AuthOptions>() ?? new AuthOptions();

        if (options.SigningKey.Length < 32)
        {
            throw new InvalidOperationException(
                "Falta 'Auth:SigningKey' o tiene menos de 32 caracteres. En producción defínela en la variable de entorno Auth__SigningKey.");
        }

        if (!Uri.TryCreate(options.FrontendBaseUrl, UriKind.Absolute, out _))
        {
            throw new InvalidOperationException(
                "Falta 'Auth:FrontendBaseUrl' (por ejemplo https://midominio.com). En producción defínela en Auth__FrontendBaseUrl.");
        }

        return options;
    }
}
