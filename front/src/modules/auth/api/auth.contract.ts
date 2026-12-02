import type { AccessRequestFormValues } from "../types/access-form.types"
import type { AuthUser, IdentityInput, LoginFormValues, LoginResponse, LoginResult, UserProfile } from "../types/auth.types"

/**
 * Lo que la app necesita de la autenticación. `auth.http.ts` lo cumple con la API. La sesión sobrevive a la
 * recarga con la cookie httpOnly de renovación: el token nunca se guarda en el navegador.
 */
export interface AuthApi {
  /**
   * `values.email` es el identificador: el correo o el nombre de usuario (la API decide por la `@`). Con varias
   * clínicas, todavía sin sesión: el pase y las clínicas para `selectInstitution` (MC-01).
   */
  login(values: LoginFormValues): Promise<LoginResult>
  /**
   * Elige la clínica: con `selectionToken`, después del login; sin él, cambia de clínica con la sesión actual (la cookie),
   * que se cierra. 401 si el pase venció; 403 si ya no trabaja en esa clínica.
   */
  selectInstitution(institutionId: string, selectionToken?: string): Promise<LoginResponse>
  /** Renueva la sesión con la cookie httpOnly de renovación. `null` si no hay sesión (o ya venció). */
  refresh(): Promise<LoginResponse | null>
  logout(): Promise<void>
  /** Guarda "Mi perfil" de la sesión actual y devuelve el usuario actualizado. */
  updateProfile(profile: UserProfile): Promise<AuthUser>
  /** Nombres, apellidos y teléfono de la propia ficha (ADM-05). `400` en su campo si no son válidos. */
  updateIdentity(identity: IdentityInput): Promise<AuthUser>
  /** Cambia el propio nombre de usuario ("" lo quita). `409` `errors.username` si otra cuenta lo usa. */
  updateUsername(username: string): Promise<AuthUser>
  /** Con el correo o el nombre de usuario. Siempre se resuelve (el servidor no revela si la cuenta existe). */
  requestPasswordRecovery(identifier: string): Promise<void>
  resetPassword(token: string, password: string): Promise<void>
  requestAccess(values: AccessRequestFormValues): Promise<void>
}

