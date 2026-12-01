import { expect, request, test } from "@playwright/test"

import { apiAs, apiUrl, ok, unique } from "./helpers/api"

const password = "contrasena-segura-1"

// ADM-03: los roles los aplica el servidor. Una cuenta con un rol propio que solo tiene Inventario ve solo ese menú,
// entra directo a Inventario (no tiene Panel) y en otro navegador, sin nada guardado, la restricción sigue igual.
test("un rol solo con Inventario limita el menú, las rutas y la API", async ({ page }) => {
  const admin = await apiAs("admin")
  const tag = unique()
  const role = await ok<{ id: string }>(await admin.post("access-roles", { data: { name: `Solo inventario ${tag}`, description: "", active: true, modules: ["inventario"] } }))
  const created = await ok<{ user: { email: string }; passwordLink: { url: string } }>(await admin.post("users", {
    data: { name: `Bodega ${tag}`, email: `bodega.${tag}@ejemplo.com`, role: "recepcion", professionalId: null, accessRoleIds: [role.id] },
  }))
  const token = new URL(created.passwordLink.url).searchParams.get("token")
  const anonymous = await request.newContext()
  await ok(await anonymous.post(`${apiUrl}/auth/password-reset`, { data: { token, password } }))

  await page.goto("/login")
  await page.locator("#email").fill(created.user.email)
  await page.locator("#password").fill(password)
  await page.getByRole("button", { name: "Iniciar sesión", exact: true }).click()
  // Sin "Panel", el inicio lleva a la primera pantalla permitida (pasando antes por "Completa tu perfil").
  await expect(page).not.toHaveURL(/\/login/)
  await expect(page.getByRole("heading", { name: "Completa tu perfil" })).toBeVisible()
  await page.getByRole("textbox", { name: /Nombre de usuario/ }).fill(`bodega${tag}`)
  await page.getByRole("button", { name: "Continuar" }).click()
  await expect(page).toHaveURL(/\/inventario$/)

  const menu = page.getByRole("navigation", { name: "Navegación principal" })
  await expect(menu.getByRole("link", { name: "Inventario" })).toBeVisible()
  await expect(menu.getByRole("link", { name: "Pacientes" })).toHaveCount(0)
  await expect(menu.getByRole("link", { name: "Citas" })).toHaveCount(0)

  await page.goto("/pacientes")
  await expect(page).toHaveURL(/\/403$/)

  // La API dice lo mismo: no depende de lo que muestre el navegador.
  const login = await ok<{ accessToken: string; user: { modules: string[] } }>(await anonymous.post(`${apiUrl}/auth/login`, { data: { identifier: created.user.email, password } }))
  expect(login.user.modules).toEqual(["inventario"])
  const asUser = await request.newContext({ baseURL: `${apiUrl}/`, extraHTTPHeaders: { Authorization: `Bearer ${login.accessToken}` } })
  expect((await asUser.get("inventory/items")).status()).toBe(200)
  expect((await asUser.get("patients")).status()).toBe(403)
  await anonymous.dispose()
  await asUser.dispose()
})
