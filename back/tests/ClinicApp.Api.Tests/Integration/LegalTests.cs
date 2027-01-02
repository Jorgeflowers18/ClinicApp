using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Modules.Auth;
using ClinicApp.Api.Modules.Legal;
using ClinicApp.Api.Modules.Platform;
using ClinicApp.Api.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// PL-03: los textos legales, sus versiones, las aceptaciones de cada clínica y los avisos. Los textos son globales, así
/// que cada prueba empieza y termina sin ninguno (las pruebas de la colección corren de a una).
/// </summary>
[Collection(ApiCollection.Name)]
public class LegalTests(ApiFactory api) : IAsyncLifetime
{
    private const string Base = "/api/platform/legal-documents";

    public Task InitializeAsync() => ClearAsync();

    public Task DisposeAsync() => ClearAsync();

    // ───────────── Los borradores ─────────────

    [Fact]
    public async Task El_borrador_se_guarda_limpio_se_edita_y_no_se_ve_en_publico()
    {
        var platform = await PlatformAsync();
        var created = await platform.PostJson(Base, Body(LegalKinds.TerminosUso, "1.0", html: "<p>Texto</p><script>alert(1)</script>"), HttpStatusCode.Created);
        var id = created!["document"].Id();
        Assert.Equal("<p>Texto</p>", created.Str("contentHtml"));
        Assert.Equal(LegalStatuses.Borrador, created["document"].Str("status"));

        var edited = await platform.PutJson($"{Base}/{id}", Body(LegalKinds.TerminosUso, "1.1", html: "<p>Otro</p>"), HttpStatusCode.OK);
        Assert.Equal("1.1", edited!["document"].Str("version"));
        Assert.Equal("<p>Otro</p>", edited.Str("contentHtml"));

        await api.Anonymous().GetJson($"/api/legal/{id}", HttpStatusCode.NotFound);
        Assert.Empty((await api.Anonymous().GetJson("/api/legal/current"))!.AsArray());

        await platform.Delete($"{Base}/{id}", HttpStatusCode.NoContent);
        await platform.GetJson($"{Base}/{id}", HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_texto_que_queda_vacio_al_limpiarlo_o_una_version_repetida_no_se_guardan()
    {
        var platform = await PlatformAsync();
        var empty = await platform.PostJson(Base, Body(LegalKinds.TerminosUso, "1.0", html: "<script>alert(1)</script>"), HttpStatusCode.BadRequest);
        Assert.True(empty.HasError("contentHtml"));

        await platform.PostJson(Base, Body(LegalKinds.TerminosUso, "1.0"), HttpStatusCode.Created);
        var repeated = await platform.PostJson(Base, Body(LegalKinds.TerminosUso, "1.0"), HttpStatusCode.Conflict);
        Assert.True(repeated.HasError("version"));
        // La misma versión en el otro tipo sí.
        await platform.PostJson(Base, Body(LegalKinds.PoliticaPrivacidad, "1.0"), HttpStatusCode.Created);
    }

    [Fact]
    public async Task La_vista_previa_devuelve_el_html_limpio_sin_guardarlo()
    {
        var platform = await PlatformAsync();
        var preview = await platform.PostJson($"{Base}/preview", new { contentHtml = "<p onclick=\"x()\">Hola</p>" }, HttpStatusCode.OK);
        Assert.Equal("<p>Hola</p>", preview.Str("contentHtml"));
        Assert.True(preview!["changed"]!.GetValue<bool>());
        Assert.Empty((await platform.GetJson(Base))!.AsArray());
    }

    [Fact]
    public async Task Los_textos_legales_de_la_plataforma_no_existen_para_una_sesion_de_clinica()
    {
        var admin = await api.As("admin");
        await admin.GetJson(Base, HttpStatusCode.NotFound);
        await admin.PostJson(Base, Body(LegalKinds.TerminosUso, "1.0"), HttpStatusCode.NotFound);
    }

    // ───────────── Publicar ─────────────

    [Fact]
    public async Task Una_version_publicada_no_se_edita_ni_se_borra_y_rige_desde_su_fecha()
    {
        var platform = await PlatformAsync();
        var id = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");

        await platform.PutJson($"{Base}/{id}", Body(LegalKinds.TerminosUso, "1.0"), HttpStatusCode.Conflict);
        await platform.Delete($"{Base}/{id}", HttpStatusCode.Conflict);
        await platform.PostJson($"{Base}/{id}/publish", null, HttpStatusCode.Conflict);

        var current = (await api.Anonymous().GetJson("/api/legal/current"))!.AsArray();
        Assert.Equal(id, Assert.Single(current).Id());
        var detail = await platform.GetJson($"{Base}/{id}");
        Assert.True(detail!["document"]!["inForce"]!.GetValue<bool>());
        Assert.Equal(LegalStatuses.Publicada, detail["document"].Str("status"));
        Assert.Equal("Plataforma", detail["document"].Str("publishedByName").Split(' ')[0]);
    }

    [Fact]
    public async Task La_fecha_no_puede_ser_anterior_a_hoy_ni_a_la_version_que_ya_esta_publicada()
    {
        var platform = await PlatformAsync();
        var past = await DraftAsync(platform, LegalKinds.TerminosUso, "0.9", effectiveFrom: Today.AddDays(-1));
        var error = await platform.PostJson($"{Base}/{past}/publish", null, HttpStatusCode.BadRequest);
        Assert.True(error.HasError("effectiveFrom"));

        await PublishAsync(platform, LegalKinds.TerminosUso, "1.0", effectiveFrom: Today.AddDays(10));
        var earlier = await DraftAsync(platform, LegalKinds.TerminosUso, "1.1", effectiveFrom: Today.AddDays(5), mode: LegalNoticeModes.SoloAviso);
        error = await platform.PostJson($"{Base}/{earlier}/publish", null, HttpStatusCode.BadRequest);
        Assert.True(error.HasError("effectiveFrom"));
    }

    [Fact]
    public async Task Una_version_nueva_pide_el_modo_y_el_resumen_reemplaza_a_la_anterior_y_avisa_a_cada_admin()
    {
        var platform = await PlatformAsync();
        var v1 = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");

        var v2 = await DraftAsync(platform, LegalKinds.TerminosUso, "2.0", summary: null, mode: null);
        var error = await platform.PostJson($"{Base}/{v2}/publish", null, HttpStatusCode.BadRequest);
        Assert.True(error.HasError("noticeMode"));
        Assert.True(error.HasError("changeSummary"));
        await platform.PutJson($"{Base}/{v2}", Body(LegalKinds.TerminosUso, "2.0", summary: "Cambia la cláusula 3", mode: LegalNoticeModes.SoloAviso), HttpStatusCode.OK);

        var published = await platform.PostJson($"{Base}/{v2}/publish", null, HttpStatusCode.OK);
        var admins = await ActiveAdminsAsync();
        Assert.Equal(admins, published!["notified"]!.GetValue<int>());
        Assert.True(admins >= 2, "Las clínicas de desarrollo tienen al menos dos admins");

        var list = (await platform.GetJson(Base))!.AsArray();
        Assert.Equal(LegalStatuses.Reemplazada, list.Single(entry => entry.Id() == v1).Str("status"));
        var second = list.Single(entry => entry.Id() == v2);
        Assert.Equal(LegalStatuses.Publicada, second.Str("status"));
        Assert.Equal(admins, second!["notified"]!.GetValue<int>());
        Assert.Equal(0, second["seen"]!.GetValue<int>());
    }

    [Fact]
    public async Task La_primera_version_de_un_tipo_no_avisa_ni_guarda_modo()
    {
        var platform = await PlatformAsync();
        var draft = await DraftAsync(platform, LegalKinds.PoliticaPrivacidad, "1.0", mode: LegalNoticeModes.RequiereAceptacion);
        var published = await platform.PostJson($"{Base}/{draft}/publish", null, HttpStatusCode.OK);
        Assert.Equal(0, published!["notified"]!.GetValue<int>());
        Assert.Null(published["document"]!["noticeMode"]);
    }

    [Fact]
    public async Task Una_version_anunciada_no_rige_todavia_pero_se_puede_leer()
    {
        var platform = await PlatformAsync();
        var v1 = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var upcoming = await PublishAsync(platform, LegalKinds.TerminosUso, "2.0", effectiveFrom: Today.AddDays(30), mode: LegalNoticeModes.SoloAviso);

        var current = (await api.Anonymous().GetJson("/api/legal/current"))!.AsArray();
        Assert.Equal(v1, Assert.Single(current).Id());
        var read = await api.Anonymous().GetJson($"/api/legal/{upcoming}");
        Assert.Equal("2.0", read.Str("version"));
        Assert.Equal(Today.AddDays(30).ToString("yyyy-MM-dd"), read.Str("effectiveFrom"));
    }

    // ───────────── La clínica ─────────────

    [Fact]
    public async Task El_admin_de_una_clinica_nueva_tiene_que_aceptar_los_dos_textos_y_despues_no_tiene_nada()
    {
        var platform = await PlatformAsync();
        var terms = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var privacy = await PublishAsync(platform, LegalKinds.PoliticaPrivacidad, "1.0");
        var admin = await api.NewClinicAdminAsync();

        var pending = (await admin.GetJson("/api/legal/pending"))!.AsArray();
        Assert.Equal(new[] { privacy, terms }.Order(), pending.Select(entry => entry.Id()).Order());
        Assert.All(pending, entry =>
        {
            Assert.True(entry!["requiresAcceptance"]!.GetValue<bool>());
            Assert.True(entry["blocking"]!.GetValue<bool>());
            Assert.False(entry["notice"]!.GetValue<bool>());
            Assert.Equal("<p>Texto del documento</p>", entry.Str("contentHtml"));
        });

        await admin.PostJson($"/api/legal/{terms}/accept", null, HttpStatusCode.NoContent);
        Assert.Equal(privacy, Assert.Single((await admin.GetJson("/api/legal/pending"))!.AsArray()).Id());
        await admin.PostJson($"/api/legal/{privacy}/accept", null, HttpStatusCode.NoContent);
        Assert.Empty((await admin.GetJson("/api/legal/pending"))!.AsArray());
        // Aceptar otra vez no cambia nada.
        await admin.PostJson($"/api/legal/{terms}/accept", null, HttpStatusCode.NoContent);

        var list = (await platform.GetJson(Base))!.AsArray();
        Assert.Equal(1, list.Single(entry => entry.Id() == terms)!["accepted"]!.GetValue<int>());
    }

    [Fact]
    public async Task Lo_que_acepta_una_clinica_no_cuenta_para_otra()
    {
        var platform = await PlatformAsync();
        var terms = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var first = await api.NewClinicAdminAsync();
        var second = await api.NewClinicAdminAsync();

        await first.PostJson($"/api/legal/{terms}/accept", null, HttpStatusCode.NoContent);

        Assert.Empty((await first.GetJson("/api/legal/pending"))!.AsArray());
        Assert.Equal(terms, Assert.Single((await second.GetJson("/api/legal/pending"))!.AsArray()).Id());
    }

    [Fact]
    public async Task Solo_el_admin_ve_lo_pendiente_y_acepta()
    {
        var platform = await PlatformAsync();
        var terms = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var reception = await api.As("recepcion");

        await reception.GetJson("/api/legal/pending", HttpStatusCode.Forbidden);
        await reception.PostJson($"/api/legal/{terms}/accept", null, HttpStatusCode.Forbidden);
        await reception.PostJson($"/api/legal/{terms}/seen", null, HttpStatusCode.Forbidden);
        await api.Anonymous().GetJson("/api/legal/pending", HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Una_version_solo_con_aviso_se_muestra_hasta_cerrarla_y_no_se_acepta()
    {
        var platform = await PlatformAsync();
        var v1 = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var admin = await api.NewClinicAdminAsync();
        await admin.PostJson($"/api/legal/{v1}/accept", null, HttpStatusCode.NoContent);

        var v2 = await PublishAsync(platform, LegalKinds.TerminosUso, "2.0", mode: LegalNoticeModes.SoloAviso);
        var notice = Assert.Single((await admin.GetJson("/api/legal/pending"))!.AsArray());
        Assert.Equal(v2, notice.Id());
        Assert.True(notice!["notice"]!.GetValue<bool>());
        Assert.False(notice["requiresAcceptance"]!.GetValue<bool>());
        Assert.Equal("Lo que cambió", notice.Str("changeSummary"));

        await admin.PostJson($"/api/legal/{v2}/accept", null, HttpStatusCode.Conflict);
        await admin.PostJson($"/api/legal/{v2}/seen", null, HttpStatusCode.NoContent);
        await admin.PostJson($"/api/legal/{v2}/seen", null, HttpStatusCode.NoContent);
        Assert.Empty((await admin.GetJson("/api/legal/pending"))!.AsArray());
        // De una versión sin aviso para este admin.
        await admin.PostJson($"/api/legal/{v1}/seen", null, HttpStatusCode.NotFound);

        var list = (await platform.GetJson(Base))!.AsArray();
        Assert.Equal(1, list.Single(entry => entry.Id() == v2)!["seen"]!.GetValue<int>());
    }

    [Fact]
    public async Task Una_version_que_pide_aceptar_bloquea_desde_que_rige_y_se_cierra_al_aceptarla()
    {
        var platform = await PlatformAsync();
        var v1 = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var admin = await api.NewClinicAdminAsync();
        await admin.PostJson($"/api/legal/{v1}/accept", null, HttpStatusCode.NoContent);

        var v2 = await PublishAsync(platform, LegalKinds.TerminosUso, "2.0", mode: LegalNoticeModes.RequiereAceptacion);
        var pending = Assert.Single((await admin.GetJson("/api/legal/pending"))!.AsArray());
        Assert.Equal(v2, pending.Id());
        Assert.True(pending!["requiresAcceptance"]!.GetValue<bool>());
        Assert.True(pending["blocking"]!.GetValue<bool>());
        Assert.True(pending["notice"]!.GetValue<bool>());

        await admin.PostJson($"/api/legal/{v2}/accept", null, HttpStatusCode.NoContent);
        Assert.Empty((await admin.GetJson("/api/legal/pending"))!.AsArray());
        // Aceptar cierra el aviso.
        var list = (await platform.GetJson(Base))!.AsArray();
        Assert.Equal(1, list.Single(entry => entry.Id() == v2)!["seen"]!.GetValue<int>());
    }

    [Fact]
    public async Task Una_version_anunciada_que_pide_aceptar_se_puede_aceptar_antes_pero_no_bloquea()
    {
        var platform = await PlatformAsync();
        var v1 = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var admin = await api.NewClinicAdminAsync();
        await admin.PostJson($"/api/legal/{v1}/accept", null, HttpStatusCode.NoContent);

        var v2 = await PublishAsync(platform, LegalKinds.TerminosUso, "2.0", effectiveFrom: Today.AddDays(30), mode: LegalNoticeModes.RequiereAceptacion);
        var pending = Assert.Single((await admin.GetJson("/api/legal/pending"))!.AsArray());
        Assert.True(pending!["requiresAcceptance"]!.GetValue<bool>());
        Assert.False(pending["blocking"]!.GetValue<bool>());
        await admin.PostJson($"/api/legal/{v2}/accept", null, HttpStatusCode.NoContent);
        Assert.Empty((await admin.GetJson("/api/legal/pending"))!.AsArray());
    }

    [Fact]
    public async Task Una_clinica_que_acepta_por_primera_vez_recibe_el_aviso_de_la_version_ya_anunciada()
    {
        var platform = await PlatformAsync();
        var v1 = await PublishAsync(platform, LegalKinds.TerminosUso, "1.0");
        var upcoming = await PublishAsync(platform, LegalKinds.TerminosUso, "2.0", effectiveFrom: Today.AddDays(30), mode: LegalNoticeModes.SoloAviso);
        var admin = await api.NewClinicAdminAsync();

        var pending = Assert.Single((await admin.GetJson("/api/legal/pending"))!.AsArray());
        Assert.Equal(v1, pending.Id());

        await admin.PostJson($"/api/legal/{v1}/accept", null, HttpStatusCode.NoContent);
        var notice = Assert.Single((await admin.GetJson("/api/legal/pending"))!.AsArray());
        Assert.Equal(upcoming, notice.Id());
        Assert.True(notice!["notice"]!.GetValue<bool>());
        Assert.False(notice["requiresAcceptance"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Sin_textos_publicados_nadie_tiene_nada_pendiente()
    {
        var platform = await PlatformAsync();
        await DraftAsync(platform, LegalKinds.TerminosUso, "1.0");
        var admin = await api.As("admin");
        Assert.Empty((await admin.GetJson("/api/legal/pending"))!.AsArray());
    }

    // ───────────── Ayudas ─────────────

    private static DateOnly Today =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Common.ClinicClock.Find(Common.ClinicClock.DefaultTimeZone)));

    private static object Body(string kind, string version, string html = "<p>Texto del documento</p>", DateOnly? effectiveFrom = null,
        string? summary = "Lo que cambió", string? mode = null) => new
    {
        kind, version, title = $"Documento {version}", contentHtml = html, changeSummary = summary,
        effectiveFrom = (effectiveFrom ?? Today).ToString("yyyy-MM-dd"), noticeMode = mode,
    };

    private static async Task<Guid> DraftAsync(HttpClient platform, string kind, string version, DateOnly? effectiveFrom = null,
        string? summary = "Lo que cambió", string? mode = null) =>
        (await platform.PostJson(Base, Body(kind, version, effectiveFrom: effectiveFrom, summary: summary, mode: mode), HttpStatusCode.Created))!["document"].Id();

    private static async Task<Guid> PublishAsync(HttpClient platform, string kind, string version, DateOnly? effectiveFrom = null, string? mode = null)
    {
        var id = await DraftAsync(platform, kind, version, effectiveFrom, mode: mode);
        await platform.PostJson($"{Base}/{id}/publish", null, HttpStatusCode.OK);
        return id;
    }

    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static (string Token, DateTime Expires)? _token;

    /// <summary>La sesión de plataforma de desarrollo. Se reutiliza (dura 15 minutos) para no chocar con el límite de logins.</summary>
    private async Task<HttpClient> PlatformAsync()
    {
        await TokenLock.WaitAsync();
        try
        {
            if (_token is not { } cached || cached.Expires < DateTime.UtcNow)
            {
                var login = await api.Anonymous().WithSurface().PostJson("/api/auth/login",
                    new { identifier = UserSeeder.DevelopmentPlatformEmail, password = "plataforma123" }, HttpStatusCode.OK);
                _token = cached = (login.Str("accessToken"), DateTime.UtcNow.AddMinutes(10));
            }
            return api.Bearer(cached.Token).WithSurface();
        }
        finally
        {
            TokenLock.Release();
        }
    }

    /// <summary>Los admins activos de las clínicas activas: a quienes se les avisa.</summary>
    private async Task<int> ActiveAdminsAsync()
    {
        await using var scope = api.Db();
        var db = scope.Context;
        return await (
                from member in db.StaffMembers.IgnoreQueryFilters()
                join institution in db.Institutions on member.InstitutionId equals institution.Id
                join user in db.Users on member.UserId equals user.Id
                where institution.Active && member.Role == Roles.Admin && member.Status == Modules.Staff.StaffStatuses.Active
                    && user.Status == AccountStatuses.Active
                select new { user.Id, member.InstitutionId })
            .Distinct().CountAsync();
    }

    /// <summary>Borra los textos legales, sus aceptaciones y sus avisos.</summary>
    private async Task ClearAsync()
    {
        await using var scope = api.Db();
        var db = scope.Context;
        await db.LegalNotifications.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.LegalAcceptances.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.LegalDocuments.ExecuteDeleteAsync();
    }
}

internal static class SurfaceClient
{
    /// <summary>El cliente entra por la superficie de la plataforma (modo <c>auto</c> de desarrollo).</summary>
    public static HttpClient WithSurface(this HttpClient client)
    {
        client.DefaultRequestHeaders.Add(Surfaces.Header, Surfaces.Plataforma);
        return client;
    }
}
