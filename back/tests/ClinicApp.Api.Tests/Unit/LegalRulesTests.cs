using ClinicApp.Api.Modules.Legal;
using static ClinicApp.Api.Modules.Legal.LegalRules;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>PL-03 § 4: cuál rige hoy y qué tiene que aceptar una clínica.</summary>
public class LegalRulesTests
{
    private static readonly DateOnly Today = new(2027, 3, 10);
    private static int _order;

    private static Published Version(int days, string? mode = null, string kind = LegalKinds.TerminosUso) =>
        new(Guid.NewGuid(), kind, Today.AddDays(days), new DateTime(2027, 1, 1).AddMinutes(Interlocked.Increment(ref _order)), mode);

    [Fact]
    public void Rige_la_ultima_con_fecha_de_hoy_o_antes()
    {
        var old = Version(-30);
        var current = Version(0);
        var upcoming = Version(30, LegalNoticeModes.SoloAviso);

        Assert.Equal([current.Id], InForce([old, current, upcoming], Today).Select(document => document.Id));
        Assert.Equal([upcoming.Id], Latest([old, current, upcoming]).Select(document => document.Id));
    }

    [Fact]
    public void A_igual_fecha_rige_la_publicada_despues()
    {
        var first = Version(0);
        var second = Version(0, LegalNoticeModes.SoloAviso);
        Assert.Equal(second.Id, InForce([first, second], Today).Single().Id);
    }

    [Fact]
    public void La_primera_vez_la_clinica_acepta_la_que_rige_y_la_bloquea()
    {
        var current = Version(-1);
        var privacy = Version(-1, kind: LegalKinds.PoliticaPrivacidad);

        var requirements = Requirements([current, privacy], new HashSet<Guid>(), Today);

        Assert.Equal([new Requirement(current.Id, true), new Requirement(privacy.Id, true)], requirements);
    }

    [Fact]
    public void Si_todavia_no_rige_ninguna_acepta_la_anunciada_sin_bloquear()
    {
        var upcoming = Version(5);
        Assert.Equal([new Requirement(upcoming.Id, false)], Requirements([upcoming], new HashSet<Guid>(), Today));
    }

    [Fact]
    public void Una_version_nueva_solo_con_aviso_no_pide_aceptar()
    {
        var v1 = Version(-10);
        var v2 = Version(0, LegalNoticeModes.SoloAviso);
        Assert.Empty(Requirements([v1, v2], new HashSet<Guid> { v1.Id }, Today));
    }

    [Fact]
    public void Una_version_que_pide_aceptar_bloquea_solo_desde_que_rige()
    {
        var v1 = Version(-10);
        var upcoming = Version(30, LegalNoticeModes.RequiereAceptacion);
        Assert.Equal([new Requirement(upcoming.Id, false)], Requirements([v1, upcoming], new HashSet<Guid> { v1.Id }, Today));

        var inForce = Version(0, LegalNoticeModes.RequiereAceptacion);
        Assert.Equal([new Requirement(inForce.Id, true)], Requirements([v1, inForce], new HashSet<Guid> { v1.Id }, Today));
    }

    [Fact]
    public void Si_una_intermedia_pedia_aceptar_se_acepta_la_ultima()
    {
        var v1 = Version(-20);
        var v2 = Version(-10, LegalNoticeModes.RequiereAceptacion);
        var v3 = Version(0, LegalNoticeModes.SoloAviso);
        Assert.Equal([new Requirement(v3.Id, true)], Requirements([v1, v2, v3], new HashSet<Guid> { v1.Id }, Today));
        Assert.Empty(Requirements([v1, v2, v3], new HashSet<Guid> { v1.Id, v3.Id }, Today));
    }

    [Fact]
    public void Lo_aceptado_de_un_tipo_no_cuenta_para_el_otro()
    {
        var terms = Version(-1);
        var privacy = Version(-1, kind: LegalKinds.PoliticaPrivacidad);
        Assert.Equal([new Requirement(privacy.Id, true)], Requirements([terms, privacy], new HashSet<Guid> { terms.Id }, Today));
    }
}
