/**
 * El alcance de una persona en la clínica (MC-03): toda la clínica o solo sus sedes asignadas. Las mismas reglas que
 * valida la API (`StaffController.ApplyScope`), para avisar antes de guardar.
 */
import type { StaffScope } from "@/modules/auth/types/auth.types"

export type { StaffScope }

export const staffScopeLabels: Record<StaffScope, string> = {
  clinica: "Ve toda la clínica",
  sedes: "Solo sus sedes asignadas",
}

/** Lo que se muestra en la lista y en el perfil. */
export const staffScopeSummary: Record<StaffScope, string> = {
  clinica: "Toda la clínica",
  sedes: "Solo sus sedes",
}

/** El administrador siempre ve toda la clínica: no se le ofrece el alcance. */
export const canLimitScope = (role: string | null | undefined) => role !== "admin"

/** El error del alcance, o null. Con "Solo sus sedes" hace falta al menos una sede. */
export function staffScopeIssue(scope: StaffScope, branchIds: readonly string[], role: string | null | undefined) {
  if (scope !== "sedes") return null
  if (!canLimitScope(role)) return "El administrador siempre ve toda la clínica."
  return branchIds.length ? null : "Asigna al menos una sede para limitar el alcance."
}

type ScopeState = { scope: StaffScope; branchIds: readonly string[] }

/**
 * ¿La API cerrará las sesiones de la persona en esta clínica? Con otro alcance, o con otras sedes cuando el alcance es
 * "sus sedes": la sesión nueva trae lo que puede ver.
 */
export function staffScopeClosesSessions(before: ScopeState, after: ScopeState) {
  if (before.scope !== after.scope) return true
  if (after.scope !== "sedes") return false
  const previous = new Set(before.branchIds), next = new Set(after.branchIds)
  return previous.size !== next.size || [...next].some(id => !previous.has(id))
}
