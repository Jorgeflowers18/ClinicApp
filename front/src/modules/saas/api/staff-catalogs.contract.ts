import type { ProfessionalType, Specialty } from "../types"

/** Con la API, cuántos profesionales lo tienen (activos o no). */
export type ServerProfessionalType = ProfessionalType & { professionalCount: number }
export type ServerSpecialty = Specialty & { professionalTypeIds: string[]; professionalCount: number }

/**
 * Catálogos de tipos de profesionales y especialidades (ADM-04). Leer: cualquier sesión. Guardar: módulo
 * `administracion` (`403` si no). No se borran: se desactivan.
 *
 * El servidor valida: nombre repetido sin tildes ni mayúsculas (`409` `errors.name`), tipos compatibles que no
 * existen (`400`) o inactivos nuevos (`409` `errors.professionalTypeIds`).
 */
export interface StaffCatalogsApi {
  /** Por nombre, también los inactivos. */
  listTypes(signal?: AbortSignal): Promise<ServerProfessionalType[]>
  /** Sin `id` lo crea. Activar o desactivar es guardarlo con `active`. */
  saveType(type: Pick<ProfessionalType, "name" | "description" | "active"> & { id?: string }): Promise<ServerProfessionalType>
  listSpecialties(signal?: AbortSignal): Promise<ServerSpecialty[]>
  saveSpecialty(specialty: Pick<Specialty, "name" | "description" | "active" | "professionalTypeIds"> & { id?: string }): Promise<ServerSpecialty>
}
