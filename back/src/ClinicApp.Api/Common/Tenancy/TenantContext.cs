using System.Security.Claims;

namespace ClinicApp.Api.Common.Tenancy;

/// <summary>
/// La clínica de la petición actual (MC-01), y lo que la sesión puede ver dentro de ella (MC-03). Sale <b>solo</b> del
/// token: la API nunca acepta la clínica del cuerpo, la URL ni un encabezado. Sin sesión, la clínica es
/// <see cref="Guid.Empty"/>, y el filtro global no devuelve nada: es seguro por defecto.
/// <para>El login, <c>select-institution</c> y las tareas en segundo plano, que no tienen token, la fijan con
/// <see cref="Use"/>.</para>
/// </summary>
public sealed class TenantContext(IHttpContextAccessor accessor)
{
    public const string Claim = "institution_id";
    public const string ScopeClaim = "scope";
    public const string BranchesClaim = "branches";
    public const string ProfessionalClaim = "professional_id";

    private Guid? _override;
    private ClaimsPrincipal? User => _override is null ? accessor.HttpContext?.User : null;

    /// <summary>La clínica de la sesión, o <see cref="Guid.Empty"/> si no hay.</summary>
    public Guid InstitutionId => _override ?? FromClaims(accessor.HttpContext?.User) ?? Guid.Empty;

    public bool HasInstitution => InstitutionId != Guid.Empty;

    /// <summary>Fija la clínica para el resto del scope (login, tareas en segundo plano, pruebas). Sin límites de MC-03.</summary>
    public void Use(Guid institutionId) => _override = institutionId;

    /// <summary>MC-03 D1: con alcance <c>sedes</c>, lo que es de una sede se limita a <see cref="BranchIds"/>.</summary>
    public bool LimitsBranches => User?.FindFirst(ScopeClaim)?.Value == "sedes";

    /// <summary>Las sedes del alcance <c>sedes</c> (vacío con <c>clinica</c>).</summary>
    public IReadOnlyList<Guid> BranchIds => [.. (User?.FindFirst(BranchesClaim)?.Value ?? "")
        .Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(value => Guid.TryParse(value, out var id) ? id : Guid.Empty).Where(id => id != Guid.Empty)];

    /// <summary>El profesional de la ficha de la sesión, o null.</summary>
    public Guid? ProfessionalId => Guid.TryParse(User?.FindFirst(ProfessionalClaim)?.Value, out var id) ? id : null;

    /// <summary>
    /// MC-03 D6: con <c>historia_clinica</c> y sin <c>historias_todas</c>, la historia clínica se limita a "sus pacientes"
    /// (<see cref="OwnPatientIds"/>, que carga <see cref="ClinicalHistoryAccessFilter"/>).
    /// </summary>
    public bool LimitsHistory
    {
        get
        {
            if (User is not { } user) return false;
            var modules = ModuleAuthorization.ModulesOf(user);
            return modules.Contains(Modules.Auth.AccessModules.HistoriaClinica) && !modules.Contains(Modules.Auth.AccessModules.HistoriasTodas);
        }
    }

    /// <summary>MC-03 D7: con <c>mi_agenda</c> y sin <c>citas</c>, la agenda muestra solo sus citas.</summary>
    public bool LimitsAgenda
    {
        get
        {
            if (User is not { } user) return false;
            var modules = ModuleAuthorization.ModulesOf(user);
            return modules.Contains(Modules.Auth.AccessModules.MiAgenda) && !modules.Contains(Modules.Auth.AccessModules.Citas);
        }
    }

    /// <summary>Los pacientes del médico de la sesión (MC-03 D5), cuando <see cref="LimitsHistory"/>.</summary>
    public IReadOnlyList<Guid> OwnPatientIds { get; set; } = [];

    /// <summary>¿La sesión puede ver la historia de este paciente?</summary>
    public bool CanSeeHistory(Guid patientId) => !LimitsHistory || OwnPatientIds.Contains(patientId);

    /// <summary>La clínica del token, o null si el token no la trae (un token anterior a MC-01).</summary>
    public static Guid? FromClaims(ClaimsPrincipal? user) =>
        Guid.TryParse(user?.FindFirst(Claim)?.Value, out var id) ? id : null;
}
