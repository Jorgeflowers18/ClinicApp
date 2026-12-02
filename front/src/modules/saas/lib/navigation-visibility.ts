import type { NavItem } from "@/app/nav-config"
import type { AuthUser } from "@/modules/auth/types/auth.types"
import type { SaasData, StaffUser } from "../types"
import { demoCan, permissionModuleForPath } from "./permissions"
import { opensSection, sectionsOf } from "./api-modules"

/**
 * ¿Se muestra el ítem de navegación? Con la API (ADM-03) decide `user.modules`, que calcula el servidor con los roles
 * de la cuenta: el menú muestra lo mismo que el servidor permite. En la demostración, la cuenta de demostración.
 */
export function canViewNavigationItem(item: Pick<NavItem, "to" | "roles">, context: {
  user: Pick<AuthUser, "id" | "role" | "modules"> | null; member?: StaffUser; data: SaasData; organizationId: string
}) {
  const { user, member, data, organizationId } = context
  if (!user) return false
  const module = permissionModuleForPath(item.to)
  if (member) return !module || demoCan(member, data, module, "view", organizationId)
  if (module) return opensSection(sectionsOf(user.modules), module)
  return !item.roles || item.roles.includes(user.role)
}
