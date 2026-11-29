import type { components } from "@/shared/api/schema"
import { apiGet, apiPost, apiPut } from "@/shared/lib/http"

import type { ServerProfessionalType, ServerSpecialty, StaffCatalogsApi } from "./staff-catalogs.contract"

type ProfessionalTypeDto = components["schemas"]["ProfessionalTypeDto"]
type SpecialtyDto = components["schemas"]["SpecialtyDto"]

/** Los catálogos de la API son de la clínica, no de una institución del front. */
export const serverCatalogScope = "server"

const toType = (dto: ProfessionalTypeDto): ServerProfessionalType => ({
  id: dto.id,
  organizationId: serverCatalogScope,
  name: dto.name,
  description: dto.description,
  active: dto.active,
  professionalCount: dto.professionalCount,
})

const toSpecialty = (dto: SpecialtyDto): ServerSpecialty => ({
  id: dto.id,
  organizationId: serverCatalogScope,
  name: dto.name,
  description: dto.description,
  active: dto.active,
  professionalTypeIds: dto.professionalTypeIds ?? [],
  professionalCount: dto.professionalCount,
})

export const httpStaffCatalogsApi: StaffCatalogsApi = {
  async listTypes(signal) {
    return (await apiGet<ProfessionalTypeDto[]>("/professional-types", { signal })).map(toType)
  },
  async saveType({ id, name, description, active }) {
    const body = { name: name.trim(), description: description.trim(), active }
    return toType(id ? await apiPut<ProfessionalTypeDto>(`/professional-types/${id}`, body) : await apiPost<ProfessionalTypeDto>("/professional-types", body))
  },
  async listSpecialties(signal) {
    return (await apiGet<SpecialtyDto[]>("/specialties", { signal })).map(toSpecialty)
  },
  async saveSpecialty({ id, name, description, active, professionalTypeIds }) {
    const body = { name: name.trim(), description: description.trim(), active, professionalTypeIds: professionalTypeIds ?? [] }
    return toSpecialty(id ? await apiPut<SpecialtyDto>(`/specialties/${id}`, body) : await apiPost<SpecialtyDto>("/specialties", body))
  },
}
