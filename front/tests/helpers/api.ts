import { expect, request, type APIRequestContext, type APIResponse, type Page } from "@playwright/test"

/** La API que levanta `scripts/run-api-e2e.mjs`, contra la base `clinicapp_e2e`. */
export const apiUrl = process.env.E2E_API_URL ?? "http://127.0.0.1:5100/api"

/**
 * Las cuentas que crea el back en desarrollo (`UserSeeder`). Con la multi-clínica (MC-01), medico@clinica.com
 * trabaja también en "Clínica prueba" (como administrador), y admin2@clinica.com solo en ella. bodega@clinica.com es el
 * Jefe de inventario (MC-03).
 */
export const accounts = {
  admin: { email: "admin@clinica.com", password: "admin123", name: "Ana Morales" },
  recepcion: { email: "recepcion@clinica.com", password: "recepcion123", name: "Luis Fernández" },
  medico: { email: "medico@clinica.com", password: "medico123", name: "Dra. Carla Ríos" },
  admin2: { email: "admin2@clinica.com", password: "admin123", name: "Sofía Paredes" },
  // MC-03: Jefe de inventario con alcance "sus sedes" (la principal).
  bodega: { email: "bodega@clinica.com", password: "bodega123", name: "Marta Bodega" },
} as const

/** El nombre de la primera clínica (la de siempre) en la base E2E. */
export const firstInstitutionName = "ClinicApp Odontología"
export const secondInstitutionName = "Clínica prueba"
export type Role = keyof typeof accounts

const contexts = new Map<Role, APIRequestContext>()

/**
 * Un cliente de la API con la sesión del rol. Se reutiliza entre pruebas del mismo proceso: el login de la
 * API admite 20 intentos por minuto.
 */
export async function apiAs(role: Role): Promise<APIRequestContext> {
  const cached = contexts.get(role)
  if (cached) return cached
  const anonymous = await request.newContext()
  const login = await anonymous.post(`${apiUrl}/auth/login`, { data: { email: accounts[role].email, password: accounts[role].password } })
  let session = await ok(login)
  // MC-01: con varias clínicas, entra a la primera.
  if (session.requiresInstitution) {
    const first = session.institutions.find((institution: { name: string }) => institution.name === firstInstitutionName) ?? session.institutions[0]
    session = await ok(await anonymous.post(`${apiUrl}/auth/select-institution`, { data: { institutionId: first.id, selectionToken: session.selectionToken } }))
  }
  const { accessToken } = session
  await anonymous.dispose()
  const context = await request.newContext({ baseURL: `${apiUrl}/`, extraHTTPHeaders: { Authorization: `Bearer ${accessToken}` } })
  contexts.set(role, context)
  return context
}

/** El cuerpo JSON de una respuesta correcta; si no lo es, la prueba falla con el cuerpo del error. */
export async function ok<T = any>(response: APIResponse): Promise<T> {
  expect(response.ok(), `${response.status()} ${response.url()}: ${await response.text()}`).toBeTruthy()
  return response.status() === 204 ? (undefined as T) : response.json()
}

/** Un sufijo distinto en cada prueba, para que los datos no choquen entre sí. */
export const unique = () => `${Date.now().toString(36)}${Math.floor(Math.random() * 1000)}`

/** Una cédula ecuatoriana válida (provincia 17, dígito verificador calculado). */
export function cedula(): string {
  const body = ("170" + String(Math.floor(Math.random() * 1_000_000)).padStart(6, "0")).split("").map(Number)
  const sum = body.reduce((acc, digit, index) => { let value = index % 2 === 0 ? digit * 2 : digit; if (value > 9) value -= 9; return acc + value }, 0)
  return body.join("") + ((10 - (sum % 10)) % 10)
}

export const today = () => new Date().toLocaleDateString("en-CA", { timeZone: "America/Guayaquil" })
export const inDays = (days: number) => new Date(Date.now() + days * 86_400_000).toLocaleDateString("en-CA", { timeZone: "America/Guayaquil" })

export async function createPatient(api: APIRequestContext, firstName: string, lastName = "Prueba E2E") {
  return ok(await api.post("patients", {
    data: { firstName, lastName, documentId: cedula(), documentType: "cedula", birthDate: "1988-04-12", gender: "femenino", phone: "", email: "", notificationsEnabled: true, treatmentStatus: "activo" },
  }))
}

/**
 * MC-03 D6: el médico abre solo la historia de sus pacientes. Una cita futura con su profesional (la agenda el admin)
 * hace suyo al paciente. Cada llamada usa otro día, para no chocar.
 */
let doctorPatientDay = 400
export async function makeDoctorPatient(admin: APIRequestContext, doctor: APIRequestContext, patientId: string) {
  const me: { professionalId: string | null } = await ok(await doctor.get("auth/me"))
  await ok(await admin.post("appointments", {
    data: { patientId, professionalId: me.professionalId, roomId: "", treatmentId: "", notes: "", date: inDays(doctorPatientDay++), startTime: "05:00", endTime: "05:20" },
  }))
}

export async function activeProfessional(api: APIRequestContext) {
  const list: Array<{ id: string; name: string; active: boolean }> = await ok(await api.get("professionals"))
  return list.find((item) => item.active)!
}

export async function activeRoom(api: APIRequestContext) {
  const list: Array<{ id: string; name: string; active: boolean }> = await ok(await api.get("rooms"))
  return list.find((item) => item.active)!
}

/**
 * Inicia sesión desde la pantalla y espera a salir del login. Si aparece "¿A qué clínica quieres entrar?" (MC-01),
 * elige la primera clínica, así las pruebas de siempre no cambian.
 */
export async function login(page: Page, role: Role) {
  await page.goto("/login")
  await page.locator("#email").fill(accounts[role].email)
  await page.locator("#password").fill(accounts[role].password)
  await page.getByRole("button", { name: "Iniciar sesión", exact: true }).click()
  await expect(page).not.toHaveURL(/\/login/)
  if (page.url().includes("/elegir-clinica")) {
    await page.getByRole("button", { name: new RegExp(`^Entrar a ${firstInstitutionName}`) }).click()
  }
  await expect(page.locator(".clinic-app-header")).toBeVisible()
}
