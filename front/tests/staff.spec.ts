import { expect, test } from "@playwright/test"

import { apiAs, login, ok, unique } from "./helpers/api"

type StaffRow = {
  id: string; lastName: string; documentNumber: string; phone: string
  user: { email: string } | null; professional: { name: string; specialtyIds: string[] } | null
}

// ADM-05: la ficha del personal vive en el servidor. "Registrar profesional" guarda en una sola operación la persona,
// su documento, su teléfono y su perfil profesional; otro navegador la ve en el directorio.
test("registrar un profesional guarda su ficha completa en la API", async ({ page, browser }) => {
  const tag = unique()
  const admin = await apiAs("admin")
  const specialty = await ok<{ id: string; name: string }>(await admin.post("specialties", { data: { name: `Ficha E2E ${tag}`, description: "", active: true, professionalTypeIds: [] } }))

  await login(page, "admin")
  await page.goto("/accesos")
  await page.getByRole("button", { name: "Registrar profesional", exact: true }).click()
  const dialog = page.getByRole("dialog", { name: "Registrar profesional" })
  await dialog.getByLabel("Nombres *").fill("Lucía")
  await dialog.getByLabel("Apellidos *").fill(`Andrade ${tag}`)
  await dialog.getByLabel("Número de documento").fill(`PAS-${tag}`)
  await dialog.getByLabel("Teléfono").fill("0991234567")
  await dialog.getByRole("button", { name: "Perfil profesional" }).click()
  await dialog.getByRole("checkbox", { name: specialty.name }).click()
  await dialog.getByRole("button", { name: "Guardar perfil", exact: true }).click()
  await expect(dialog).toHaveCount(0)

  const staff = await ok<StaffRow[]>(await admin.get("staff"))
  const person = staff.find(item => item.lastName === `Andrade ${tag}`)
  expect(person?.documentNumber).toBe(`PAS-${tag}`)
  expect(person?.phone).toBe("0991234567")
  expect(person?.professional?.name).toBe(`Lucía Andrade ${tag}`)
  expect(person?.professional?.specialtyIds).toEqual([specialty.id])

  // Otro navegador, sin nada guardado, la ve en el directorio.
  const other = await browser.newContext()
  const second = await other.newPage()
  await login(second, "admin")
  await second.goto("/accesos")
  await expect(second.getByText(`Lucía Andrade ${tag}`).first()).toBeVisible()
  await other.close()
})

test("Mi perfil guarda el teléfono en la ficha de la cuenta", async ({ page }) => {
  await login(page, "recepcion")
  await page.goto("/perfil-usuario")
  await page.getByLabel("Teléfono").fill("022 345 678")
  await page.getByRole("button", { name: /^(Guardar cambios|Continuar)$/ }).click()
  await expect(page).not.toHaveURL(/\/perfil-usuario$/)

  const reception = await apiAs("recepcion")
  const me = await ok<{ phone: string }>(await reception.get("auth/me"))
  expect(me.phone).toBe("022 345 678")
})
