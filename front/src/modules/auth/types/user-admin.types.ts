import { z } from "zod"

import { roles, type Role } from "./auth.types"

export const roleLabels: Record<Role, string> = { admin: "Administrador", recepcion: "Recepción", medico: "Personal médico", inventario: "Jefe de inventario" }

/**
 * Estado de la cuenta en la API. `pending` no se guarda: es una cuenta activa que todavía no eligió su contraseña
 * con el enlace. Son los mismos valores que `AccountState` de la pantalla de accesos.
 */
export const accountStatuses = ["active", "inactive", "blocked", "pending"] as const
export type AccountStatus = (typeof accountStatuses)[number]

/** Cuenta de usuario en la pantalla de administración (`GET /users`, solo admin). */
export interface ManagedUser {
  id: string
  name: string
  email: string
  /** Nombre de usuario para iniciar sesión, o `null`. */
  username: string | null
  role: Role
  professionalId: string | null
  /** Nombre del profesional vinculado, o `null`. */
  professionalName: string | null
  /** `status` activo o pendiente (compatibilidad). */
  active: boolean
  status: AccountStatus
  /** Cuándo eligió su contraseña; `null` mientras está pendiente. */
  passwordSetAt: string | null
  createdAt: string
  lastLoginAt: string | null
  /** Roles de acceso asignados (ADM-03). */
  accessRoleIds: string[]
}

/** Respuesta de `GET /users/username-availability`. `message` explica por qué no está disponible. */
export interface UsernameAvailability {
  available: boolean
  message: string | null
}

/** Enlace de un solo uso para elegir la contraseña. Solo llega en la respuesta que lo crea. */
export interface PasswordLink {
  url: string
  expiresAt: string
  /** MSG-01: el correo con el enlace quedó en la cola. `false` si no se pidió o el correo no está configurado. */
  emailQueued?: boolean
}

/** Las mismas reglas que `UserCreateRequest` / `UserUpdateRequest` del back. `professionalId` vacío: sin profesional. */
export const userSchema = z.object({
  name: z.string().trim().min(3, "Mínimo 3 caracteres").max(120, "Máximo 120 caracteres"),
  email: z.string().trim().min(1, "El correo es obligatorio").max(254, "Máximo 254 caracteres").email("Ingresa un correo válido"),
  role: z.enum(roles, { errorMap: () => ({ message: "Elige un rol" }) }),
  professionalId: z.string(),
  active: z.boolean(),
})
/**
 * `username`: sin enviarlo, la API lo conserva; `""` lo quita. `status`: si se envía, manda sobre `active`
 * (`pending` se envía como `active`: la cuenta sigue pendiente hasta que use su enlace).
 */
export type UserFormValues = z.infer<typeof userSchema> & {
  username?: string
  status?: AccountStatus
  /** Solo al crear: la solicitud de acceso aprobada de la que sale la cuenta (queda vinculada en la misma operación). */
  accessRequestId?: string
  /** Roles de acceso (ADM-03). Sin enviarlos: al crear, el de sistema del rol base; al editar, se conservan. */
  accessRoleIds?: string[]
  /** Solo al crear (ADM-05): nombres y apellidos de la persona nueva. Con profesional vinculado se usan los suyos. */
  firstName?: string
  lastName?: string
  /** Solo al crear (MSG-01): además de devolver el enlace, lo envía por correo. */
  sendEmail?: boolean
}
