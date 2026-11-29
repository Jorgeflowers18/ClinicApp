import { expect, test } from "@playwright/test"

import { activeRoom, apiAs, createPatient, inDays, login, ok, today, unique } from "./helpers/api"

// ADM-06: las vacaciones se guardan como un periodo en la API. Desde ese momento la agenda no acepta citas con el
// profesional en esos días, y el calendario las muestra.
test("vacaciones desde Editar perfil bloquean la agenda y se ven en el calendario", async ({ page }) => {
  const tag = unique()
  const admin = await apiAs("admin")
  const [specialty] = await ok<Array<{ id: string }>>(await admin.get("specialties"))
  const person = await ok<{ professional: { id: string } }>(await admin.post("staff", {
    data: {
      firstName: "Vera", lastName: `Vacaciones ${tag}`, documentType: "otro", documentNumber: "", phone: "", branchIds: [],
      professional: { registrationNumber: "", professionalTypeId: null, specialtyIds: [specialty.id], status: "ACTIVE" },
    },
  }))
  const name = `Vera Vacaciones ${tag}`

  await login(page, "admin")
  await page.goto("/accesos")
  await page.getByRole("button", { name: `Acciones de ${name}` }).first().click()
  await page.getByRole("menuitem", { name: "Editar perfil" }).click()
  const dialog = page.getByRole("dialog", { name: "Editar perfil" })
  await dialog.getByRole("button", { name: "Perfil profesional" }).click()
  await dialog.getByLabel("Estado profesional").click()
  await page.getByRole("option", { name: "Vacaciones" }).click()
  await dialog.getByLabel("Fecha de inicio").fill(today())
  await dialog.getByLabel("Fecha de finalización").fill(inDays(2))
  await dialog.getByRole("button", { name: "Guardar perfil", exact: true }).click()
  await expect(dialog).toHaveCount(0)

  // El periodo está en la API y el profesional figura de vacaciones hoy.
  const professional = await ok<{ effectiveStatus: string; currentAbsence: { to: string } | null }>(await admin.get(`professionals/${person.professional.id}`))
  expect(professional.effectiveStatus).toBe("VACATION")
  expect(professional.currentAbsence?.to).toBe(inDays(2))

  // La agenda no acepta citas con él en esos días.
  const patient = await createPatient(admin, `Paciente ${tag}`)
  const room = await activeRoom(admin)
  const rejected = await admin.post("appointments", {
    data: { patientId: patient.id, professionalId: person.professional.id, treatmentId: "", roomId: room.id, date: inDays(1), startTime: "09:00", endTime: "09:30", notes: "" },
  })
  expect(rejected.status()).toBe(409)
  expect((await rejected.json()).title).toBe("El profesional estará de vacaciones en la fecha seleccionada.")

  // El calendario de Citas lo muestra en los días visibles.
  await page.goto("/citas")
  await expect(page.getByText(`Vacaciones · ${name}`).filter({ visible: true }).first()).toBeVisible()

  // El formulario de cita no lo ofrece en un día de vacaciones, y sí fuera del periodo.
  await page.getByRole("button", { name: "Nueva cita" }).first().click()
  const form = page.getByRole("dialog", { name: "Nueva cita" })
  await form.locator("#date").fill(inDays(1))
  await form.locator("#professionalId").click()
  await expect(page.getByRole("option").first()).toBeVisible() // la lista ya cargó: los demás sí aparecen
  await expect(page.getByRole("option", { name: new RegExp(name) })).toHaveCount(0)
  await page.keyboard.press("Escape")
  await form.locator("#date").fill(inDays(5))
  await form.locator("#professionalId").click()
  await expect(page.getByRole("option", { name: new RegExp(name) }).first()).toBeVisible()
})
