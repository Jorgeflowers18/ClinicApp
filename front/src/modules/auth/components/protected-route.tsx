import { Navigate, Outlet, useLocation } from "react-router-dom"

import { useAuthStore } from "../store/auth-store"
import type { Role } from "../types/auth.types"
import { SessionChecking } from "./session-checking"
import { useDemoContext,useSaasData,useSessionUser } from "@/modules/saas/state"
import { demoCan, permissionModuleForPath } from "@/modules/saas/lib/permissions"
import { opensSection, sectionsOf } from "@/modules/saas/lib/api-modules"
import { canViewNavigationItem } from "@/modules/saas/lib/navigation-visibility"
import { navItems } from "@/app/nav-config"

interface ProtectedRouteProps {
  allowedRoles?: Role[]
}

export function ProtectedRoute({ allowedRoles }: ProtectedRouteProps) {
  const status = useAuthStore((state) => state.status)
  const user = useSessionUser()
  const demo=useDemoContext(state=>state.userId),data=useSaasData(),member=data.users.find(item=>item.id===demo)
  const location = useLocation()

  // Al recargar con la API todavía no se sabe si hay sesión: no mandar al login antes de tiempo.
  if (status === "checking" && !demo) {
    return <SessionChecking />
  }

  if (!user) {
    return <Navigate to="/login" replace state={{ from: location.pathname }} />
  }
  if(member){
    if(["blocked","inactive"].includes(member.state))return <Navigate to="/login?demo=1" replace/>
    if(member.state==="pending")return location.pathname==="/activar-cuenta" ? <Outlet/> : <Navigate to="/activar-cuenta" replace/>
    if(member.mustChangePassword)return location.pathname==="/cambio-inicial-contrasena" ? <Outlet/> : <Navigate to="/cambio-inicial-contrasena" replace/>
    const module=permissionModuleForPath(location.pathname)
    if(module&&!demoCan(member,data,module,"view",useDemoContext.getState().organizationId))return <Navigate to="/403" replace/>
  }

  const profileNeedsSetup = !user.profile || !user.profile.fullName?.trim()
  if (location.pathname !== "/perfil-usuario" && profileNeedsSetup) {
    return <Navigate to="/perfil-usuario" replace state={{ from: location.pathname }} />
  }
  if (!member) {
    // Con la API (ADM-03) deciden los módulos de la sesión, igual que el servidor: un rol propio puede dar o quitar
    // pantallas que antes dependían del rol fijo. `allowedRoles` queda para las rutas sin módulo.
    const module = permissionModuleForPath(location.pathname)
    if (module) {
      if (!opensSection(sectionsOf(user.modules), module)) {
        // El inicio ("Panel") no es para todos los roles: se va a la primera pantalla permitida.
        const first = location.pathname === "/" ? navItems.find(item => canViewNavigationItem(item, { user, data, organizationId: "" })) : undefined
        return <Navigate to={first?.to ?? "/403"} replace />
      }
    } else if (allowedRoles && !allowedRoles.includes(user.role)) {
      return <Navigate to="/403" replace />
    }
  }

  return <Outlet />
}
