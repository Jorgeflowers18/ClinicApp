namespace ClinicApp.Api.Common;

/// <summary>
/// Cédula ecuatoriana: el mismo cálculo y los mismos mensajes que <c>validateEcuadorianCedulaDetailed</c> del
/// frontend (<c>front/src/shared/lib/ecuadorian-cedula.ts</c>). Solo valida la estructura (incluye el código consular
/// 30); no prueba que la cédula exista. La usa la ficha del personal (ADM-05, F3).
/// </summary>
public static class EcuadorianCedula
{
    public const string Invalid = "El número de cédula no es válido. Verifica los datos ingresados";

    private static readonly string[] Sequences = ["0123456789", "1234567890", "9876543210"];

    /// <summary>El mensaje de error, o null si es válida.</summary>
    public static string? Validate(string input)
    {
        var value = input.Trim();
        if (value.Length == 0) return "Ingresa el número de cédula";
        if (!value.All(char.IsAsciiDigit)) return "La cédula solo puede contener números";
        if (value.Length != 10) return "La cédula debe tener 10 dígitos";
        if (value.Distinct().Count() == 1 || Sequences.Contains(value)) return Invalid;

        var province = int.Parse(value[..2]);
        var third = value[2] - '0';
        if (!(province is >= 1 and <= 24 || province == 30)) return "El código de provincia no es válido";
        if (third > 5 || (province == 30 && third != 4 && third != 5)) return Invalid;

        var sum = 0;
        for (var index = 0; index < 9; index++)
        {
            var product = (value[index] - '0') * (index % 2 == 0 ? 2 : 1);
            sum += product > 9 ? product - 9 : product;
        }
        return (10 - sum % 10) % 10 == value[9] - '0' ? null : Invalid;
    }

    /// <summary>Como <c>documentValidationMessage</c> del frontend: solo la cédula tiene algoritmo.</summary>
    public static string? ValidateDocument(string type, string number) => type == "cedula" ? Validate(number) : null;
}
