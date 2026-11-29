import { keepPreviousData, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"
import { appointmentsKeys } from "@/modules/appointments/api/appointments.queries"

import { absencesApi } from "./absences.api"

export const absencesKeys = {
  all: ["absences"] as const,
  range: (from: string, to: string) => ["absences", from, to] as const,
}

/** Los periodos de un rango de días (calendario de Citas y formulario de cita). */
export function useAbsencesRange(range: { from: string; to: string } | null, options: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: range ? absencesKeys.range(range.from, range.to) : absencesKeys.all,
    queryFn: ({ signal }) => absencesApi.range(range!.from, range!.to, signal),
    enabled: Boolean(range) && (options.enabled ?? true),
    placeholderData: keepPreviousData,
  })
}

/** Después de crear, editar o borrar un periodo: cambian el calendario, el estado efectivo y el directorio. */
export function invalidateAbsences() {
  void queryClient.invalidateQueries({ queryKey: absencesKeys.all })
  void queryClient.invalidateQueries({ queryKey: appointmentsKeys.professionals })
  void queryClient.invalidateQueries({ queryKey: ["staff"] })
}
