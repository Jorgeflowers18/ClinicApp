import { useAuthStore } from "@/modules/auth/store/auth-store"
import { isHiddenHistory } from "@/modules/auth/lib/modules"
import { ApiError } from "@/shared/types/common"

/**
 * ¿El error es la historia de un paciente que no es de la sesión (MC-03 D6)? Entonces se muestra
 * `HistoryAccessNotice` en lugar del error genérico.
 */
export function useHiddenHistory(error: unknown) {
  const user = useAuthStore((state) => state.user)
  return isHiddenHistory(error instanceof ApiError ? error.status : undefined, user)
}
