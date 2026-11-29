/** Vacaciones o permiso de un profesional (ADM-06). Fechas "YYYY-MM-DD", inclusivas, en hora de la clínica. */
export interface ProfessionalAbsencePeriod {
  id: string
  professionalId: string
  professionalName: string
  type: "VACATION" | "LEAVE"
  from: string
  to: string
  note: string
}

export interface AbsenceInput {
  type: "VACATION" | "LEAVE"
  from: string
  to: string
  note?: string
}

/**
 * Vacaciones y permisos (ADM-06). Los de un profesional: módulo `accesos`. Los de un rango (calendario): `citas` o
 * `accesos`.
 *
 * El servidor valida: fechas (`400` `errors.to`), periodos que se cruzan (`409` `errors.from`). Las citas que ya caen
 * dentro no se cancelan: `conflictingAppointments` dice cuántas son.
 */
export interface AbsencesApi {
  create(professionalId: string, input: AbsenceInput): Promise<{ absence: ProfessionalAbsencePeriod; conflictingAppointments: number }>
  update(professionalId: string, absenceId: string, input: AbsenceInput): Promise<{ absence: ProfessionalAbsencePeriod; conflictingAppointments: number }>
  remove(professionalId: string, absenceId: string): Promise<void>
  /** Los periodos que tocan el rango (máximo 366 días). */
  range(from: string, to: string, signal?: AbortSignal): Promise<ProfessionalAbsencePeriod[]>
}
