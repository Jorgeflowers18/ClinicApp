import type { AccessRole } from "@/modules/saas/types"

/** Un rol de la API con la forma de la pantalla de accesos (`sections`), más cuántas cuentas lo tienen. */
export type ServerAccessRole = AccessRole & { userCount: number }

/**
 * Roles de acceso (ADM-03, módulo `accesos`; `403` si no). Los módulos se traducen a las secciones de la pantalla
 * (`saas/lib/api-modules.ts`).
 *
 * El servidor valida: nombre repetido sin tildes ni mayúsculas (`409` `errors.name`), módulos que no tiene quien
 * guarda (`409` `errors.sections`) y el rol Administrador protegido (`409` en `name`, `active` o `sections`).
 */
export interface AccessRolesApi {
  /** Primero los de sistema (Administrador, Recepción, Personal médico) y luego por nombre. */
  list(signal?: AbortSignal): Promise<ServerAccessRole[]>
  /** Sin `id` lo crea. Activar o desactivar es guardarlo con `active`. */
  save(role: Pick<AccessRole, "name" | "description" | "active" | "sections"> & { id?: string }): Promise<ServerAccessRole>
}
