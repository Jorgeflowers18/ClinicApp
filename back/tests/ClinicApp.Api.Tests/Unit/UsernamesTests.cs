using System.ComponentModel.DataAnnotations;
using ClinicApp.Api.Modules.Auth;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>Reglas del nombre de usuario: las mismas de <c>usernameSchema</c> del frontend.</summary>
public class UsernamesTests
{
    [Theory]
    [InlineData("crios")]
    [InlineData("Carla.Rios")]
    [InlineData("c_rios-2")]
    [InlineData("abc")]
    [InlineData("a23456789012345678901234567890")] // 30
    [InlineData("  crios  ")] // se compara sin los espacios
    public void Acepta_nombres_validos(string value) => Assert.Null(Usernames.Validate(value));

    [Theory]
    [InlineData("ab", "Utiliza al menos 3 caracteres.")]
    [InlineData("a234567890123456789012345678901", "Utiliza hasta 30 caracteres.")] // 31
    [InlineData("1crios", "Empieza con una letra; utiliza letras, números, punto, guion o guion bajo.")]
    [InlineData(".crios", "Empieza con una letra; utiliza letras, números, punto, guion o guion bajo.")]
    [InlineData("carla rios", "Empieza con una letra; utiliza letras, números, punto, guion o guion bajo.")]
    [InlineData("crios@clinica.com", "Empieza con una letra; utiliza letras, números, punto, guion o guion bajo.")]
    [InlineData("josé", "Empieza con una letra; utiliza letras, números, punto, guion o guion bajo.")]
    [InlineData("root", "Este nombre está reservado.")]
    [InlineData("ClinicApp", "Este nombre está reservado.")]
    [InlineData("NULL", "Este nombre está reservado.")]
    public void Rechaza_con_el_mensaje_del_front(string value, string message) => Assert.Equal(message, Usernames.Validate(value));

    [Theory]
    [InlineData(" CRios ", "crios")]
    [InlineData("", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void Normaliza_a_minusculas_y_vacio_es_sin_usuario(string? value, string? expected) =>
        Assert.Equal(expected, Usernames.Normalize(value));

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("crios", true)]
    [InlineData("ab", false)]
    public void El_atributo_acepta_vacio(string? value, bool valid)
    {
        var model = new UsernameRequest { Username = value };
        var results = new List<ValidationResult>();

        Assert.Equal(valid, Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true));
        if (!valid) Assert.Equal("Username", Assert.Single(Assert.Single(results).MemberNames));
    }
}
