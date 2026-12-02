/**
 * Puente entre los módulos de la API (ADM-03, ids estables como `historia_clinica`) y las secciones que usa la
 * pantalla de accesos (`navigationSections`, cuyo id es la etiqueta: "Historia clínica"). La demostración sigue con
 * las etiquetas; con la API se traduce aquí, al leer y al guardar.
 */
export const sectionByModule = {
  panel: "Panel",
  pacientes: "Pacientes",
  citas: "Citas",
  historia_clinica: "Historia clínica",
  mi_agenda: "Mi agenda",
  historias_todas: "Todas las historias clínicas",
  tratamientos: "Tratamientos",
  inventario: "Inventario",
  mensajeria: "Mensajería",
  finanzas: "Finanzas",
  reportes: "Reportes",
  accesos: "Personal y accesos",
  administracion: "Administración",
  perfil_institucional: "Perfil institucional",
} as const satisfies Record<string, string>

export type ApiModule = keyof typeof sectionByModule

const moduleBySection = Object.fromEntries(Object.entries(sectionByModule).map(([module, section]) => [section, module])) as Record<string, ApiModule>

/** Secciones de la pantalla a partir de los módulos de la API. Un módulo desconocido se ignora. */
export const sectionsOf = (modules: readonly string[]): string[] =>
  modules.flatMap(module => module in sectionByModule ? [sectionByModule[module as ApiModule]] : [])

/**
 * ¿Abre la pantalla de esa sección? Igual que la API (MC-03 D7): "Mi agenda" abre la agenda ("Citas") en modo de
 * solo lectura, con las citas propias.
 */
export const opensSection = (sections: readonly string[], section: string) =>
  sections.includes(section) || (section === "Citas" && sections.includes("Mi agenda"))

/** Módulos de la API a partir de las secciones de la pantalla. */
export const modulesOf = (sections: readonly string[]) => sections.flatMap(section => moduleBySection[section] ? [moduleBySection[section]] : [])

/** Los campos de error de la API (`modules`) se muestran en el campo del formulario (`sections`). */
export const sectionField = (field: string) => field === "modules" ? "sections" : field
