import type { components } from "@/shared/api/schema"
import { apiDelete, apiGet, apiPost, apiPut } from "@/shared/lib/http"

import type { AbsencesApi, ProfessionalAbsencePeriod } from "./absences.contract"

type AbsenceDto = components["schemas"]["AbsenceDto"]
type AbsenceSavedDto = components["schemas"]["AbsenceSavedDto"]

const toAbsence = (dto: AbsenceDto): ProfessionalAbsencePeriod => ({
  id: dto.id,
  professionalId: dto.professionalId,
  professionalName: dto.professionalName,
  type: dto.type === "LEAVE" ? "LEAVE" : "VACATION",
  from: dto.from,
  to: dto.to,
  note: dto.note,
})

const toSaved = (dto: AbsenceSavedDto) => ({ absence: toAbsence(dto.absence), conflictingAppointments: dto.conflictingAppointments })

export const httpAbsencesApi: AbsencesApi = {
  async create(professionalId, input) {
    return toSaved(await apiPost<AbsenceSavedDto>(`/professionals/${professionalId}/absences`, { ...input, note: input.note ?? "" }))
  },
  async update(professionalId, absenceId, input) {
    return toSaved(await apiPut<AbsenceSavedDto>(`/professionals/${professionalId}/absences/${absenceId}`, { ...input, note: input.note ?? "" }))
  },
  async remove(professionalId, absenceId) {
    await apiDelete(`/professionals/${professionalId}/absences/${absenceId}`)
  },
  async range(from, to, signal) {
    return (await apiGet<AbsenceDto[]>("/absences", { params: { from, to }, signal })).map(toAbsence)
  },
}
