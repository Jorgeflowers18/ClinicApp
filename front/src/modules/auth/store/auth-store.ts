import { create } from "zustand"

import { queryClient } from "@/shared/lib/query-client"

import { authApi } from "../api/auth.api"
import type { AuthUser, IdentityInput, UserProfile } from "../types/auth.types"

/**
 * - `checking`: al cargar, mientras `POST /auth/refresh` dice si la cookie de renovación sigue valiendo.
 * - `authenticated` / `anonymous`: ya se sabe.
 */
export type SessionStatus = "checking" | "authenticated" | "anonymous"

interface AuthState {
  status: SessionStatus
  accessToken: string | null
  user: AuthUser | null
  /**
   * MC-01: otra pestaña cambió a esta clínica (su nombre). Mientras tenga valor, esta pestaña muestra el aviso y se
   * recarga: no reintenta nada, para no guardar algo en la clínica equivocada.
   */
  switchedInstitution: string | null
  setSession: (token: string, user: AuthUser) => void
  setSwitchedInstitution: (name: string) => void
  updateUserProfile: (profile: UserProfile) => Promise<void>
  /** Guarda nombres, apellidos y teléfono de la propia ficha (ADM-05). */
  updateIdentity: (identity: IdentityInput) => Promise<void>
  /** Guarda el propio nombre de usuario en la API ("" lo quita). */
  updateUsername: (username: string) => Promise<void>
  clearSession: () => void
}

/**
 * El access token vive solo en memoria (nunca en localStorage ni sessionStorage), para que un XSS no pueda
 * llevárselo. Al recargar se restaura con `POST /auth/refresh` y la cookie httpOnly (`startSession` en
 * `lib/session.ts`).
 */
export const useAuthStore = create<AuthState>((set, get) => ({
  status: "checking",
  accessToken: null,
  user: null,
  switchedInstitution: null,
  setSession: (accessToken, user) => set({ status: "authenticated", accessToken, user }),
  setSwitchedInstitution: (name) => set({ switchedInstitution: name }),
  updateUserProfile: async (profile) => {
    const { user } = get()
    if (!user) throw new Error("Inicia sesión para guardar el perfil.")
    const updated = await authApi.updateProfile(profile)
    // Si mientras tanto se cerró o cambió la sesión, no se revive.
    if (get().user?.id === user.id) set({ user: updated })
  },
  updateIdentity: async (identity) => {
    const { user } = get()
    if (!user) throw new Error("Inicia sesión para guardar tus datos.")
    const updated = await authApi.updateIdentity(identity)
    if (get().user?.id === user.id) set({ user: updated })
  },
  updateUsername: async (username) => {
    const { user } = get()
    if (!user) throw new Error("Inicia sesión para guardar el nombre de usuario.")
    const updated = await authApi.updateUsername(username)
    if (get().user?.id === user.id) set({ user: updated })
  },
  clearSession: () => {
    set({ status: "anonymous", accessToken: null, user: null })
    queryClient.clear()
  },
}))

export function getAccessToken() {
  return useAuthStore.getState().accessToken
}
