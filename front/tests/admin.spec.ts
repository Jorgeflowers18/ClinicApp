import { expect, test } from "@playwright/test"

import { apiAs, login, ok, unique } from "./helpers/api"

test("el nombre de la clínica se guarda en la API y lo ve el inicio de sesión sin sesión", async ({ page, browser }) => {
  const api = await apiAs("admin")
  const before = await ok(await api.get("institution/profile"))
  const name = `Clínica E2E ${unique()}`
  try {
    await login(page, "admin")
    await page.goto("/perfil-institucion")
    await page.locator("#institution-profile-name").fill(name)
    await page.getByRole("button", { name: "Guardar cambios", exact: true }).click()
    await expect(page.getByText("Cambios guardados")).toBeVisible()
    await expect(page.locator("[data-institution-name]").first()).toHaveText(name)

    const anonymous = await browser.newPage()
    await anonymous.goto("/login")
    await expect(anonymous.locator(".auth-brand h1")).toHaveText(name)
    await anonymous.close()

    // Un RUC de 12 dígitos lo rechaza el servidor, en su campo.
    await page.locator("#institution-profile-ruc").fill("123456789012")
    await page.getByRole("button", { name: "Guardar cambios", exact: true }).click()
    await expect(page.locator("#institution-error-ruc")).toHaveText("El RUC debe tener 13 dígitos")
  } finally {
    await ok(await api.put("institution/profile", { data: { ...before, name: before.name } }))
  }
})

test("las alertas del encabezado salen de una sola petición", async ({ page }) => {
  const requests: string[] = []
  page.on("request", (request) => { const url = new URL(request.url()); if (url.pathname.startsWith("/api/") && !url.pathname.startsWith("/api/auth")) requests.push(url.pathname) })
  await login(page, "recepcion")
  await expect.poll(() => requests.includes("/api/alerts")).toBe(true)
  // Sin listados completos de pacientes ni de inventario para armar las alertas.
  expect(requests.filter((path) => path === "/api/patients" || path === "/api/inventory/items").length).toBe(0)
})

test("las plantillas por tipo validan sus variables en el servidor y las del personal son de solo lectura", async ({ page }) => {
  const api = await apiAs("admin")
  const catalog = await ok(await api.get("messaging/templates"))
  expect(catalog.templates.map((template: { type: string }) => template.type)).toEqual(
    ["confirmacion_cita", "recordatorio_cita", "reprogramacion_cita", "cancelacion_cita", "recuperacion_contrasena", "invitacion"])
  const confirmation = catalog.templates[0], recovery = catalog.templates[4]

  const unknown = await api.put(`messaging/templates/${confirmation.id}`, { data: { subject: confirmation.subject, body: "Hola [sede], tu cita.", active: true } })
  expect(unknown.status()).toBe(400)
  expect((await unknown.json()).errors.body[0]).toBe("La variable [sede] no existe. Usa las variables del editor.")
  expect((await api.put(`messaging/templates/${recovery.id}`, { data: { subject: recovery.subject, body: recovery.body, active: true } })).status()).toBe(409)

  await login(page, "admin")
  await page.goto("/notificaciones")
  await page.getByRole("tab", { name: "Plantillas de mensajes" }).click()
  await expect(page.locator("#template-subject")).toHaveValue(confirmation.subject)
  // Con una variable que no corresponde, el editor avisa antes de guardar y no llama al servidor.
  await page.locator("#template-body").fill("Hola [enlace], tu cita está agendada.")
  await page.getByRole("button", { name: "Guardar plantilla" }).click()
  await expect(page.getByText("La variable [enlace] no se puede usar en esta plantilla.")).toBeVisible()

  // Cambiar de plantilla con cambios sin guardar pide confirmación.
  await page.getByRole("button", { name: /Recuperación de contraseña/ }).click()
  await page.getByRole("button", { name: "Descartar cambios" }).click()
  await expect(page.getByText(/Solo lectura: lleva el enlace/)).toBeVisible()
  await expect(page.locator("#template-body")).toHaveAttribute("readonly", "")
  await expect(page.getByRole("button", { name: "Guardar plantilla" })).toHaveCount(0)
  expect((await ok(await api.get("messaging/templates"))).templates[0].body).toBe(confirmation.body)
})

test("los reportes leen la API y un periodo de más de 366 días se rechaza", async ({ page }) => {
  const api = await apiAs("admin")
  const summary = await ok(await api.get("reports/summary?from=2026-01-01&to=2026-01-31"))
  expect(summary).toHaveProperty("patientsTotal")
  const tooLong = await api.get("reports/summary?from=2024-01-01&to=2026-01-01")
  expect(tooLong.status()).toBe(400)

  await login(page, "admin")
  await page.goto("/reportes")
  await expect(page.getByRole("heading", { name: /Reportes/ }).first()).toBeVisible()
  await expect(page.getByRole("alert")).toHaveCount(0)
})

test("recepción no entra a reportes y el médico no entra a inventario", async ({ page, browser }) => {
  await login(page, "recepcion")
  await page.goto("/reportes")
  await expect(page).toHaveURL(/\/403$/)

  // El médico en un contexto propio (la página 403 no tiene el menú de usuario para cerrar sesión).
  const context = await browser.newContext()
  try {
    const doctor = await context.newPage()
    await login(doctor, "medico")
    await doctor.goto("/inventario")
    await expect(doctor).toHaveURL(/\/403$/)
  } finally {
    await context.close()
  }
})
