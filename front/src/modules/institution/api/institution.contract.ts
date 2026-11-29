import type { InstitutionProfile, PublicInstitution } from "../types/institution.types"

/**
 * Perfil de la clínica. `institution.http.ts` lo cumple con la API.
 */
export interface InstitutionApi {
  /** Nombre y marca para el inicio de sesión, sin sesión. */
  getPublic(signal?: AbortSignal): Promise<PublicInstitution>
  getProfile(signal?: AbortSignal): Promise<InstitutionProfile>
  /** Reemplaza el perfil completo, sedes incluidas (solo admin). Devuelve el perfil guardado, con los ids de las sedes. */
  saveProfile(profile: InstitutionProfile): Promise<InstitutionProfile>
  /**
   * Activa o desactiva una sede (ADM-07, módulo `administracion`). La principal no se desactiva (`409`). Al guardar el
   * perfil, el estado de cada sede se conserva. Quitar una sede con personal asignado da `409` en `saveProfile`.
   */
  setBranchActive(id: string, active: boolean): Promise<void>
}

