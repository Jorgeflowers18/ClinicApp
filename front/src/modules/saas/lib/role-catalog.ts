import { useAccessRoles } from "@/modules/auth/api/access-roles.queries"
import type { AccessRole } from "../types"
import { useDemoContext, useSaasData } from "../state"
import { accessRoles } from "./access-catalogs"
import { useStaffInstitution } from "./institution-scope"

/**
 * Los roles de acceso que ve la pantalla. Con la API (ADM-03) salen de `GET /access-roles`; en la demostración,
 * del navegador (`accessRoles`). `userCount` solo llega con la API.
 */
export function useRoleCatalog(): { roles: (AccessRole & { userCount?: number })[]; isPending: boolean; error: unknown } {
  const demo = Boolean(useDemoContext(state => state.userId)), data = useSaasData(), { organizationId } = useStaffInstitution()
  const query = useAccessRoles({ enabled: !demo })
  if (demo) return { roles: accessRoles(data, organizationId), isPending: false, error: null }
  return { roles: query.data ?? [], isPending: query.isPending, error: query.error }
}

/** Los roles asignados a una cuenta de la API, en el orden del catálogo. */
export const serverAssignedRoles = (roles: AccessRole[], accessRoleIds: readonly string[] | undefined) =>
  roles.filter(role => accessRoleIds?.includes(role.id))
