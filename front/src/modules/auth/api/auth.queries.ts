import { useMutation } from "@tanstack/react-query"
import { toast } from "sonner"

import { getErrorMessage } from "@/shared/lib/error-message"

import { authApi } from "./auth.api"
import { useAuthStore } from "../store/auth-store"
import type { AccessRequestFormValues } from "../types/access-form.types"
import type { LoginFormValues, LoginResult } from "../types/auth.types"
import { queryClient } from "@/shared/lib/query-client"
import { announceInstitutionChange } from "../lib/institution-switch"
import { ApiError } from "@/shared/types/common"
import { identityService } from "@/modules/saas/services"
import { useDemoContext } from "@/modules/saas/state"

/**
 * Inicia sesión. Con una sola clínica deja la sesión lista; con varias (MC-01) devuelve `kind: "choose"` con el pase y las
 * clínicas, y la pantalla lleva a "¿A qué clínica quieres entrar?".
 */
export function useLogin(demo = false) {
  const setSession = useAuthStore((state) => state.setSession)

  return useMutation({
    mutationFn: async (values: LoginFormValues): Promise<LoginResult | null> => {
      if(demo){if(values.password!=="Demo12345!")throw new ApiError("En la demostración utiliza la clave pública Demo12345!.",401);const user=identityService.demoLogin(values.email);useDemoContext.getState().enter(user.id);return null}
      // La API acepta el correo o el nombre de usuario: ya no se traduce el usuario a correo en el navegador.
      return authApi.login(values)
    },
    onSuccess: (data) => {
      if (data?.kind === "session") setSession(data.session.accessToken, data.session.user)
    },
  })
}

/**
 * Elige la clínica (MC-01). Con `selectionToken`, después del login. Sin él, cambia de clínica con la sesión actual:
 * borra lo que había en memoria de la clínica anterior y avisa a las demás pestañas.
 */
export function useSelectInstitution() {
  const setSession = useAuthStore((state) => state.setSession)

  return useMutation({
    mutationFn: ({ institutionId, selectionToken }: { institutionId: string; selectionToken?: string }) =>
      authApi.selectInstitution(institutionId, selectionToken),
    onSuccess: (session, { selectionToken }) => {
      if (!selectionToken) {
        queryClient.clear()
        announceInstitutionChange(session.user.institution?.id ?? "", session.user.institution?.name ?? "")
      }
      setSession(session.accessToken, session.user)
    },
  })
}

export function useLogout() {
  const clearSession = useAuthStore((state) => state.clearSession)

  return useMutation({
    // Con la API borra la cookie de renovación. Si falla, la sesión local se cierra igual.
    mutationFn: async () => {if(useDemoContext.getState().userId){useDemoContext.getState().exit();return}await authApi.logout()},
    onSettled: () => {
      try {
        clearSession()
      } catch (error) {
        toast.error(getErrorMessage(error))
      }
    },
  })
}

export function usePasswordRecovery(demo = false) {
  return useMutation({ mutationFn: async (identifier: string) => {if(demo)return;await authApi.requestPasswordRecovery(identifier)} })
}

export function usePasswordReset() {
  return useMutation({
    mutationFn: ({ token, password }: { token: string; password: string }) => authApi.resetPassword(token, password),
  })
}

export function useAccessRequest(demo = false) {
  return useMutation({ mutationFn: async (values: AccessRequestFormValues) => {
    // Con la API (ADM-02) la solicitud solo se guarda en el servidor, donde la revisa el admin desde cualquier equipo.
    if(!demo){await authApi.requestAccess(values);return}
    const {requestedUsername,firstName:proposedFirstName,lastName:proposedLastName}=values
    const [firstName,...last]=values.fullName.split(" ")
    identityService.request({organizationId:useDemoContext.getState().organizationId,firstName:proposedFirstName??firstName,lastName:proposedLastName??last.join(" "),username:requestedUsername??"",email:values.email,institution:values.institution})
  } })
}
