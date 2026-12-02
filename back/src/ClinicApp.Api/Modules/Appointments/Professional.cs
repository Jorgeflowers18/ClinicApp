using ClinicApp.Api.Common.Tenancy;
namespace ClinicApp.Api.Modules.Appointments;

/// <summary>
/// Profesional de la clínica (odontólogo, especialista). Tabla <c>professionals</c>.
/// No se borra: se desactiva, porque tiene citas, atenciones y ciclos de esterilización que deben
/// seguir mostrando su nombre.
/// </summary>
public class Professional : ITenantEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }

    /// <summary>Con el título: "Dra. Carla Ríos".</summary>
    public string Name { get; set; } = "";

    /// <summary>
    /// Texto de sus especialidades ("Endodoncia · Ortodoncia"), calculado desde <c>professional_specialties</c>
    /// cada vez que se guardan (ADM-04, E1). Se conserva para la agenda, la historia y los reportes, que lo muestran.
    /// </summary>
    public string Specialty { get; set; } = "";

    /// <summary>Tipo de profesional (<c>professional_types</c>), o null si no se asignó.</summary>
    public Guid? ProfessionalTypeId { get; set; }

    /// <summary>Registro profesional (MSP / Senescyt). Vacío si no se registró.</summary>
    public string RegistrationNumber { get; set; } = "";

    /// <summary>
    /// <see cref="ProfessionalStatuses.Active"/>, <see cref="ProfessionalStatuses.Inactive"/> o
    /// <see cref="ProfessionalStatuses.Retired"/> (ADM-06, A1). Vacaciones y permisos no son un estado: son periodos
    /// (<c>professional_absences</c>).
    /// </summary>
    public string Status { get; set; } = ProfessionalStatuses.Active;

    /// <summary>
    /// <c>Status == ACTIVE</c>. Columna generada por la base (solo lectura): la agenda, los selectores y los reportes
    /// siguen filtrando por ella. Retirado es inactivo para todo. Se cambia con <see cref="Status"/>.
    /// </summary>
    public bool Active { get; private set; } = true;

    public DateTime CreatedAt { get; set; }
}

/// <summary>Estados del profesional: los valores del frontend (<c>ProfessionalState</c>), sin los periodos.</summary>
public static class ProfessionalStatuses
{
    public const string Active = "ACTIVE";
    public const string Inactive = "INACTIVE";
    public const string Retired = "RETIRED";

    /// <summary>Solo se calculan (<c>effectiveStatus</c>): un periodo de vacaciones o de permiso que incluye hoy.</summary>
    public const string Vacation = "VACATION";
    public const string Leave = "LEAVE";

    public static readonly IReadOnlyList<string> Stored = [Active, Inactive, Retired];
}

/// <summary>Consultorio. Tabla <c>rooms</c>. Tampoco se borra: se desactiva.</summary>
public class Room : ITenantEntity, IBranchEntity
{
    /// <summary>La clínica (MC-01). La pone la API al guardar.</summary>
    public Guid InstitutionId { get; set; }

    public Guid Id { get; set; }

    /// <summary>La sede del consultorio (MC-02).</summary>
    public Guid BranchId { get; set; }

    public string Name { get; set; } = "";

    public bool Active { get; set; } = true;

    public DateTime CreatedAt { get; set; }
}
