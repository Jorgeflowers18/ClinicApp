import { test } from "node:test"
import assert from "node:assert/strict"
import { institutionChanged } from "../../src/modules/auth/lib/institution-switch.ts"

// MC-01, plan 13 § 3.4: una pestaña recarga solo si su sesión pasó a otra clínica.
test("otra clínica es un cambio", () => {
  assert.equal(institutionChanged("clinica-a", "clinica-b"), true)
})

test("la misma clínica no es un cambio", () => {
  assert.equal(institutionChanged("clinica-a", "clinica-a"), false)
})

test("sin clínica antes o después no es un cambio (primer ingreso, demostración)", () => {
  assert.equal(institutionChanged(undefined, "clinica-a"), false)
  assert.equal(institutionChanged(null, "clinica-a"), false)
  assert.equal(institutionChanged("clinica-a", undefined), false)
  assert.equal(institutionChanged("", "clinica-a"), false)
})
