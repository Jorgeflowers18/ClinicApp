namespace ClinicApp.Api.Common.Tenancy;

/// <summary>
/// Entidad de una sede (MC-03): con alcance <c>sedes</c>, el filtro global la limita a las sedes de la sesión
/// (<see cref="TenantQueryFilters"/>). Los bloqueos de horario, con sede opcional, se filtran aparte.
/// </summary>
public interface IBranchEntity
{
    Guid BranchId { get; }
}

/// <summary>
/// Parte de la historia clínica de un paciente (MC-03 D6): con <c>historia_clinica</c> y sin <c>historias_todas</c>, el
/// filtro global la limita a los pacientes de la sesión.
/// </summary>
public interface IClinicalHistoryEntity
{
    Guid PatientId { get; }
}
