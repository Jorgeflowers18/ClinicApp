/**
 * Los módulos de la sesión (ADM-03, MC-03): lo que el servidor permite. El front los usa para mostrar u ocultar
 * acciones, nunca para decidir: quien decide es la API.
 */
type ModulesUser = { role: string; modules: readonly string[] }

/**
 * Los módulos de los roles de sistema, como `AccessModules.BuiltinGrants` en la API. Solo se usan sin `modules`
 * (la demostración), igual que el servidor con un token sin el claim.
 */
const builtinModules: Record<string, readonly string[]> = {
  recepcion: ["panel", "pacientes", "citas", "tratamientos", "inventario", "mensajeria", "finanzas"],
  medico: ["panel", "pacientes", "historia_clinica", "mi_agenda", "tratamientos"],
  inventario: ["panel", "inventario"],
}

export function hasModule(user: ModulesUser | null | undefined, module: string) {
  if (!user) return false
  if (user.modules.length) return user.modules.includes(module)
  return user.role === "admin" || (builtinModules[user.role] ?? []).includes(module)
}

/**
 * MC-03 D6: con "Historia clínica" y sin "Todas las historias clínicas", la historia es solo de sus pacientes (los que
 * tienen con su profesional una cita no cancelada, una atención o un tratamiento realizado).
 */
export const limitsHistory = (user: ModulesUser | null | undefined) =>
  hasModule(user, "historia_clinica") && !hasModule(user, "historias_todas")

/**
 * ¿La API ocultó la historia de este paciente? Responde `404` "Paciente no encontrado" a quien solo ve la de sus
 * pacientes, aunque el paciente exista.
 */
export const isHiddenHistory = (status: number | undefined, user: ModulesUser | null | undefined) =>
  status === 404 && limitsHistory(user)
