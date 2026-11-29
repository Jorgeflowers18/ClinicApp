import type { components } from "@/shared/api/schema"
import { apiGet, apiPatch, apiPost } from "@/shared/lib/http"
import type { AccessRequest } from "@/modules/saas/types"

import type { AccessRequestsApi } from "./access-requests.contract"

type AccessRequestDto = components["schemas"]["AccessRequestDto"]

const states: readonly AccessRequest["state"][] = ["pending", "reviewed", "approved", "created", "rejected"]

/** Prefijo de los profesionales sin cuenta en el directorio (`unifiedServerPeople`). */
const professionalPrefix = "professional:"

export const toAccessRequest = (dto: AccessRequestDto): AccessRequest => ({
  id: dto.id,
  firstName: dto.firstName,
  lastName: dto.lastName,
  username: dto.requestedUsername ?? "",
  email: dto.email,
  institution: dto.institution,
  message: dto.message,
  state: states.includes(dto.status as AccessRequest["state"]) ? dto.status as AccessRequest["state"] : "pending",
  createdAt: dto.createdAt,
  reviewedAt: dto.reviewedAt ?? null,
  reviewedByName: dto.reviewedByName ?? null,
  userId: dto.linkedUserId ?? undefined,
  linkedUserName: dto.linkedUserName ?? null,
  personId: dto.suggestedUserId ?? (dto.suggestedProfessionalId ? professionalPrefix + dto.suggestedProfessionalId : undefined),
})

export const httpAccessRequestsApi: AccessRequestsApi = {
  async list(signal) {
    return (await apiGet<AccessRequestDto[]>("/access-requests", { signal })).map(toAccessRequest)
  },
  async changeStatus(id, status, personId) {
    const person = status === "approved" && personId
      ? personId.startsWith(professionalPrefix)
        ? { suggestedProfessionalId: personId.slice(professionalPrefix.length) }
        : { suggestedUserId: personId }
      : {}
    return toAccessRequest(await apiPatch<AccessRequestDto>(`/access-requests/${id}/status`, { status, ...person }))
  },
  async link(id, userId) {
    return toAccessRequest(await apiPost<AccessRequestDto>(`/access-requests/${id}/link`, { userId }))
  },
}
