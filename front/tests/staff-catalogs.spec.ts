import { expect, test } from "@playwright/test"

import { apiAs, login, ok, unique } from "./helpers/api"

// ADM-04: los tipos y las especialidades viven en el servidor. Lo que el admin guarda en un navegador lo ve otro,
// sin nada guardado, y la API lo devuelve.
test("una especialidad creada desde Administración se guarda en la API y la ve otro navegador", async ({ page, browser }) => {
  const tag = unique()
  const admin = await apiAs("admin")
  const type = await ok<{ id: string; name: string }>(await admin.post("professional-types", { data: { name: `Cirujano ${tag}`, description: "", active: true } }))

  await login(page, "admin")
  await page.goto("/administracion?seccion=especialidades")
  await page.getByRole("button", { name: /^Nueva/ }).first().click()
  const editor = page.getByRole("dialog", { name: "Nueva especialidad" })
  await editor.getByLabel("Nombre *").fill(`Cirugía guiada ${tag}`)
  await editor.getByRole("checkbox", { name: type.name }).click()
  await editor.getByRole("button", { name: "Guardar especialidad", exact: true }).click()
  await expect(editor).toHaveCount(0)
  await expect(page.getByText(`Cirugía guiada ${tag}`).first()).toBeVisible()

  // Otro navegador, sin localStorage: la misma especialidad, con su tipo compatible.
  const other = await browser.newContext()
  const second = await other.newPage()
  await login(second, "admin")
  await second.goto("/administracion?seccion=especialidades")
  const row = second.getByRole("row", { name: new RegExp(`Cirugía guiada ${tag}`) })
  await expect(row).toBeVisible()
  await expect(row).toContainText(type.name)
  await other.close()

  const specialties = await ok<Array<{ name: string; professionalTypeIds: string[] }>>(await admin.get("specialties"))
  expect(specialties.find(item => item.name === `Cirugía guiada ${tag}`)?.professionalTypeIds).toEqual([type.id])
})
