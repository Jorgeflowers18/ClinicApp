using System.Net;
using System.Text.Json.Nodes;
using ClinicApp.Api.Tests.Infrastructure;

namespace ClinicApp.Api.Tests.Integration;

/// <summary>
/// ADM-04: catálogos de tipos de profesionales y especialidades, y su asignación a cada profesional (especialidades
/// como relación, texto calculado, compatibilidad con el tipo y compatibilidad con el texto de antes).
/// </summary>
[Collection(ApiCollection.Name)]
public class StaffCatalogsTests(ApiFactory api)
{
    // ───────────── Tipos de profesionales ─────────────

    [Fact]
    public async Task Crear_editar_desactivar_y_activar_un_tipo()
    {
        var admin = await api.As("admin");
        var name = $"Higienista {TestData.Next()}";

        var created = await admin.PostJson("/api/professional-types", new { name = $"  {name}  ", description = "Limpiezas" }, HttpStatusCode.Created);
        Assert.Equal(name, created.Str("name"));
        Assert.True(created!["active"]!.GetValue<bool>());
        Assert.Equal(0, created["professionalCount"]!.GetValue<int>());

        var edited = await admin.PutJson($"/api/professional-types/{created.Id()}", new { name = $"{name} dental", description = "", active = false }, HttpStatusCode.OK);
        Assert.Equal($"{name} dental", edited.Str("name"));
        Assert.False(edited!["active"]!.GetValue<bool>());
        var active = await admin.PutJson($"/api/professional-types/{created.Id()}", new { name = $"{name} dental", active = true }, HttpStatusCode.OK);
        Assert.True(active!["active"]!.GetValue<bool>());

        Assert.Contains((await admin.GetJson("/api/professional-types"))!.AsArray(), item => item.Id() == created.Id());
        await admin.PutJson($"/api/professional-types/{Guid.NewGuid()}", new { name = "No existe" }, HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Los_nombres_no_se_repiten_sin_tildes_ni_mayusculas()
    {
        var admin = await api.As("admin");
        var name = $"Odontólogo {TestData.Next()}";
        await admin.PostJson("/api/professional-types", new { name }, HttpStatusCode.Created);

        var duplicate = await admin.PostJson("/api/professional-types", new { name = name.ToUpperInvariant().Replace("Ó", "O") }, HttpStatusCode.Conflict);
        Assert.True(duplicate.HasError("name"));
        Assert.Equal("Ya existe un tipo profesional con ese nombre", duplicate.Str("title"));

        var specialty = $"Periodóncia {TestData.Next()}";
        await admin.PostJson("/api/specialties", new { name = specialty }, HttpStatusCode.Created);
        var repeated = await admin.PostJson("/api/specialties", new { name = specialty.ToLowerInvariant().Replace("ó", "o") }, HttpStatusCode.Conflict);
        Assert.Equal("Ya existe esta especialidad", repeated.Str("title"));
    }

    [Fact]
    public async Task Validacion_de_los_catalogos()
    {
        var admin = await api.As("admin");
        Assert.True((await admin.PostJson("/api/professional-types", new { name = "   " }, HttpStatusCode.BadRequest)).HasError("name"));
        Assert.True((await admin.PostJson("/api/specialties", new { name = new string('x', 81) }, HttpStatusCode.BadRequest)).HasError("name"));
        Assert.True((await admin.PostJson("/api/specialties", new { name = $"Esp {TestData.Next()}", professionalTypeIds = new[] { Guid.NewGuid() } }, HttpStatusCode.BadRequest)).HasError("professionalTypeIds"));
    }

    [Fact]
    public async Task Leer_es_para_cualquier_sesion_y_escribir_pide_administracion()
    {
        var medico = await api.As("medico");
        await medico.GetJson("/api/professional-types", HttpStatusCode.OK);
        await medico.GetJson("/api/specialties", HttpStatusCode.OK);

        var recepcion = await api.As("recepcion");
        await recepcion.PostJson("/api/professional-types", new { name = "X" }, HttpStatusCode.Forbidden);
        await recepcion.PostJson("/api/specialties", new { name = "X" }, HttpStatusCode.Forbidden);
        await recepcion.PutJson($"/api/specialties/{Guid.NewGuid()}", new { name = "X" }, HttpStatusCode.Forbidden);
    }

    // ───────────── Especialidades y tipos compatibles ─────────────

    [Fact]
    public async Task Una_especialidad_con_tipos_y_un_tipo_inactivo_no_se_agrega()
    {
        var admin = await api.As("admin");
        var typeA = await TypeAsync(admin);
        var typeB = await TypeAsync(admin);

        var specialty = await admin.PostJson("/api/specialties", new { name = $"Cirugía {TestData.Next()}", professionalTypeIds = new[] { typeA } }, HttpStatusCode.Created);
        Assert.Equal([typeA.ToString()], Ids(specialty, "professionalTypeIds"));

        await admin.PutJson($"/api/professional-types/{typeB}", new { name = $"Inactivo {TestData.Next()}", active = false }, HttpStatusCode.OK);
        var inactive = await admin.PutJson($"/api/specialties/{specialty.Id()}", new { name = specialty.Str("name"), professionalTypeIds = new[] { typeA, typeB } }, HttpStatusCode.Conflict);
        Assert.True(inactive.HasError("professionalTypeIds"));

        // Quitarle los tipos la deja para cualquiera.
        var any = await admin.PutJson($"/api/specialties/{specialty.Id()}", new { name = specialty.Str("name") }, HttpStatusCode.OK);
        Assert.Empty(Ids(any, "professionalTypeIds"));
    }

    // ───────────── El profesional y sus especialidades ─────────────

    [Fact]
    public async Task El_profesional_guarda_tipo_y_especialidades_y_el_texto_se_calcula()
    {
        var admin = await api.As("admin");
        var type = await TypeAsync(admin);
        var tag = TestData.Next();
        var zeta = await SpecialtyAsync(admin, $"Zeta {tag}");
        var alfa = await SpecialtyAsync(admin, $"Alfa {tag}");

        var created = await admin.PostJson("/api/professionals",
            new { name = $"Dra. Catálogo {tag}", registrationNumber = "MSP-1", specialtyIds = new[] { zeta, alfa }, professionalTypeId = type }, HttpStatusCode.Created);

        Assert.Equal($"Alfa {tag} · Zeta {tag}", created.Str("specialty"));
        Assert.Equal(type.ToString(), created.Str("professionalTypeId"));
        Assert.Equal(new[] { alfa, zeta }.Select(id => id.ToString()).Order(), Ids(created, "specialtyIds").Order());

        // Los contadores de los catálogos.
        var types = (await admin.GetJson("/api/professional-types"))!.AsArray();
        Assert.Equal(1, types.Single(item => item.Id() == type)!["professionalCount"]!.GetValue<int>());
        var specialties = (await admin.GetJson("/api/specialties"))!.AsArray();
        Assert.Equal(1, specialties.Single(item => item.Id() == alfa)!["professionalCount"]!.GetValue<int>());

        // El listado de profesionales trae lo mismo.
        var listed = (await admin.GetJson("/api/professionals"))!.AsArray().Single(item => item.Id() == created.Id());
        Assert.Equal(2, Ids(listed, "specialtyIds").Length);
    }

    [Fact]
    public async Task Renombrar_una_especialidad_actualiza_el_texto_de_sus_profesionales()
    {
        var admin = await api.As("admin");
        var tag = TestData.Next();
        var specialty = await SpecialtyAsync(admin, $"Vieja {tag}");
        var professional = await admin.PostJson("/api/professionals", new { name = $"Dr. Renombre {tag}", specialtyIds = new[] { specialty } }, HttpStatusCode.Created);

        await admin.PutJson($"/api/specialties/{specialty}", new { name = $"Nueva {tag}" }, HttpStatusCode.OK);

        Assert.Equal($"Nueva {tag}", (await admin.GetJson($"/api/professionals/{professional.Id()}")).Str("specialty"));
    }

    [Fact]
    public async Task Lo_nuevo_tiene_que_estar_activo_y_ser_compatible_pero_lo_que_tenia_se_conserva()
    {
        var admin = await api.As("admin");
        var tag = TestData.Next();
        var dentist = await TypeAsync(admin);
        var hygienist = await TypeAsync(admin);
        var onlyDentists = (await admin.PostJson("/api/specialties", new { name = $"Solo odontólogos {tag}", professionalTypeIds = new[] { dentist } }, HttpStatusCode.Created)).Id();
        var general = await SpecialtyAsync(admin, $"General {tag}");

        // Incompatible con el tipo.
        var incompatible = await admin.PostJson("/api/professionals",
            new { name = $"Dr. Tipo {tag}", specialtyIds = new[] { onlyDentists }, professionalTypeId = hygienist }, HttpStatusCode.Conflict);
        Assert.True(incompatible.HasError("specialtyIds"));
        // Sin tipo tampoco sirve: la especialidad pide uno.
        await admin.PostJson("/api/professionals", new { name = $"Dr. Sin tipo {tag}", specialtyIds = new[] { onlyDentists } }, HttpStatusCode.Conflict);

        var professional = await admin.PostJson("/api/professionals",
            new { name = $"Dr. Tipo {tag}", specialtyIds = new[] { onlyDentists, general }, professionalTypeId = dentist }, HttpStatusCode.Created);

        // Se desactivan la especialidad y el tipo: el profesional los conserva al guardar sin cambios.
        await admin.PutJson($"/api/specialties/{general}", new { name = $"General {tag}", active = false }, HttpStatusCode.OK);
        await admin.PutJson($"/api/professional-types/{dentist}", new { name = $"Tipo inactivo {tag}", active = false }, HttpStatusCode.OK);
        var body = new { name = professional.Str("name"), specialtyIds = new[] { onlyDentists, general }, professionalTypeId = dentist, active = true };
        await admin.PutJson($"/api/professionals/{professional.Id()}", body, HttpStatusCode.OK);

        // Pero a otro profesional no se le asignan.
        Assert.True((await admin.PostJson("/api/professionals", new { name = $"Dr. Otro {tag}", specialtyIds = new[] { general } }, HttpStatusCode.Conflict)).HasError("specialtyIds"));
        Assert.True((await admin.PostJson("/api/professionals",
            new { name = $"Dr. Otro {tag}", specialtyIds = new[] { onlyDentists }, professionalTypeId = dentist }, HttpStatusCode.Conflict)).HasError("professionalTypeId"));

        // Ids que no existen o lista vacía.
        Assert.True((await admin.PostJson("/api/professionals", new { name = $"Dr. Otro {tag}", specialtyIds = new[] { Guid.NewGuid() } }, HttpStatusCode.BadRequest)).HasError("specialtyIds"));
        Assert.True((await admin.PostJson("/api/professionals", new { name = $"Dr. Otro {tag}", specialtyIds = Array.Empty<Guid>() }, HttpStatusCode.BadRequest)).HasError("specialtyIds"));
        Assert.True((await admin.PostJson("/api/professionals",
            new { name = $"Dr. Otro {tag}", specialtyIds = new[] { general }, professionalTypeId = Guid.NewGuid() }, HttpStatusCode.BadRequest)).HasError("professionalTypeId"));
    }

    [Fact]
    public async Task Con_el_texto_de_antes_se_vinculan_o_se_crean_las_especialidades()
    {
        var admin = await api.As("admin");
        var tag = TestData.Next();
        var existing = await SpecialtyAsync(admin, $"Ortopedia {tag}");
        var before = (await admin.GetJson("/api/specialties"))!.AsArray().Count;

        // Mismo nombre con otra mayúscula y sin tilde, más uno nuevo.
        var created = await admin.PostJson("/api/professionals",
            new { name = $"Dr. Texto {tag}", specialty = $"ORTOPEDIA {tag} · Implantología {tag}" }, HttpStatusCode.Created);

        var ids = Ids(created, "specialtyIds");
        Assert.Equal(2, ids.Length);
        Assert.Contains(existing.ToString(), ids);
        Assert.Equal(before + 1, (await admin.GetJson("/api/specialties"))!.AsArray().Count);
        Assert.Equal($"Implantología {tag} · Ortopedia {tag}", created.Str("specialty"));

        // Editar solo con el texto conserva el tipo.
        var type = await TypeAsync(admin);
        await admin.PutJson($"/api/professionals/{created.Id()}", new { name = created.Str("name"), specialtyIds = ids, professionalTypeId = type }, HttpStatusCode.OK);
        var textOnly = await admin.PutJson($"/api/professionals/{created.Id()}", new { name = created.Str("name"), specialty = $"Ortopedia {tag}" }, HttpStatusCode.OK);
        Assert.Equal(type.ToString(), textOnly.Str("professionalTypeId"));
        Assert.Single(Ids(textOnly, "specialtyIds"));
    }

    [Fact]
    public async Task Altas_simultaneas_con_la_misma_especialidad_nueva_crean_una_sola()
    {
        var admin = await api.As("admin");
        var name = $"Odontopediatría {TestData.Next()}";

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(index => admin.PostAsync("/api/professionals",
            System.Net.Http.Json.JsonContent.Create(new { name = $"Dr. Simultáneo {index} {TestData.Next()}", specialty = index % 2 == 0 ? name : name.ToUpperInvariant() }))));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
        var ids = new List<string>();
        foreach (var response in responses) ids.Add(Assert.Single(Ids(await response.JsonAsync(), "specialtyIds")));
        Assert.Single(ids.Distinct());
        Assert.Single((await admin.GetJson("/api/specialties"))!.AsArray(), item => item.Str("name").Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Los_profesionales_sembrados_tienen_sus_especialidades_en_el_catalogo()
    {
        var admin = await api.As("admin");
        var carla = (await admin.GetJson("/api/professionals"))!.AsArray().Single(item => item.Str("name") == "Dra. Carla Ríos");
        var id = Assert.Single(Ids(carla, "specialtyIds"));
        Assert.Contains((await admin.GetJson("/api/specialties"))!.AsArray(), item => item.Str("id") == id && item.Str("name") == "Odontología general");
    }

    // ───────────── Ayudantes ─────────────

    private static async Task<Guid> TypeAsync(HttpClient admin) =>
        (await admin.PostJson("/api/professional-types", new { name = $"Tipo {TestData.Next()}" }, HttpStatusCode.Created)).Id();

    private static async Task<Guid> SpecialtyAsync(HttpClient admin, string name) =>
        (await admin.PostJson("/api/specialties", new { name }, HttpStatusCode.Created)).Id();

    private static string[] Ids(JsonNode? node, string property) =>
        [.. node![property]!.AsArray().Select(item => item!.GetValue<string>())];
}
