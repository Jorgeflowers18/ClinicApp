using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace ClinicApp.Api.Modules.Auth;

/// <summary>
/// Nombre de usuario para iniciar sesión sin escribir el correo. Mismas reglas que <c>usernameSchema</c> del
/// frontend (<c>front/src/modules/saas/lib/identity.ts</c>): de 3 a 30 caracteres, empieza con una letra y solo
/// lleva letras sin tilde, números, punto, guion o guion bajo. Nunca lleva <c>@</c>, así no se confunde con un
/// correo. Se guarda en minúsculas: <c>ARios</c> y <c>arios</c> son el mismo usuario.
/// </summary>
public static partial class Usernames
{
    public const int MinLength = 3;
    public const int MaxLength = 30;

    public const string Taken = "Este nombre de usuario ya está en uso";

    private static readonly HashSet<string> Reserved = ["root", "system", "support", "api", "null", "undefined", "clinicapp"];

    [GeneratedRegex("^[a-zA-Z][a-zA-Z0-9._-]*$")]
    private static partial Regex Pattern();

    /// <summary>Sin espacios al inicio ni al final y en minúsculas. Vacío o null → null (sin usuario).</summary>
    public static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    /// <summary>El mensaje de error del formato, o null si es válido. Recibe el texto sin normalizar.</summary>
    public static string? Validate(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length < MinLength) return "Utiliza al menos 3 caracteres.";
        if (trimmed.Length > MaxLength) return "Utiliza hasta 30 caracteres.";
        if (!Pattern().IsMatch(trimmed)) return "Empieza con una letra; utiliza letras, números, punto, guion o guion bajo.";
        if (Reserved.Contains(trimmed.ToLowerInvariant())) return "Este nombre está reservado.";
        return null;
    }
}

/// <summary>
/// Valida un nombre de usuario opcional con <see cref="Usernames.Validate"/>. Acepta null y "" (sin usuario):
/// si el campo es obligatorio, se combina con [Required].
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class UsernameAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string text || string.IsNullOrWhiteSpace(text)) return ValidationResult.Success;

        return Usernames.Validate(text) is { } error
            ? new ValidationResult(error, validationContext.MemberName is { } member ? [member] : null)
            : ValidationResult.Success;
    }
}
