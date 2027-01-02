namespace ClinicApp.Api.Modules.Platform;

/// <summary>Por qué dirección llegó una petición (PL-01 § 2).</summary>
public static class Surfaces
{
    /// <summary>La app de las clínicas.</summary>
    public const string Clinicas = "clinicas";

    /// <summary>La plataforma de VALO (<c>plataforma.midominio.com</c>).</summary>
    public const string Plataforma = "plataforma";

    /// <summary>Solo en desarrollo: la deduce del encabezado o del <c>Origin</c>.</summary>
    public const string Auto = "auto";

    /// <summary>El encabezado que pone nginx con <c>proxy_set_header</c>, que reemplaza el que mande el navegador.</summary>
    public const string Header = "X-ClinicApp-Surface";

    /// <summary>
    /// Decide la superficie. En producción (<paramref name="mode"/> <c>clinicas</c>) una petición es de la plataforma
    /// solo si trae el encabezado <c>plataforma</c> <b>y</b> llega por el host de la plataforma: si el bloque de nginx de
    /// las clínicas no reemplazara el encabezado, un encabezado del navegador no alcanza. En desarrollo (<c>auto</c>), el
    /// encabezado si viene, o el <c>Origin</c> de la plataforma (<c>http://localhost:5174</c>).
    /// </summary>
    public static string Resolve(string mode, string? header, string? host, string? origin, Uri? platformUrl)
    {
        if (platformUrl is null) return Clinicas;
        if (mode == Auto)
        {
            if (header is Plataforma or Clinicas) return header;
            return string.Equals(origin?.TrimEnd('/'), platformUrl.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase) ? Plataforma : Clinicas;
        }
        return header == Plataforma && string.Equals(host, platformUrl.Authority, StringComparison.OrdinalIgnoreCase) ? Plataforma : Clinicas;
    }
}

/// <summary>La superficie de la petición actual, según <see cref="Surfaces.Resolve"/>.</summary>
public sealed class SurfaceContext(IHttpContextAccessor accessor, PlatformOptions options)
{
    public string Current
    {
        get
        {
            if (accessor.HttpContext?.Request is not { } request) return Surfaces.Clinicas;
            return Surfaces.Resolve(options.DefaultSurface, request.Headers[Surfaces.Header].FirstOrDefault(), request.Host.Value,
                request.Headers.Origin.FirstOrDefault(), options.BaseUri);
        }
    }

    public bool IsPlatform => Current == Surfaces.Plataforma;
}
