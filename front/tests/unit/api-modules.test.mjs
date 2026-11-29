import { test } from "node:test"
import assert from "node:assert/strict"
import { modulesOf, sectionField, sectionsOf } from "../../src/modules/saas/lib/api-modules.ts"

// Los mismos ids y en el mismo orden que back/src/ClinicApp.Api/Modules/Auth/AccessModules.cs (ADM-03).
const apiModules = ["panel", "pacientes", "citas", "historia_clinica", "tratamientos", "inventario", "mensajeria", "finanzas", "reportes", "accesos", "administracion", "perfil_institucional"]

test("los 12 módulos de la API tienen sección y vuelven sin perder ninguno", () => {
  const sections = sectionsOf(apiModules)
  assert.equal(new Set(sections).size, 12)
  assert.deepEqual(modulesOf(sections), apiModules)
})

test("las secciones usan las etiquetas de la navegación", () => {
  assert.deepEqual(sectionsOf(["historia_clinica", "accesos", "administracion"]), ["Historia clínica", "Personal y accesos", "Administración"])
})

test("un módulo o una sección desconocidos se ignoran", () => {
  assert.deepEqual(sectionsOf(["panel", "contabilidad"]), ["Panel"])
  assert.deepEqual(modulesOf(["Panel", "Otra"]), ["panel"])
})

test("el error de la API en modules se muestra en sections", () => {
  assert.equal(sectionField("modules"), "sections")
  assert.equal(sectionField("name"), "name")
})
