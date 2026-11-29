import { useMutation, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"
import { appointmentsKeys } from "@/modules/appointments/api/appointments.queries"
import { usersKeys } from "@/modules/auth/api/users.queries"

import { staffApi } from "./staff.api"
import type { StaffMemberInput } from "./staff.contract"
import { staffCatalogsKeys } from "./staff-catalogs.queries"

export const staffKeys = {
  all: ["staff"] as const,
}

export function useStaff(options: { enabled?: boolean } = {}) {
  return useQuery({ queryKey: staffKeys.all, queryFn: ({ signal }) => staffApi.list(signal), enabled: options.enabled })
}

/** Sin `id` registra un profesional nuevo (`POST`); con `id`, guarda la ficha (`PUT`). */
export function useSaveStaff() {
  return useMutation({
    mutationFn: async ({ id, input }: { id?: string; input: StaffMemberInput }) =>
      id ? staffApi.update(id, input) : { person: await staffApi.create(input), futureAppointments: 0 },
    onSuccess: () => {
      // La ficha cambia el nombre de la cuenta y del profesional, y los contadores de los catálogos.
      void queryClient.invalidateQueries({ queryKey: staffKeys.all })
      void queryClient.invalidateQueries({ queryKey: usersKeys.all })
      void queryClient.invalidateQueries({ queryKey: appointmentsKeys.professionals })
      void queryClient.invalidateQueries({ queryKey: staffCatalogsKeys.types })
      void queryClient.invalidateQueries({ queryKey: staffCatalogsKeys.specialties })
    },
  })
}
