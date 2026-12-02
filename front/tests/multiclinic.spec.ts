import { expect, test, type Page } from "@playwright/test"

import { accounts, firstInstitutionName, login, secondInstitutionName } from "./helpers/api"

// MC-01, plan 13: medico@clinica.com trabaja en dos clínicas (médico en la primera, administrador en "Clínica prueba").

async function submitLogin(page: Page, email: string, password: string) {
  await page.goto("/login")
  await page.locator("#email").fill(email)
  await page.locator("#password").fill(password)
  await page.getByRole("button", { name: "Iniciar sesión", exact: true }).click()
}

async function openUserMenu(page: Page) {
  await page.getByRole("button", { name: /^Menú de usuario/ }).click()
}

test("con varias clínicas, el login pide elegir y entra con el rol de esa clínica", async ({ page }) => {
  await submitLogin(page, accounts.medico.email, accounts.medico.password)

  await expect(page).toHaveURL(/\/elegir-clinica$/)
  await expect(page.getByRole("heading", { name: "¿A qué clínica quieres entrar?" })).toBeVisible()
  await expect(page.getByRole("button", { name: `Entrar a ${firstInstitutionName}, Personal médico` })).toBeVisible()
  await page.getByRole("button", { name: `Entrar a ${secondInstitutionName}, Administrador` }).click()

  await expect(page.locator(".clinic-app-header")).toBeVisible()
  await expect(page.locator(".clinic-current-institution")).toContainText(secondInstitutionName)
  await openUserMenu(page)
  await expect(page.getByRole("menuitem", { name: "Administración" })).toBeVisible()
})

test("cambiar de clínica desde el menú pasa a la otra sin volver a escribir la contraseña", async ({ page }) => {
  await login(page, "medico")
  await expect(page.locator(".clinic-current-institution")).toContainText(firstInstitutionName)

  await openUserMenu(page)
  await page.getByRole("menuitem", { name: "Cambiar de clínica" }).click()
  const dialog = page.getByRole("dialog", { name: "Cambiar de clínica" })
  await expect(dialog.getByRole("button", { name: new RegExp(`^Entrar a ${firstInstitutionName}`) })).toHaveCount(0)
  await dialog.getByRole("button", { name: `Entrar a ${secondInstitutionName}, Administrador` }).click()

  await expect(dialog).toBeHidden()
  await expect(page.locator(".clinic-current-institution")).toContainText(secondInstitutionName)
  await expect(page).toHaveURL(/\/$/)
})

test("al cambiar de clínica en una pestaña, la otra avisa y se recarga", async ({ page, context }) => {
  await login(page, "medico")
  const other = await context.newPage()
  await other.goto("/pacientes")
  await expect(other.locator(".clinic-current-institution")).toContainText(firstInstitutionName)

  await openUserMenu(page)
  await page.getByRole("menuitem", { name: "Cambiar de clínica" }).click()
  await page.getByRole("dialog", { name: "Cambiar de clínica" }).getByRole("button", { name: new RegExp(`^Entrar a ${secondInstitutionName}`) }).click()

  await expect(other.getByRole("dialog", { name: "Cambiaste de clínica en otra pestaña" })).toBeVisible()
  await other.getByRole("button", { name: "Recargar ahora" }).click()
  await expect(other.locator(".clinic-current-institution")).toContainText(secondInstitutionName)
})

test("sin pase, la pantalla de elegir clínica vuelve al login", async ({ page }) => {
  await page.goto("/elegir-clinica")
  await expect(page).toHaveURL(/\/login$/)
})

test("con una sola clínica entra directo y no aparece cambiar de clínica", async ({ page }) => {
  await submitLogin(page, accounts.admin.email, accounts.admin.password)
  await expect(page.locator(".clinic-app-header")).toBeVisible()
  await expect(page.locator(".clinic-current-institution")).toHaveCount(0)
  await openUserMenu(page)
  await expect(page.getByRole("menuitem", { name: "Cambiar de clínica" })).toHaveCount(0)
})
