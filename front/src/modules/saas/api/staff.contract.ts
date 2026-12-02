import type { ServerPerson } from "../lib/server-people"
import type { StaffScope } from "@/modules/auth/types/auth.types"

/** La ficha que se guarda (ADM-05, F5): datos personales, sedes y, si es profesional, su perfil profesional. */
export interface StaffMemberInput {
  firstName: string
  lastName: string
  documentType: string
  documentNumber: string
  phone: string
  branchIds: string[]
  /**
   * MC-03: toda la clínica o solo sus sedes. Sin él, se conserva. El administrador siempre `clinica` y, con `sedes`,
   * al menos una sede (`400` en `scope`). Cambiarlo cierra las sesiones de la persona en esta clínica.
   */
  scope?: StaffScope
  /**
   * Sin él, el profesional (si tiene) no cambia; con él, se crea si no tenía. `status`: ACTIVE, INACTIVE o RETIRED
   * (ADM-06); vacaciones y permisos son periodos aparte (`absencesApi`).
   */
  professional?: { registrationNumber: string; professionalTypeId: string | null; specialtyIds: string[]; status: "ACTIVE" | "INACTIVE" | "RETIRED" }
}

/**
 * Ficha del personal (ADM-05, módulo `accesos`; `403` si no). Cada fila es una persona con su cuenta y su profesional,
 * con la forma `ServerPerson` del directorio (`id` es el de la ficha).
 *
 * El servidor valida: cédula (`400` `errors.documentNumber`), documento repetido (`409`), teléfono (`400`), sedes que no
 * existen (`409` `errors.branchIds`) y las especialidades y el tipo como en ADM-04.
 */
export interface StaffApi {
  list(signal?: AbortSignal): Promise<ServerPerson[]>
  /** "Registrar profesional": la persona y su profesional. */
  create(input: StaffMemberInput): Promise<ServerPerson>
  /** La ficha completa, en una transacción. `futureAppointments`: si se desactivó su profesional. */
  update(id: string, input: StaffMemberInput): Promise<{ person: ServerPerson; futureAppointments: number }>
}
