import { useAuthStore } from "../store/auth-store"
import { hasModule } from "../lib/modules"

/** ¿La sesión tiene el módulo? Para mostrar u ocultar acciones (ver `lib/modules.ts`). */
export function useHasModule(module: string) {
  return useAuthStore(state => hasModule(state.user, module))
}
