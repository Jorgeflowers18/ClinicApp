import { useMutation, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"
import { appointmentsKeys } from "@/modules/appointments/api/appointments.queries"

import { staffCatalogsApi } from "./staff-catalogs.api"
import type { StaffCatalogsApi } from "./staff-catalogs.contract"

export const staffCatalogsKeys = {
  types: ["professional-types"] as const,
  specialties: ["specialties"] as const,
}

export function useProfessionalTypes(options: { enabled?: boolean } = {}) {
  return useQuery({ queryKey: staffCatalogsKeys.types, queryFn: ({ signal }) => staffCatalogsApi.listTypes(signal), enabled: options.enabled })
}

export function useSpecialties(options: { enabled?: boolean } = {}) {
  return useQuery({ queryKey: staffCatalogsKeys.specialties, queryFn: ({ signal }) => staffCatalogsApi.listSpecialties(signal), enabled: options.enabled })
}

export function useSaveProfessionalType() {
  return useMutation({
    mutationFn: (type: Parameters<StaffCatalogsApi["saveType"]>[0]) => staffCatalogsApi.saveType(type),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: staffCatalogsKeys.types }),
  })
}

export function useSaveSpecialty() {
  return useMutation({
    mutationFn: (specialty: Parameters<StaffCatalogsApi["saveSpecialty"]>[0]) => staffCatalogsApi.saveSpecialty(specialty),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: staffCatalogsKeys.specialties })
      // Al renombrarla cambia el texto de especialidades de sus profesionales.
      void queryClient.invalidateQueries({ queryKey: appointmentsKeys.professionals })
    },
  })
}
