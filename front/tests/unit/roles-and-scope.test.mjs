import { test } from "node:test"
import assert from "node:assert/strict"
import { hasModule, isHiddenHistory, limitsHistory } from "../../src/modules/auth/lib/modules.ts"
import { canLimitScope, staffScopeClosesSessions, staffScopeIssue } from "../../src/modules/saas/lib/staff-scope.ts"
import { needsBranchSelector, sortBranches, branchName } from "../../src/modules/institution/lib/branch-options.ts"

// Plan 14 (MC-03): módulos, alcance de la ficha y selectores de sede.
const medico = { role: "medico", modules: ["panel", "pacientes", "historia_clinica", "mi_agenda", "tratamientos"] }
const director = { role: "recepcion", modules: ["panel", "pacientes", "historia_clinica", "historias_todas"] }
const bodega = { role: "inventario", modules: ["panel", "inventario"] }

test("los módulos de la sesión deciden; sin módulos (demostración), los del rol de sistema", () => {
  assert.equal(hasModule(medico, "historia_clinica"), true)
  assert.equal(hasModule(medico, "citas"), false)
  assert.equal(hasModule(bodega, "inventario"), true)
  assert.equal(hasModule(bodega, "pacientes"), false)
  assert.equal(hasModule({ role: "medico", modules: [] }, "historia_clinica"), true)
  assert.equal(hasModule({ role: "admin", modules: [] }, "reportes"), true)
  assert.equal(hasModule(null, "panel"), false)
})

test("la historia se limita con historia_clinica y sin historias_todas", () => {
  assert.equal(limitsHistory(medico), true)
  assert.equal(limitsHistory(director), false)
  assert.equal(limitsHistory(bodega), false)
})

test("un 404 de la historia es «no es tu paciente» solo para quien ve la de sus pacientes", () => {
  assert.equal(isHiddenHistory(404, medico), true)
  assert.equal(isHiddenHistory(404, director), false)
  assert.equal(isHiddenHistory(500, medico), false)
  assert.equal(isHiddenHistory(undefined, medico), false)
})

test("con «Solo sus sedes» hace falta al menos una sede; el administrador siempre ve toda la clínica", () => {
  assert.equal(staffScopeIssue("sedes", [], "recepcion"), "Asigna al menos una sede para limitar el alcance.")
  assert.equal(staffScopeIssue("sedes", ["norte"], "recepcion"), null)
  assert.equal(staffScopeIssue("clinica", [], "recepcion"), null)
  assert.equal(staffScopeIssue("sedes", ["norte"], "admin"), "El administrador siempre ve toda la clínica.")
  assert.equal(canLimitScope("admin"), false)
  assert.equal(canLimitScope("inventario"), true)
})

test("las sesiones se cierran con otro alcance, o con otras sedes si ve solo las suyas", () => {
  assert.equal(staffScopeClosesSessions({ scope: "clinica", branchIds: ["a"] }, { scope: "sedes", branchIds: ["a"] }), true)
  assert.equal(staffScopeClosesSessions({ scope: "sedes", branchIds: ["a"] }, { scope: "sedes", branchIds: ["a", "b"] }), true)
  assert.equal(staffScopeClosesSessions({ scope: "sedes", branchIds: ["a", "b"] }, { scope: "sedes", branchIds: ["b", "a"] }), false)
  assert.equal(staffScopeClosesSessions({ scope: "clinica", branchIds: ["a"] }, { scope: "clinica", branchIds: ["b"] }), false)
})

test("el selector de sede aparece con dos o más sedes, la principal primero", () => {
  const norte = { id: "n", name: "Norte", isMain: false }
  const sur = { id: "s", name: "", label: "Sede 2", isMain: true }
  assert.equal(needsBranchSelector([norte]), false)
  assert.equal(needsBranchSelector([norte, sur]), true)
  assert.deepEqual(sortBranches([norte, sur]).map(branch => branch.id), ["s", "n"])
  assert.equal(branchName(sur), "Sede 2")
})
