import { useMutation, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"
import { appointmentsKeys } from "@/modules/appointments/api/appointments.queries"

import { usersApi } from "./users.api"
import { accessRequestsKeys } from "./access-requests.queries"
import { useAuthStore } from "../store/auth-store"
import { renewSession } from "../lib/session"
import type { ManagedUser, UserFormValues } from "../types/user-admin.types"

export const usersKeys = {
  all: ["users"] as const,
}

export function useUsers(options: { enabled?: boolean } = {}) {
  return useQuery({ queryKey: usersKeys.all, queryFn: ({ signal }) => usersApi.list(signal), enabled: options.enabled })
}

// El vínculo con un profesional también se ve en el catálogo de profesionales (`userId`).
function refresh(user: ManagedUser) {
  queryClient.invalidateQueries({ queryKey: usersKeys.all })
  queryClient.invalidateQueries({ queryKey: appointmentsKeys.professionals })
  // El directorio del personal (ADM-05, llave de saas/api/staff.queries.ts): la cuenta pudo crear o juntar personas.
  queryClient.invalidateQueries({ queryKey: ["staff"] })
  // Si el admin editó su propia cuenta, el encabezado muestra el nombre nuevo.
  const self = useAuthStore.getState().user?.id === user.id
  useAuthStore.setState((state) => state.user?.id === user.id
    ? { user: { ...state.user, name: user.name, email: user.email, username: user.username, professionalId: user.professionalId } }
    : state)
  // Sus roles pudieron cambiar (ADM-03): la sesión renovada trae los módulos nuevos para el menú.
  if (self) void renewSession()
}

export function useCreateUser() {
  return useMutation({
    mutationFn: (values: UserFormValues) => usersApi.create(values),
    onSuccess: ({ user }, values) => {
      refresh(user)
      // Creada desde una solicitud: la solicitud pasó a "Cuenta vinculada".
      if (values.accessRequestId) void queryClient.invalidateQueries({ queryKey: accessRequestsKeys.all })
    },
  })
}

export function useUpdateUser() {
  return useMutation({
    mutationFn: ({ id, values }: { id: string; values: UserFormValues }) => usersApi.update(id, values),
    onSuccess: refresh,
  })
}

export function useCreatePasswordLink() {
  return useMutation({
    mutationFn: ({ id, revokeSessions = false, sendEmail = false }: { id: string; revokeSessions?: boolean; sendEmail?: boolean }) =>
      usersApi.createPasswordLink(id, { revokeSessions, sendEmail }),
  })
}
