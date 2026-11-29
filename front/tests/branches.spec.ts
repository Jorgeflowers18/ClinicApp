import { expect, test } from "@playwright/test"

import { apiAs, login, ok, unique } from "./helpers/api"

// ADM-07: activar o desactivar una sede se guarda en la API, y una sede con personal no se elimina.
test("desactivar una sede con personal la conserva, y eliminarla responde que tiene personal", async ({ page }) => {
  const tag = unique()
  const admin = await apiAs("admin")
  const name = `Sede E2E ${tag}`

  // Una sede nueva que no es la principal (la principal no se desactiva), conservando las que ya existen, con una
  // persona asignada.
  const profile = await ok(await admin.get("institution/profile"))
  const keep = profile.branches.map(({ id, name, address, phone, hours, isMain }: Record<string, unknown>) => ({ id, name, address, phone, hours, isMain }))
  if (!keep.some((item: { isMain: boolean }) => item.isMain)) keep.push({ id: null, name: `Matriz ${tag}`, address: "", phone: "", hours: "", isMain: true })
  const saved = await ok(await admin.put("institution/profile", {
    data: { ...profile, branches: [...keep, { id: null, name, address: "Quito", phone: "", hours: "", isMain: false }] },
  }))
  const branch = saved.branches.find((item: { name: string }) => item.name === name)
  expect(branch.active).toBe(true)
  const [specialty] = await ok<Array<{ id: string }>>(await admin.get("specialties"))
  await ok(await admin.post("staff", {
    data: {
      firstName: "Sara", lastName: `Sede ${tag}`, documentType: "otro", documentNumber: "", phone: "", branchIds: [branch.id],
      professional: { registrationNumber: "", professionalTypeId: null, specialtyIds: [specialty.id], status: "ACTIVE" },
    },
  }))

  await login(page, "admin")
  await page.goto("/administracion/sedes")
  const row = page.getByRole("row", { name: new RegExp(name) })

  // Desactivar: lo guarda la API.
  await page.getByRole("button", { name: `Acciones de sede ${name}` }).first().click()
  await page.getByRole("menuitem", { name: "Desactivar sede" }).click()
  await page.getByRole("alertdialog").getByRole("button", { name: "Desactivar" }).click()
  await expect(row.getByText(/Inactiv/)).toBeVisible()
  const read = await ok(await admin.get("institution/profile"))
  expect(read.branches.find((item: { id: string }) => item.id === branch.id).active).toBe(false)

  // Eliminarla: el servidor responde que tiene personal, y la sede sigue.
  await page.getByRole("button", { name: `Acciones de sede ${name}` }).first().click()
  await page.getByRole("menuitem", { name: "Eliminar sede" }).click()
  await page.getByRole("alertdialog").getByRole("button", { name: "Eliminar sede" }).click()
  await expect(page.getByText(`La sede «${name}» tiene personal asignado. Desactívala para conservar su historial.`)).toBeVisible()
  const after = await ok(await admin.get("institution/profile"))
  expect(after.branches.some((item: { id: string }) => item.id === branch.id)).toBe(true)

  // Activarla otra vez.
  await page.keyboard.press("Escape")
  await page.getByRole("button", { name: `Acciones de sede ${name}` }).first().click()
  await page.getByRole("menuitem", { name: "Activar sede" }).click()
  await page.getByRole("alertdialog").getByRole("button", { name: "Activar" }).click()
  await expect(row.getByText(/Inactiv/)).toHaveCount(0)
})
