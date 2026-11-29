using ClinicApp.Api.Common;
using ClinicApp.Api.Modules.Staff;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>ADM-04: nombres de catálogo y el texto de especialidades de un profesional.</summary>
public class CatalogNamesTests
{
    [Theory]
    [InlineData("Ortodoncia", "ORTODONCIA")]
    [InlineData("Endodóncia", "endodoncia")]
    [InlineData("  Cirugía   maxilofacial ", "cirugia maxilofacial")]
    public void El_mismo_nombre_sin_tildes_ni_mayusculas(string a, string b) =>
        Assert.Equal(CatalogNames.Normalize(a), CatalogNames.Normalize(b));

    [Fact]
    public void El_texto_viejo_se_separa_por_el_punto_medio()
    {
        Assert.Equal(["Ortodoncia", "Endodoncia"], ProfessionalSpecialtyRules.SplitText("Ortodoncia · Endodoncia"));
        Assert.Equal(["Ortodoncia"], ProfessionalSpecialtyRules.SplitText("Ortodoncia·ortodoncia ·  ORTODONCIA"));
        Assert.Equal(["Cirugía oral"], ProfessionalSpecialtyRules.SplitText("  Cirugía   oral  "));
        Assert.Empty(ProfessionalSpecialtyRules.SplitText(" · ·  "));
        Assert.Empty(ProfessionalSpecialtyRules.SplitText(""));
    }

    [Fact]
    public void El_texto_calculado_va_en_orden_alfabetico() =>
        Assert.Equal("Endodoncia · Odontología general · Ortodoncia",
            ProfessionalSpecialtyRules.TextOf(["Ortodoncia", "Odontología general", "Endodoncia"]));
}
