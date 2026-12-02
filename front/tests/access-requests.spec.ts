import { expect, test } from "@playwright/test"

import { apiAs, login, ok, unique } from "./helpers/api"

// ADM-02: las solicitudes viven en el servidor. La envía alguien sin sesión desde otro navegador, y el admin la ve,
// la aprueba y crea la cuenta, que queda vinculada a la solicitud.
test("el admin ve una solicitud enviada desde otro navegador, la aprueba y crea su cuenta", async ({ page, browser }) => {
  const tag = unique()
  const email = `solicitud.${tag}@ejemplo.com`
  const username = `sol${tag}`

  const visitor = await browser.newContext()
  const other = await visitor.newPage()
  await other.goto("/solicitar-acceso")
  await other.getByLabel("Nombres", { exact: true }).fill("Rosa")
  await other.getByLabel("Apellidos", { exact: true }).fill(`Prueba ${tag}`)
  await other.getByRole("textbox", { name: "Correo electrónico", exact: true }).fill(email)
  await other.getByLabel("Nombre de usuario solicitado", { exact: true }).fill(username)
  // MC-01: la base E2E tiene dos clínicas; la solicitud va a la de su código.
  await other.getByLabel(/^Código de la clínica/).fill("demo")
  await other.getByRole("button", { name: "Enviar solicitud", exact: true }).click()
  await expect(other.locator("#auth-result")).toContainText("Recibimos tu solicitud")
  await visitor.close()

  await login(page, "admin")
  await page.goto("/accesos/solicitudes")
  await page.getByLabel("Buscar solicitudes").fill(email)
  await expect(page.getByText(email).first()).toBeVisible()
  await page.getByRole("button", { name: "Revisar", exact: true }).click()

  const review = page.getByRole("dialog", { name: "Revisar solicitud" })
  await expect(review).toContainText(`Usuario propuesto: ${username}`)
  await review.getByRole("button", { name: "Aprobar", exact: true }).click()

  // Al aprobar se abre la cuenta con los datos de la solicitud.
  const account = page.getByRole("dialog", { name: "Crear cuenta de acceso" })
  await expect(account.locator("#account-email")).toHaveValue(email)
  await expect(account.getByRole("textbox", { name: /Nombre de usuario/ })).toHaveValue(username)
  await account.getByRole("button", { name: "Crear cuenta", exact: true }).click()
  await expect(page.getByRole("dialog", { name: "Enlace para elegir la contraseña" })).toBeVisible()

  const api = await apiAs("admin")
  const [request] = await ok<Array<{ status: string; linkedUserId: string | null }>>(await api.get(`access-requests?search=${encodeURIComponent(email)}`))
  expect(request.status).toBe("created")
  expect(request.linkedUserId).toBeTruthy()
  const users = await ok<Array<{ id: string; email: string; username: string | null; status: string }>>(await api.get("users"))
  const user = users.find(item => item.email === email)
  expect(user?.id).toBe(request.linkedUserId)
  expect(user?.username).toBe(username)
  expect(user?.status).toBe("pending")
})
