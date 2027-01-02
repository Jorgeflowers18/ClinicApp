namespace ClinicApp.Api.Modules.Platform;

/// <summary>
/// Sección "Platform" de la configuración (PL-01). La plataforma es la app de VALO en su propio subdominio
/// (<c>plataforma.midominio.com</c>): la misma API, separada por la superficie de cada petición (<see cref="SurfaceContext"/>).
/// </summary>
public sealed class PlatformOptions
{
    public const string Section = "Platform";

    /// <summary>
    /// <c>PLATFORM_ENABLED</c>. Con <c>false</c>, todo <c>/api/platform/*</c>, el login y la renovación de plataforma
    /// responden 404. Es la segunda capa detrás de apagar su bloque de nginx.
    /// </summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// <c>PLATFORM_URL</c>: la dirección de la plataforma (<c>https://plataforma.midominio.com</c>). Arma los enlaces de
    /// las cuentas de plataforma, se suma a los orígenes de CORS y, en producción, es el único host por el que una
    /// petición puede ser de la plataforma. Vacía: no hay plataforma.
    /// </summary>
    public string BaseUrl { get; init; } = "";

    /// <summary>
    /// Cómo se decide la superficie (<see cref="Surfaces"/>): <c>clinicas</c> en producción (la de la plataforma exige
    /// el encabezado de nginx y el host de <see cref="BaseUrl"/>); <c>auto</c> en desarrollo (el encabezado si viene, o
    /// el <c>Origin</c> de <see cref="BaseUrl"/>).
    /// </summary>
    public string DefaultSurface { get; init; } = Surfaces.Clinicas;

    /// <summary>
    /// PL-02: el segundo factor es obligatorio para las cuentas de plataforma. Solo se puede apagar en desarrollo
    /// (<c>appsettings.Development.json</c>): fuera de desarrollo es siempre <c>true</c>, diga lo que diga la configuración.
    /// </summary>
    public bool RequireSecondFactor { get; set; } = true;

    public Uri? BaseUri => Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) ? uri : null;

    /// <summary>El origen de la plataforma (<c>esquema://host[:puerto]</c>), o null.</summary>
    public string? Origin => BaseUri?.GetLeftPart(UriPartial.Authority);

    public static PlatformOptions Load(IConfiguration configuration, bool isDevelopment)
    {
        var options = configuration.GetSection(Section).Get<PlatformOptions>() ?? new PlatformOptions();
        if (!isDevelopment) options.RequireSecondFactor = true;
        if (options.DefaultSurface is not (Surfaces.Clinicas or Surfaces.Auto))
        {
            throw new InvalidOperationException($"'Platform:DefaultSurface' debe ser '{Surfaces.Clinicas}' o '{Surfaces.Auto}'.");
        }
        if (options.BaseUrl.Length > 0 && options.BaseUri is null)
        {
            throw new InvalidOperationException("'Platform:BaseUrl' (PLATFORM_URL) no es una dirección válida, por ejemplo https://plataforma.midominio.com.");
        }
        return options;
    }
}
