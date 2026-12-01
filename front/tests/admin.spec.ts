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
  const email = catalog.templates.filter((template: { channel: string }) => template.channel === "email")
  expect(email.map((template: { type: string }) => template.type)).toEqual(
    ["confirmacion_cita", "recordatorio_cita", "reprogramacion_cita", "cancelacion_cita", "recuperacion_contrasena", "invitacion"])
  const confirmation = email[0], recovery = email[4]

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

test("las plantillas de whatsapp se configuran, se sincronizan y solo se activan aprobadas", async ({ page }) => {
  const api = await apiAs("admin")
  const catalog = await ok(await api.get("messaging/templates"))
  const reminder = catalog.templates.find((template: { type: string; channel: string }) => template.type === "recordatorio_cita" && template.channel === "whatsapp")
  const restore = { templateName: reminder.provider.templateName, language: reminder.provider.language, variables: reminder.variables.map((variable: { token: string }) => variable.token), active: false }
  try {
    await login(page, "admin")
    await page.goto("/notificaciones?seccion=template")
    await page.getByRole("button", { name: /Recordatorio de cita\s*WhatsApp/ }).click()
    await expect(page.locator("#template-whatsapp-body")).toHaveAttribute("readonly", "")
    await expect(page.locator("#template-whatsapp-body")).toHaveValue(/\{\{1\}\}/)
    await expect(page.getByRole("switch", { name: "Enviar este mensaje" })).toBeDisabled()

    // El nombre de Meta se valida antes de enviar.
    await page.locator("#template-provider-name").fill("Mal Nombre")
    await page.getByRole("button", { name: "Guardar plantilla" }).click()
    await expect(page.getByText("El nombre en Meta solo admite minúsculas, números y guion bajo (hasta 100).")).toBeVisible()
    await page.locator("#template-provider-name").fill(restore.templateName)

    // En desarrollo (proveedor "log") sincronizar da por aprobadas las que tienen nombre; ahí se puede activar.
    await page.getByRole("button", { name: "Sincronizar con Meta" }).click()
    await expect(page.getByText("Plantillas sincronizadas con Meta")).toBeVisible()
    await page.getByRole("button", { name: /Recordatorio de cita\s*WhatsApp/ }).click()
    await expect(page.getByRole("switch", { name: "Enviar este mensaje" })).toBeEnabled()
    await page.getByRole("switch", { name: "Enviar este mensaje" }).click()
    await page.getByRole("button", { name: "Guardar plantilla" }).click()
    await expect(page.getByText("Plantilla guardada")).toBeVisible()
    const saved = (await ok(await api.get("messaging/templates"))).templates.find((template: { id: string }) => template.id === reminder.id)
    expect(saved.active).toBe(true)
    expect(saved.provider.status).toBe("aprobada")
  } finally {
    await ok(await api.put(`messaging/templates/${reminder.id}`, { data: restore }))
  }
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
