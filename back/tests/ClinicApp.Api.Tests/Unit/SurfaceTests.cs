using ClinicApp.Api.Modules.Platform;

namespace ClinicApp.Api.Tests.Unit;

/// <summary>PL-01 § 2: por qué dirección llega una petición.</summary>
public class SurfaceTests
{
    private static readonly Uri Platform = new("https://plataforma.midominio.com");

    [Theory]
    // Producción: hace falta el encabezado de nginx y el host de la plataforma.
    [InlineData("plataforma", "plataforma.midominio.com", null, Surfaces.Plataforma)]
    [InlineData("PLATAFORMA", "plataforma.midominio.com", null, Surfaces.Clinicas)]
    [InlineData("plataforma", "clinica.midominio.com", null, Surfaces.Clinicas)]
    [InlineData(null, "plataforma.midominio.com", null, Surfaces.Clinicas)]
    [InlineData("clinicas", "plataforma.midominio.com", null, Surfaces.Clinicas)]
    [InlineData(null, "clinica.midominio.com", "https://plataforma.midominio.com", Surfaces.Clinicas)]
    public void En_produccion_el_encabezado_solo_vale_con_el_host_de_la_plataforma(string? header, string host, string? origin, string expected) =>
        Assert.Equal(expected, Surfaces.Resolve(Surfaces.Clinicas, header, host, origin, Platform));

    [Theory]
    // Desarrollo: el encabezado si viene, o el Origin de la plataforma.
    [InlineData("plataforma", null, Surfaces.Plataforma)]
    [InlineData("clinicas", "http://localhost:5174", Surfaces.Clinicas)]
    [InlineData(null, "http://localhost:5174", Surfaces.Plataforma)]
    [InlineData(null, "http://localhost:5174/", Surfaces.Plataforma)]
    [InlineData(null, "http://localhost:5173", Surfaces.Clinicas)]
    [InlineData(null, null, Surfaces.Clinicas)]
    public void En_desarrollo_vale_el_encabezado_o_el_origen(string? header, string? origin, string expected) =>
        Assert.Equal(expected, Surfaces.Resolve(Surfaces.Auto, header, "localhost:5000", origin, new Uri("http://localhost:5174")));

    [Fact]
    public void Sin_la_direccion_de_la_plataforma_todo_es_de_las_clinicas()
    {
        Assert.Equal(Surfaces.Clinicas, Surfaces.Resolve(Surfaces.Clinicas, "plataforma", "plataforma.midominio.com", null, null));
        Assert.Equal(Surfaces.Clinicas, Surfaces.Resolve(Surfaces.Auto, "plataforma", "localhost", null, null));
    }
}
