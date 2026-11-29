using ClinicApp.Api.Common;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>ADM-05 (F3): los mismos casos que front/tests/unit/ecuadorian-cedula.test.mjs, con cédulas sintéticas.</summary>
public class EcuadorianCedulaTests
{
    /// <summary>Completa el dígito verificador de un prefijo de 9 dígitos (cédulas inventadas, no de personas).</summary>
    private static string Synthetic(string prefix)
    {
        int[] weights = [2, 1, 2, 1, 2, 1, 2, 1, 2];
        var sum = prefix.Select((digit, index) => (digit - '0') * weights[index]).Select(product => product > 9 ? product - 9 : product).Sum();
        return prefix + (10 - sum % 10) % 10;
    }

    [Theory]
    [InlineData("010000091")]
    [InlineData("245000083")]
    [InlineData("304000072")]
    [InlineData("305000061")]
    public void Validas_con_el_codigo_consular(string prefix) => Assert.Null(EcuadorianCedula.Validate(Synthetic(prefix)));

    [Theory]
    [InlineData("", "Ingresa el número de cédula")]
    [InlineData("010000091", "La cédula debe tener 10 dígitos")]
    [InlineData("01000009100", "La cédula debe tener 10 dígitos")]
    [InlineData("01000009AB", "La cédula solo puede contener números")]
    [InlineData("01000-0910", "La cédula solo puede contener números")]
    [InlineData("1111111111", EcuadorianCedula.Invalid)]
    [InlineData("1234567890", EcuadorianCedula.Invalid)]
    public void Rechaza_con_el_mensaje_del_front(string value, string message) => Assert.Equal(message, EcuadorianCedula.Validate(value));

    [Theory]
    [InlineData("250000091", "El código de provincia no es válido")]
    [InlineData("000000091", "El código de provincia no es válido")]
    [InlineData("016000091", EcuadorianCedula.Invalid)]
    [InlineData("301000091", EcuadorianCedula.Invalid)]
    public void Provincia_y_tercer_digito(string prefix, string message) => Assert.Equal(message, EcuadorianCedula.Validate(Synthetic(prefix)));

    [Fact]
    public void Digito_verificador_malo()
    {
        var valid = Synthetic("010000091");
        Assert.Equal(EcuadorianCedula.Invalid, EcuadorianCedula.Validate(valid[..9] + (valid[9] - '0' + 1) % 10));
    }

    [Theory]
    [InlineData("pasaporte")]
    [InlineData("ruc")]
    [InlineData("extranjero")]
    [InlineData("otro")]
    public void Los_demas_documentos_no_usan_el_algoritmo(string type)
    {
        Assert.Null(EcuadorianCedula.ValidateDocument(type, "AB-19-XYZ"));
        Assert.NotNull(EcuadorianCedula.ValidateDocument("cedula", "AB-19-XYZ"));
    }
}
