import type { ManagedUser, PasswordLink, UserFormValues, UsernameAvailability } from "../types/user-admin.types"

/**
 * Gestión de usuarios (solo admin; `403` si no). Las cuentas no se borran: se desactivan.
 *
 * El servidor valida: correo repetido (`409` `errors.email`), profesional ya vinculado (`409`
 * `errors.professionalId`), nombre de usuario repetido (`409` `errors.username`), y que el admin no se desactive,
 * bloquee ni se quite el rol (`409` `errors.active` / `errors.status` / `errors.role`).
 */
export interface UsersApi {
  /** Todas, también las inactivas, por nombre. */
  list(signal?: AbortSignal): Promise<ManagedUser[]>
  /** La cuenta nueva no tiene contraseña: el enlace es para que la persona la elija. Con `sendEmail` también le llega por correo. */
  /** `passwordLink` es null si la persona ya tenía cuenta en otra clínica: solo se creó su ficha en esta (MC-01). */
  create(values: UserFormValues): Promise<{ user: ManagedUser; passwordLink: PasswordLink | null }>
  update(id: string, values: UserFormValues): Promise<ManagedUser>
  /**
   * Un enlace nuevo para elegir la contraseña; el anterior deja de valer. Con `revokeSessions` ("Restablecer
   * acceso") además se cierran las sesiones abiertas de la cuenta. Con `sendEmail` (MSG-01) también se envía por
   * correo: la invitación si nunca eligió su contraseña, o el correo de recuperación si ya la tenía.
   */
  createPasswordLink(id: string, options?: { revokeSessions?: boolean; sendEmail?: boolean }): Promise<PasswordLink>
  /** ¿El nombre de usuario tiene un formato válido y está libre? `excludeUserId`: la cuenta que se edita. */
  usernameAvailability(username: string, excludeUserId?: string, signal?: AbortSignal): Promise<UsernameAvailability>
}
