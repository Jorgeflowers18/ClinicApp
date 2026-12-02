import { expect, test } from "@playwright/test"

import { apiAs, createPatient, login, makeDoctorPatient, ok, unique } from "./helpers/api"

// Plan 14 (MC-03): la agenda y la historia del médico, el Jefe de inventario y el alcance en la ficha del personal.

test("el médico entra a Mi agenda sin poder agendar", async ({ page }) => {
  await login(page, "medico")
  await page.goto("/citas")
  await expect(page.getByRole("heading", { name: "Mi agenda", level: 1 })).toBeVisible()
  await expect(page.getByRole("button", { name: "Nueva cita" })).toHaveCount(0)
  await expect(page.getByRole("button", { name: "Bloquear horario" })).toHaveCount(0)
})

test("el médico abre la historia de su paciente, y la de otro muestra el aviso con la ficha", async ({ page }) => {
  const admin = await apiAs("admin")
  const doctor = await apiAs("medico")
  const tag = unique()
  const own = await createPatient(admin, `Propio${tag}`)
  const other = await createPatient(admin, `Ajeno${tag}`)
  await makeDoctorPatient(admin, doctor, own.id)

  await login(page, "medico")
  await page.goto(`/historial-clinico/paciente/${own.id}`)
  await expect(page.getByText(`Propio${tag} Prueba E2E`).first()).toBeVisible()
  await expect(page.getByText("Esta historia clínica no es de tus pacientes")).toHaveCount(0)

  await page.goto(`/historial-clinico/paciente/${other.id}`)
  await expect(page.getByText("Esta historia clínica no es de tus pacientes")).toBeVisible()
  await page.getByRole("button", { name: "Ver ficha del paciente" }).click()
  await expect(page).toHaveURL(new RegExp(`/pacientes/${other.id}$`))
  // La ficha sí la ve, pero no agenda (no tiene "Citas").
  await expect(page.getByRole("heading", { name: `Ajeno${tag} Prueba E2E` })).toBeVisible()
  await expect(page.getByRole("button", { name: "Agendar cita" })).toHaveCount(0)
})

test("el Jefe de inventario ve el Panel y el Inventario, y nada clínico", async ({ page }) => {
  await login(page, "bodega")
  const menu = page.getByRole("navigation", { name: "Navegación principal" })
  await expect(menu.getByRole("link", { name: "Inventario" })).toBeVisible()
  await expect(menu.getByRole("link", { name: "Panel" })).toBeVisible()
  for (const hidden of ["Pacientes", "Citas", "Historial clínico", "Finanzas", "Mensajería"]) {
    await expect(menu.getByRole("link", { name: hidden })).toHaveCount(0)
  }
  await page.goto("/inventario")
  await expect(page.getByRole("heading", { name: "Inventario", level: 1 })).toBeVisible()
})

test("el alcance «Solo sus sedes» pide una sede y se ve en el directorio", async ({ page }) => {
  const admin = await apiAs("admin")
  const tag = unique()
  const name = `Rosa Alcance ${tag}`
  const created = await ok<{ user: { email: string } }>(await admin.post("users", {
    data: { name, email: `alcance.${tag}@clinica.com`, role: "recepcion", professionalId: null },
  }))
  const profile = await ok<{ branches: Array<{ id: string; name: string; label?: string; isMain: boolean }> }>(await admin.get("institution/profile"))
  const main = profile.branches.find(branch => branch.isMain)!

  await login(page, "admin")
  await page.goto("/accesos")
  await page.getByRole("button", { name: `Acciones de ${name}` }).first().click()
  await page.getByRole("menuitem", { name: "Editar perfil" }).click()
  const dialog = page.getByRole("dialog", { name: "Editar perfil" })
  await dialog.getByRole("button", { name: "Sedes y alcance" }).click()
  await dialog.getByLabel("Alcance").click()
  await page.getByRole("option", { name: "Solo sus sedes asignadas" }).click()
  await dialog.getByRole("button", { name: "Guardar perfil", exact: true }).click()
  await expect(dialog.getByText("Asigna al menos una sede para limitar el alcance.")).toBeVisible()

  await dialog.getByRole("checkbox", { name: main.label || main.name }).click()
  await dialog.getByRole("button", { name: "Guardar perfil", exact: true }).click()
  await expect(dialog).toHaveCount(0)
  await expect(page.getByText(`Se cerraron las sesiones de ${name}`)).toBeVisible()
  await expect(page.getByRole("row", { name: new RegExp(name) }).getByText("Solo sus sedes")).toBeVisible()

  const staff = await ok<Array<{ user: { email: string } | null; scope: string; branchIds: string[] }>>(await admin.get("staff"))
  const person = staff.find(item => item.user?.email === created.user.email)
  expect(person?.scope).toBe("sedes")
  expect(person?.branchIds).toEqual([main.id])
})
