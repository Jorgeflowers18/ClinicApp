using System.Net;
using Microsoft.EntityFrameworkCore;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>El perfil es una sola fila compartida: estas pruebas no corren en paralelo entre sí.</summary>
[Collection(ApiCollection.Name)]
public class InstitutionTests(ApiFactory api)
{
    private const string TinyPng =
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private static Dictionary<string, object?> Body(params object[] branches) => new()
    {
        ["name"] = "Clínica Sonrisas",
        ["subtitle"] = "Odontología integral",
        ["legalName"] = "Sonrisas S.A.",
        ["ruc"] = "1798765432001",
        ["phone"] = "+593 98 123 4567",
        ["email"] = "Contacto@Sonrisas.ec",
        ["address"] = "Av. Amazonas N45-120, Quito",
        ["website"] = "https://sonrisas.ec",
        ["logoText"] = "CS",
        ["logoImage"] = TinyPng,
        ["notes"] = "Notas internas",
        ["hours"] = "Lunes a viernes: 08:00 - 18:00",
        ["branches"] = branches,
    };

    /// <summary>Sede para el PUT: <paramref name="id"/> null es una sede nueva.</summary>
    private static object Branch(string? id, string name, bool isMain = false) =>
        new { id, name, address = "Quito", phone = "022222222", hours = "08:00 - 18:00", isMain };

    [Fact]
    public async Task El_perfil_existe_desde_el_arranque_y_lo_leen_los_tres_roles()
    {
        foreach (var role in new[] { "admin", "recepcion", "medico" })
        {
            var profile = await (await api.As(role)).GetJson("/api/institution/profile");
            Assert.False(string.IsNullOrWhiteSpace(profile.Str("name")));
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.Anonymous().GetAsync("/api/institution/profile")).StatusCode);
    }

    [Fact]
    public async Task Guardar_sedes_reordenar_quitar_y_cambiar_la_principal()
    {
        var admin = await api.NewClinicAdminAsync();

        // Las sedes nuevas van sin id: el servidor les da un UUID.
        var saved = await admin.PutJson("/api/institution/profile",
            Body(Branch(null, "Matriz", isMain: true), Branch("", "Norte")), HttpStatusCode.OK);
        Assert.Equal("contacto@sonrisas.ec", saved.Str("email"));
        Assert.Equal("Odontología integral", saved.Str("subtitle"));
        var created = saved!["branches"]!.AsArray();
        Assert.Equal(["Matriz", "Norte"], created.Select(branch => branch.Str("name")));
        Assert.All(created, branch => Assert.True(Guid.TryParse(branch.Str("id"), out _)));
        var matrizId = created[0].Str("id");
        var norteId = created[1].Str("id");

        // La principal pasa a "Norte", se reordena, se quita la matriz y se agrega otra.
        var changed = await admin.PutJson("/api/institution/profile",
            Body(Branch(null, "Sur"), Branch(norteId, "Norte", isMain: true)), HttpStatusCode.OK);
        var branches = changed!["branches"]!.AsArray();
        Assert.Equal(["Sur", "Norte"], branches.Select(branch => branch.Str("name")));
        Assert.Equal(norteId, branches[1].Str("id"));       // la que se actualizó conserva su id
        Assert.NotEqual(matrizId, branches[0].Str("id"));
        Assert.True(branches[1]!["isMain"]!.GetValue<bool>());

        var read = await admin.GetJson("/api/institution/profile");
        Assert.Equal(2, read!["branches"]!.AsArray().Count);
    }

    [Fact]
    public async Task Sede_sin_nombre_se_muestra_como_Sede_N_segun_su_lugar()
    {
        var admin = await api.NewClinicAdminAsync();

        var saved = await admin.PutJson("/api/institution/profile",
            Body(Branch(null, "Matriz"), Branch(null, ""), Branch(null, "  ")), HttpStatusCode.OK);
        var branches = saved!["branches"]!.AsArray();
        Assert.Equal(["Matriz", "Sede 2", "Sede 3"], branches.Select(branch => branch.Str("label")));
        Assert.Equal("", branches[1].Str("name"));

        // Se calcula al leer: al quitar la primera, la que era "Sede 3" pasa a ser "Sede 2". Con nombre, se usa el nombre.
        var changed = await admin.PutJson("/api/institution/profile",
            Body(Branch(branches[1].Str("id"), "Norte"), Branch(branches[2].Str("id"), "")), HttpStatusCode.OK);
        Assert.Equal(["Norte", "Sede 2"], changed!["branches"]!.AsArray().Select(branch => branch.Str("label")));
    }

    [Fact]
    public async Task Ids_de_sede_invalidos_repetidos_o_ajenos_dan_400()
    {
        var admin = await api.NewClinicAdminAsync();
        var saved = await admin.PutJson("/api/institution/profile", Body(Branch(null, "Matriz")), HttpStatusCode.OK);
        var id = saved!["branches"]![0].Str("id");

        var notUuid = await admin.PutJson("/api/institution/profile", Body(Branch("branch-1", "Matriz")), HttpStatusCode.BadRequest);
        Assert.True(notUuid.HasError("branches[0].id"));

        var repeated = await admin.PutJson("/api/institution/profile", Body(Branch(id, "A"), Branch(id, "B")), HttpStatusCode.BadRequest);
        Assert.True(repeated.HasError("branches[1].id"));

        var unknown = await admin.PutJson("/api/institution/profile",
            Body(Branch(id, "Matriz"), Branch(Guid.CreateVersion7().ToString(), "Otra")), HttpStatusCode.BadRequest);
        Assert.True(unknown.HasError("branches[1].id"));

        // El 400 no cambió nada: la sede sigue igual.
        var read = await admin.GetJson("/api/institution/profile");
        Assert.Equal([id], read!["branches"]!.AsArray().Select(branch => branch.Str("id")));
    }

    [Theory]
    [InlineData("ruc", "123456789012")]
    [InlineData("ruc", "17987654320AB")]
    [InlineData("email", "no-es-correo")]
    [InlineData("website", "sonrisas.ec")]
    [InlineData("logoImage", "data:image/svg+xml;base64,PHN2Zz4=")]
    [InlineData("logoImage", "https://otro.com/logo.png")]
    [InlineData("name", "")]
    [InlineData("subtitle", "xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    public async Task Validacion_del_perfil(string field, string value)
    {
        var admin = await api.NewClinicAdminAsync();
        var body = Body();
        body[field] = value;

        var error = await admin.PutJson("/api/institution/profile", body, HttpStatusCode.BadRequest);

        Assert.True(error.HasError(field), $"Se esperaba un error en {field}: {error}");
    }

    [Fact]
    public async Task Dos_sedes_principales_o_nombre_largo_dan_400()
    {
        var admin = await api.NewClinicAdminAsync();

        var twoMain = await admin.PutJson("/api/institution/profile",
            Body(Branch(null, "Uno", isMain: true), Branch(null, "Dos", isMain: true)), HttpStatusCode.BadRequest);
        Assert.True(twoMain.HasError("branches"));

        var longName = await admin.PutJson("/api/institution/profile", Body(Branch(null, new string('x', 121))), HttpStatusCode.BadRequest);
        Assert.True(longName.HasError("branches[0].name"));
    }

    [Fact]
    public async Task Solo_admin_guarda()
    {
        await (await api.As("recepcion")).PutJson("/api/institution/profile", Body(), HttpStatusCode.Forbidden);
        await (await api.As("medico")).PutJson("/api/institution/profile", Body(), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task El_endpoint_publico_no_pide_sesion_y_solo_trae_nombre_y_logo()
    {
        // El perfil de la primera clínica, sin tocar sus sedes (tienen consultorios y stock).
        await using (var scope = api.Db())
        {
            await scope.Context.Institutions.Where(institution => institution.Id == ClinicApp.Api.Modules.Institution.InstitutionProfile.DemoId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(institution => institution.Name, "Clínica Sonrisas").SetProperty(institution => institution.Subtitle, "Odontología integral"));
        }

        // MC-01 D3: con varias clínicas activas (la base de pruebas tiene dos), el login no sabe cuál mostrar.
        var several = (await (await api.Anonymous().GetAsync("/api/institution/public")).JsonAsync()).AsObject();
        Assert.Equal("", several.Str("name"));

        // Con una sola clínica activa, la de esa clínica.
        await SetSecondClinicActiveAsync(false);
        try
        {
            var response = await api.Anonymous().GetAsync("/api/institution/public");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var body = (await response.JsonAsync()).AsObject();

            Assert.Equal(["name", "subtitle", "logoText", "logoImage"], body.Select(property => property.Key));
            Assert.Equal("Odontología integral", body.Str("subtitle"));
            Assert.Equal("Clínica Sonrisas", body.Str("name"));
        }
        finally
        {
            await SetSecondClinicActiveAsync(true);
        }
    }

    /// <summary>Activa o desactiva todas las clínicas menos la primera.</summary>
    private async Task SetSecondClinicActiveAsync(bool active)
    {
        await using var scope = api.Db();
        await scope.Context.Institutions.Where(institution => institution.Id != ClinicApp.Api.Modules.Institution.InstitutionProfile.DemoId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(institution => institution.Active, active));
    }

    // ───────────── Activar y desactivar sedes (ADM-07) ─────────────

    [Fact]
    public async Task Desactivar_y_activar_una_sede_sin_tocar_el_resto_del_perfil()
    {
        var admin = await api.NewClinicAdminAsync();
        var saved = await admin.PutJson("/api/institution/profile", Body(Branch(null, "Matriz", isMain: true), Branch(null, "Norte")), HttpStatusCode.OK);
        var created = saved!["branches"]!.AsArray();
        Assert.All(created, branch => Assert.True(branch!["active"]!.GetValue<bool>())); // las nuevas, activas
        var matrizId = created[0].Str("id");
        var norteId = created[1].Str("id");

        var off = await admin.PatchJson($"/api/institution/branches/{norteId}/status", new { active = false }, HttpStatusCode.OK);
        Assert.False(off!["active"]!.GetValue<bool>());
        Assert.Equal("Norte", off.Str("label"));

        // GET lo muestra, y guardar el perfil completo no lo cambia (B6).
        var read = await admin.GetJson("/api/institution/profile");
        Assert.False(read!["branches"]![1]!["active"]!.GetValue<bool>());
        var resaved = await admin.PutJson("/api/institution/profile", Body(Branch(matrizId, "Matriz", isMain: true), Branch(norteId, "Norte renombrada")), HttpStatusCode.OK);
        Assert.False(resaved!["branches"]![1]!["active"]!.GetValue<bool>());
        Assert.Equal("Norte renombrada", resaved["branches"]![1].Str("name"));

        // Repetir el mismo estado responde 200 sin cambios; activarla otra vez.
        await admin.PatchJson($"/api/institution/branches/{norteId}/status", new { active = false }, HttpStatusCode.OK);
        var on = await admin.PatchJson($"/api/institution/branches/{norteId}/status", new { active = true }, HttpStatusCode.OK);
        Assert.True(on!["active"]!.GetValue<bool>());
    }

    [Fact]
    public async Task La_principal_no_se_desactiva_y_una_inactiva_no_es_principal()
    {
        var admin = await api.NewClinicAdminAsync();
        var saved = await admin.PutJson("/api/institution/profile", Body(Branch(null, "Matriz", isMain: true), Branch(null, "Norte")), HttpStatusCode.OK);
        var matrizId = saved!["branches"]![0].Str("id");
        var norteId = saved["branches"]![1].Str("id");

        var main = await admin.PatchJson($"/api/institution/branches/{matrizId}/status", new { active = false }, HttpStatusCode.Conflict);
        Assert.Equal("Establece otra sede como principal antes de desactivarla.", main!["errors"]!["active"]![0]!.GetValue<string>());

        await admin.PatchJson($"/api/institution/branches/{norteId}/status", new { active = false }, HttpStatusCode.OK);
        var inactiveMain = await admin.PutJson("/api/institution/profile", Body(Branch(matrizId, "Matriz"), Branch(norteId, "Norte", isMain: true)), HttpStatusCode.Conflict);
        Assert.True(inactiveMain.HasError("branches[1].isMain"));

        // Nada cambió: la matriz sigue siendo la principal.
        var read = await admin.GetJson("/api/institution/profile");
        Assert.True(read!["branches"]![0]!["isMain"]!.GetValue<bool>());

        // Con otra principal, la matriz ya se puede desactivar.
        await admin.PatchJson($"/api/institution/branches/{norteId}/status", new { active = true }, HttpStatusCode.OK);
        await admin.PutJson("/api/institution/profile", Body(Branch(matrizId, "Matriz"), Branch(norteId, "Norte", isMain: true)), HttpStatusCode.OK);
        await admin.PatchJson($"/api/institution/branches/{matrizId}/status", new { active = false }, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cambiar_el_estado_pide_el_modulo_una_sede_que_existe_y_el_campo()
    {
        var admin = await api.NewClinicAdminAsync();
        var saved = await admin.PutJson("/api/institution/profile", Body(Branch(null, "Matriz", isMain: true), Branch(null, "Norte")), HttpStatusCode.OK);
        var norteId = saved!["branches"]![1].Str("id");

        await (await api.As("recepcion")).PatchJson($"/api/institution/branches/{norteId}/status", new { active = false }, HttpStatusCode.Forbidden);
        await admin.PatchJson($"/api/institution/branches/{Guid.NewGuid()}/status", new { active = false }, HttpStatusCode.NotFound);
        Assert.True((await admin.PatchJson($"/api/institution/branches/{norteId}/status", new { }, HttpStatusCode.BadRequest)).HasError("active"));
    }
}
