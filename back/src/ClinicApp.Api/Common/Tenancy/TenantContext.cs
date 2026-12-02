using System.Security.Claims;

namespace ClinicApp.Api.Common.Tenancy;

/// <summary>
/// La clínica de la petición actual (MC-01). Sale <b>solo</b> del token (claim <c>institution_id</c>): la API nunca la
/// acepta del cuerpo, la URL ni un encabezado. Sin sesión es <see cref="Guid.Empty"/>, y el filtro global no devuelve
/// nada: es seguro por defecto.
/// <para>El login, <c>select-institution</c> y las tareas en segundo plano, que no tienen token, la fijan con
/// <see cref="Use"/>.</para>
/// </summary>
public sealed class TenantContext(IHttpContextAccessor accessor)
{
    public const string Claim = "institution_id";

    private Guid? _override;

    /// <summary>La clínica de la sesión, o <see cref="Guid.Empty"/> si no hay.</summary>
    public Guid InstitutionId => _override ?? FromClaims(accessor.HttpContext?.User) ?? Guid.Empty;

    public bool HasInstitution => InstitutionId != Guid.Empty;

    /// <summary>Fija la clínica para el resto del scope (login, tareas en segundo plano, pruebas).</summary>
    public void Use(Guid institutionId) => _override = institutionId;

    /// <summary>La clínica del token, o null si el token no la trae (un token anterior a MC-01).</summary>
    public static Guid? FromClaims(ClaimsPrincipal? user) =>
        Guid.TryParse(user?.FindFirst(Claim)?.Value, out var id) ? id : null;
}
