using System.Text;
using ClinicApp.Api.Modules.Platform;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>PL-02: los códigos TOTP, contra los vectores de prueba del RFC 6238 (HMAC-SHA1).</summary>
public class TotpTests
{
    private static readonly byte[] RfcKey = Encoding.ASCII.GetBytes("12345678901234567890");

    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1111111111L, "14050471")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(2000000000L, "69279037")]
    [InlineData(20000000000L, "65353130")]
    public void Da_los_codigos_del_RFC_6238(long unixSeconds, string expected)
    {
        var step = Totp.StepAt(DateTimeOffset.FromUnixTimeSeconds(unixSeconds));
        Assert.Equal(expected, Totp.Code(RfcKey, step, digits: 8));
        // Con 6 dígitos, los 6 últimos.
        Assert.Equal(expected[2..], Totp.Code(RfcKey, step));
    }

    [Fact]
    public void Acepta_el_paso_anterior_y_el_siguiente_pero_no_mas_lejos()
    {
        const long now = 1000;
        Assert.Equal(999, Totp.Match(RfcKey, Totp.Code(RfcKey, 999), now, null));
        Assert.Equal(1000, Totp.Match(RfcKey, Totp.Code(RfcKey, 1000), now, null));
        Assert.Equal(1001, Totp.Match(RfcKey, Totp.Code(RfcKey, 1001), now, null));
        Assert.Null(Totp.Match(RfcKey, Totp.Code(RfcKey, 998), now, null));
        Assert.Null(Totp.Match(RfcKey, Totp.Code(RfcKey, 1002), now, null));
    }

    [Fact]
    public void Un_codigo_no_sirve_dos_veces_ni_uno_anterior_al_usado()
    {
        const long now = 1000;
        Assert.Null(Totp.Match(RfcKey, Totp.Code(RfcKey, 1000), now, lastUsedStep: 1000));
        Assert.Null(Totp.Match(RfcKey, Totp.Code(RfcKey, 999), now, lastUsedStep: 1000));
        Assert.Equal(1001, Totp.Match(RfcKey, Totp.Code(RfcKey, 1001), now, lastUsedStep: 1000));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    public void Un_codigo_que_no_tiene_6_digitos_no_sirve(string? code) =>
        Assert.Null(Totp.Match(RfcKey, code, 1000, null));

    [Fact]
    public void El_codigo_se_acepta_con_espacios_como_lo_muestran_las_apps()
    {
        var code = Totp.Code(RfcKey, 1000);
        Assert.Equal(1000, Totp.Match(RfcKey, $"{code[..3]} {code[3..]}", 1000, null));
    }

    [Fact]
    public void Base32_segun_el_RFC_4648()
    {
        Assert.Equal("GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", Totp.ToBase32(RfcKey));
        Assert.Equal(RfcKey, Totp.FromBase32("gezd gnbv gy3t qojq gezd gnbv gy3t qojq"));
        var secret = Totp.NewSecret();
        Assert.Equal(20, secret.Length);
        Assert.Equal(secret, Totp.FromBase32(Totp.ToBase32(secret)));
    }

    [Fact]
    public void El_enlace_del_QR_lleva_el_emisor_la_cuenta_y_el_secreto()
    {
        var uri = Totp.OtpAuthUri("valo@midominio.com", "ABCDEF");
        Assert.Equal("otpauth://totp/ClinicApp%20%28VALO%29:valo%40midominio.com?secret=ABCDEF&issuer=ClinicApp%20%28VALO%29&algorithm=SHA1&digits=6&period=30", uri);
    }

    [Theory]
    [InlineData("ABCD-EFGH", "abcdefgh")]
    [InlineData(" abcd efgh ", "abcdefgh")]
    [InlineData(null, "")]
    public void Los_codigos_de_respaldo_se_comparan_sin_guion_ni_mayusculas(string? code, string expected) =>
        Assert.Equal(expected, SecondFactorService.NormalizeRecoveryCode(code));
}
