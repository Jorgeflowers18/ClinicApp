import { useMutation, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"

import { accessRolesApi } from "./access-roles.api"
import type { AccessRolesApi } from "./access-roles.contract"
import { usersKeys } from "./users.queries"
import { renewSession } from "../lib/session"

export const accessRolesKeys = {
  all: ["access-roles"] as const,
}

export function useAccessRoles(options: { enabled?: boolean } = {}) {
  return useQuery({ queryKey: accessRolesKeys.all, queryFn: ({ signal }) => accessRolesApi.list(signal), enabled: options.enabled })
}

export function useSaveAccessRole() {
  return useMutation({
    mutationFn: (role: Parameters<AccessRolesApi["save"]>[0]) => accessRolesApi.save(role),
    onSuccess: async () => {
      void queryClient.invalidateQueries({ queryKey: accessRolesKeys.all })
      void queryClient.invalidateQueries({ queryKey: usersKeys.all })
      // Si el rol es de la propia cuenta, el menú cambia: se renueva la sesión para traer los módulos nuevos
      // (el resto de las sesiones los recibe en su próxima renovación, 15 minutos como máximo).
      await renewSession()
    },
  })
}
