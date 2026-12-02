import type { components } from "@/shared/api/schema"
import { apiGet, apiPost, apiPut } from "@/shared/lib/http"
import { ApiError } from "@/shared/types/common"
import { modulesOf, sectionField, sectionsOf } from "@/modules/saas/lib/api-modules"
import { roles, type Role } from "../types/auth.types"

import type { AccessRolesApi, ServerAccessRole } from "./access-roles.contract"

type AccessRoleDto = components["schemas"]["AccessRoleDto"]

/** Los roles de la API no pertenecen a una institución del front: es una sola clínica. */
export const serverRoleScope = "server"

const toRole = (dto: AccessRoleDto): ServerAccessRole => ({
  id: dto.id,
  organizationId: serverRoleScope,
  name: dto.name,
  description: dto.description,
  active: dto.active,
  sections: sectionsOf(dto.modules),
  builtin: dto.builtin && (roles as readonly string[]).includes(dto.builtin) ? dto.builtin as Role : undefined,
  userCount: dto.userCount,
})

/** El error en `modules` se muestra junto al selector de secciones. */
async function withSectionErrors<T>(request: Promise<T>) {
  try {
    return await request
  } catch (error) {
    if (error instanceof ApiError && error.fieldErrors) {
      error.fieldErrors = error.fieldErrors.map(item => ({ ...item, field: sectionField(item.field) }))
    }
    throw error
  }
}

export const httpAccessRolesApi: AccessRolesApi = {
  async list(signal) {
    return (await apiGet<AccessRoleDto[]>("/access-roles", { signal })).map(toRole)
  },
  async save({ id, name, description, active, sections }) {
    const body = { name: name.trim(), description: description.trim(), active, modules: modulesOf(sections) }
    return toRole(await withSectionErrors(id
      ? apiPut<AccessRoleDto>(`/access-roles/${id}`, body)
      : apiPost<AccessRoleDto>("/access-roles", body)))
  },
}
