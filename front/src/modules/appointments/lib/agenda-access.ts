/**
 * MC-03 D7: con el módulo "Mi agenda" y sin "Citas" (el Personal médico), la agenda es de solo lectura: la API trae
 * solo sus citas, en todas las sedes, y no deja crear, mover, cancelar ni bloquear horarios. En la demostración no
 * hay módulos de la API: la agenda sigue completa (decide `DemoPermission`).
 */
export const isAgendaReadOnly = (modules: readonly string[] | undefined) =>
  !!modules && modules.includes("mi_agenda") && !modules.includes("citas")
