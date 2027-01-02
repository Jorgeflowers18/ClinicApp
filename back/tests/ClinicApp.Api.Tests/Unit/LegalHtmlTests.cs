using ClinicApp.Api.Modules.Legal;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>PL-03 § 3: la limpieza del HTML de los textos legales, con ejemplos de XSS.</summary>
public class LegalHtmlTests
{
    [Theory]
    [InlineData("<p>Hola</p><script>alert(1)</script>", "<p>Hola</p>")]
    [InlineData("<p>Hola<script>alert(1)</script></p>", "<p>Hola</p>")]
    [InlineData("<img src=x onerror=alert(1)><p>Hola</p>", "<p>Hola</p>")]
    [InlineData("<p onclick=\"alert(1)\">Hola</p>", "<p>Hola</p>")]
    [InlineData("<p style=\"background:url(javascript:alert(1))\">Hola</p>", "<p>Hola</p>")]
    [InlineData("<iframe src=\"https://malo.test\">x</iframe><p>Hola</p>", "<p>Hola</p>")]
    [InlineData("<svg><script>alert(1)</script><text>x</text></svg><p>Hola</p>", "<p>Hola</p>")]
    [InlineData("<style>p{color:red}</style><p>Hola</p>", "<p>Hola</p>")]
    [InlineData("<form action=\"https://malo.test\"><input name=clave></form><p>Hola</p>", "<p>Hola</p>")]
    public void Quita_el_codigo_y_deja_el_texto(string html, string expected) =>
        Assert.Equal(expected, LegalHtml.Clean(html));

    [Theory]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>")]
    [InlineData("<a href=\"JaVaScRiPt:alert(1)\">x</a>")]
    [InlineData("<a href=\"data:text/html,<script>alert(1)</script>\">x</a>")]
    [InlineData("<a href=\"http://sin-cifrar.test\">x</a>")]
    [InlineData("<a href=\"/ruta-relativa\">x</a>")]
    public void Un_enlace_que_no_es_https_ni_mailto_pierde_el_href(string html)
    {
        var clean = LegalHtml.Clean(html);
        Assert.DoesNotContain("href", clean);
        Assert.Contains(">x</a>", clean);
    }

    [Theory]
    [InlineData("https://valo.test/privacidad")]
    [InlineData("mailto:datos@valo.test")]
    public void Un_enlace_https_o_mailto_se_abre_aparte_sin_dar_acceso_a_la_pagina(string href)
    {
        var clean = LegalHtml.Clean($"<a href=\"{href}\" onclick=\"x()\" class=\"c\">Enlace</a>");
        Assert.Contains($"href=\"{href}\"", clean);
        Assert.Contains("target=\"_blank\"", clean);
        Assert.Contains("rel=\"noopener noreferrer\"", clean);
        Assert.DoesNotContain("onclick", clean);
        Assert.DoesNotContain("class", clean);
    }

    [Fact]
    public void Deja_los_titulos_las_listas_y_las_tablas()
    {
        const string html = "<h1>T</h1><h2>S</h2><h3>a</h3><h4>b</h4><p><strong>n</strong> <em>c</em> <u>s</u><br></p>"
            + "<ul><li>1</li></ul><ol><li>2</li></ol><blockquote>q</blockquote>"
            + "<table><thead><tr><th>h</th></tr></thead><tbody><tr><td>d</td></tr></tbody></table>";
        Assert.Equal(html, LegalHtml.Clean(html));
    }

    [Fact]
    public void Lo_pegado_desde_un_editor_conserva_el_texto_sin_sus_etiquetas()
    {
        var clean = LegalHtml.Clean("<div class=\"x\"><span style=\"color:red\">Cláusula</span> <font face=\"Arial\">primera</font></div>");
        Assert.Equal("Cláusula primera", clean);
    }

    [Fact]
    public void Limpiar_dos_veces_da_lo_mismo()
    {
        var once = LegalHtml.Clean("<p>Hola <a href=\"https://valo.test\">aquí</a></p><script>x</script><div>más</div>");
        Assert.Equal(once, LegalHtml.Clean(once));
    }

    [Theory]
    [InlineData("<script>alert(1)</script>", false)]
    [InlineData("<p> </p><br>", false)]
    [InlineData("<p>&nbsp;</p>", false)]
    [InlineData("<p>Hola</p>", true)]
    public void Sabe_si_queda_algo_para_leer(string html, bool expected) =>
        Assert.Equal(expected, LegalHtml.HasText(LegalHtml.Clean(html)));
}
