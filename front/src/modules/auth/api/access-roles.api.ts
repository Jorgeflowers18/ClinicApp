import type { AccessRolesApi } from "./access-roles.contract"
import { httpAccessRolesApi } from "./access-roles.http"

/** Roles de acceso (módulo `accesos`). Los hooks y las pantallas importan solo esto. */
export const accessRolesApi: AccessRolesApi = httpAccessRolesApi
