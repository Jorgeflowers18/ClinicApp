import { z } from "zod"
import { identifierSchema } from "@/modules/saas/lib/identity"

export const roles = ["admin", "recepcion", "medico", "inventario"] as const
export type Role = (typeof roles)[number]

export interface UserProfile {
  fullName: string
  title: string
  specialty: string
  bio: string
  avatarColor: string
  avatarImage: string | null
}

/** Una clínica para elegir al entrar o en "Cambiar de clínica" (MC-01). `role`: el rol de la persona en esa clínica. */
export interface InstitutionChoice {
  id: string
  name: string
  logoText: string
  logoImage: string | null
  role: Role
  /** La última clínica a la que entró: va primero y marcada. */
  lastSelected: boolean
}

/** La clínica de la sesión (MC-01). */
export interface CurrentInstitution {
  id: string
  name: string
  logoText: string
  logoImage: string | null
}

export interface AuthUser {
  id: string
  name: string
  email: string
  /** Nombre de usuario para iniciar sesión sin el correo, o `null` si la cuenta no tiene. */
  username: string | null
  role: Role
  /** El profesional de la agenda que corresponde a este usuario, si lo hay. */
  professionalId: string | null
  profile: UserProfile | null
  /**
   * Módulos que puede usar (ADM-03): ids de la API como `historia_clinica` (ver `saas/lib/api-modules.ts`). Arman el
   * menú y las guardas; quien decide es el servidor. En la demostración va vacío: manda la cuenta de demostración.
   */
  modules: string[]
  /** De su ficha del personal (ADM-05): los cambia la persona en "Mi perfil". Vacíos si no tiene ficha. */
  firstName: string
  lastName: string
  phone: string
  /** La clínica de la sesión (MC-01). Vacío en la demostración. */
  institution?: CurrentInstitution | null
  /** Las clínicas en las que puede entrar; con más de una aparece "Cambiar de clínica". */
  institutions?: InstitutionChoice[]
  /** MC-03: `clinica` (toda la clínica) o `sedes` (solo `branchIds`). Vacío en la demostración. */
  scope?: StaffScope
  branchIds?: string[]
}

/** El alcance de la ficha en la clínica (MC-03). */
export type StaffScope = "clinica" | "sedes"

/** `PUT /auth/me/identity`: lo que la persona cambia de sí misma (ADM-05). */
export interface IdentityInput {
  firstName: string
  lastName: string
  phone: string
}

export interface LoginResponse {
  accessToken: string
  expiresIn: number
  user: AuthUser
}

/**
 * Lo que responde el login (MC-01): la sesión, como siempre, o, si la persona trabaja en varias clínicas, el pase para
 * elegir (`selectionToken`, 5 minutos) y las clínicas.
 */
export type LoginResult =
  | { kind: "session"; session: LoginResponse }
  | { kind: "choose"; selectionToken: string; institutions: InstitutionChoice[] }

export interface AuthSession {
  accessToken: string
  user: AuthUser
}

export const loginSchema = z.object({
  email: identifierSchema,
  password: z.string().min(1, "La contraseña es obligatoria"),
  /**
   * "Recordarme". Sin marcar, la sesión termina al cerrar el navegador (o tras 12 horas sin uso): lo seguro en
   * equipos compartidos. Marcado, dura 7 días desde el último uso.
   */
  rememberMe: z.boolean(),
})

export type LoginFormValues = z.infer<typeof loginSchema>

/** Contraseña nueva: los mismos límites que la API (8 a 128 caracteres). */
export const passwordResetSchema = z.object({
  password: z.string().min(8, "Mínimo 8 caracteres").max(128, "Máximo 128 caracteres"),
  confirmation: z.string(),
}).refine((values) => values.password === values.confirmation, {
  path: ["confirmation"],
  message: "Las contraseñas no coinciden",
})

export type PasswordResetFormValues = z.infer<typeof passwordResetSchema>
