import type { components } from "@/shared/api/schema"
import { apiGet, apiPost, apiPut } from "@/shared/lib/http"
import { toUser } from "@/modules/auth/api/users.http"
import { toProfessional } from "@/modules/appointments/api/appointments.http"

import type { ServerPerson } from "../lib/server-people"
import type { StaffApi, StaffMemberInput } from "./staff.contract"

type StaffMemberDto = components["schemas"]["StaffMemberDto"]
type StaffMemberSavedDto = components["schemas"]["StaffMemberSavedDto"]

export const toServerPerson = (dto: StaffMemberDto): ServerPerson => ({
  id: dto.id,
  name: dto.displayName,
  user: dto.user ? toUser(dto.user) : null,
  professional: dto.professional ? toProfessional(dto.professional) : null,
  staff: {
    firstName: dto.firstName,
    lastName: dto.lastName,
    documentType: dto.documentType,
    documentNumber: dto.documentNumber,
    phone: dto.phone,
    branchIds: dto.branchIds ?? [],
    scope: dto.scope === "sedes" ? "sedes" : "clinica",
  },
})

const toRequest = (input: StaffMemberInput) => ({
  firstName: input.firstName.trim(),
  lastName: input.lastName.trim(),
  documentType: input.documentType,
  documentNumber: input.documentNumber.trim(),
  phone: input.phone.trim(),
  branchIds: input.branchIds,
  scope: input.scope ?? null,
  professional: input.professional
    ? { ...input.professional, registrationNumber: input.professional.registrationNumber.trim(), active: input.professional.status === "ACTIVE" }
    : null,
})

export const httpStaffApi: StaffApi = {
  async list(signal) {
    return (await apiGet<StaffMemberDto[]>("/staff", { signal })).map(toServerPerson)
  },
  async create(input) {
    return toServerPerson(await apiPost<StaffMemberDto>("/staff", toRequest(input)))
  },
  async update(id, input) {
    const dto = await apiPut<StaffMemberSavedDto>(`/staff/${id}`, toRequest(input))
    return { person: toServerPerson(dto.person), futureAppointments: dto.futureAppointments }
  },
}
