import { test } from "node:test"
import assert from "node:assert/strict"
import { isAgendaReadOnly } from "../../src/modules/appointments/lib/agenda-access.ts"
import { opensSection, sectionsOf } from "../../src/modules/saas/lib/api-modules.ts"

// MC-03 D7: el Personal médico tiene "Mi agenda" y no "Citas".
const medico = ["panel", "pacientes", "historia_clinica", "mi_agenda", "tratamientos"]
const recepcion = ["panel", "pacientes", "citas", "tratamientos", "inventario", "mensajeria", "finanzas"]

test("con Mi agenda y sin Citas, la agenda es de solo lectura", () => {
  assert.equal(isAgendaReadOnly(medico), true)
})

test("con Citas (también con Mi agenda) se agenda; sin módulos (demostración), también", () => {
  assert.equal(isAgendaReadOnly(recepcion), false)
  assert.equal(isAgendaReadOnly([...recepcion, "mi_agenda"]), false)
  assert.equal(isAgendaReadOnly(undefined), false)
  assert.equal(isAgendaReadOnly([]), false)
})

test("Mi agenda abre la pantalla de Citas; sin ninguno de los dos, no", () => {
  assert.equal(opensSection(sectionsOf(medico), "Citas"), true)
  assert.equal(opensSection(sectionsOf(["panel", "inventario"]), "Citas"), false)
  assert.equal(opensSection(sectionsOf(medico), "Inventario"), false)
})

test("los módulos nuevos tienen su sección", () => {
  assert.deepEqual(sectionsOf(["mi_agenda", "historias_todas"]), ["Mi agenda", "Todas las historias clínicas"])
})
