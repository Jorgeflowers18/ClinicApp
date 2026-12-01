import { test } from "node:test"
import assert from "node:assert/strict"
import { toWhatsAppNumber } from "../../src/shared/lib/phone.ts"

// Números de ejemplo, sin datos de pacientes. La misma tabla que PhoneNumbersTests del back (MSG-03, W4).
for (const [phone, expected] of [
  ["0991234567", "+593991234567"],
  ["099 123 4567", "+593991234567"],
  ["(099) 123-4567", "+593991234567"],
  ["991234567", "+593991234567"],
  ["+593 99 123 4567", "+593991234567"],
  ["593991234567", "+593991234567"],
  ["+593 099 123 4567", "+593991234567"],
  ["+57 300 123 4567", "+573001234567"],
  ["+1 (305) 555-0100", "+13055550100"],
  ["022345678", null],
  ["02 234 5678", null],
  ["072345678", null],
  ["+593 2 234 5678", null],
  ["0991234", null],
  ["+12345", null],
  ["099123456a", null],
  ["", null],
  [null, null],
]) {
  test(`toWhatsAppNumber(${JSON.stringify(phone)})`, () => assert.equal(toWhatsAppNumber(phone), expected))
}
