import type { AccessRequest } from "@/modules/saas/types"

export type AccessRequestReviewStatus = "reviewed" | "approved" | "rejected"

/**
 * Revisión de solicitudes de acceso (solo admin; `403` si no). Las solicitudes se envían con
 * `authApi.requestAccess` desde la pantalla pública.
 *
 * Se devuelven con la forma `AccessRequest` de la pantalla de accesos: `state` es el estado, `userId` la cuenta
 * vinculada y `personId` la persona elegida al aprobar (el id del directorio: una cuenta, o `professional:<id>`
 * para un profesional sin cuenta).
 *
 * El servidor valida los cambios de estado (`409` `errors.status`) y que la solicitud esté aprobada antes de
 * vincularla o de crear su cuenta.
 */
export interface AccessRequestsApi {
  /** De la última actualizada a la más antigua. */
  list(signal?: AbortSignal): Promise<AccessRequest[]>
  /** `personId` solo al aprobar. */
  changeStatus(id: string, status: AccessRequestReviewStatus, personId?: string): Promise<AccessRequest>
  /** Vincula la solicitud aprobada con una cuenta que ya existe. Repetirlo con la misma cuenta no cambia nada. */
  link(id: string, userId: string): Promise<AccessRequest>
}
