/**
 * Las sedes de un selector (MC-03): las de la sesión (`GET /branches/mine`), la principal primero. Con una sola sede no
 * hay nada que elegir: el selector no se muestra y va esa (también lo resuelve la API sin `branchId`).
 */
type BranchOption = { id: string; name: string; label?: string; isMain: boolean }

export const branchName = (branch: BranchOption) => branch.label || branch.name || "Sede sin nombre"

export const sortBranches = <T extends BranchOption>(branches: readonly T[]) =>
  [...branches].sort((a, b) => Number(b.isMain) - Number(a.isMain))

/**
 * ¿Se muestra el selector? Con dos o más sedes, para elegir la de algo nuevo o como filtro ("Todas mis sedes"). Con
 * una, no hay nada que elegir ni que filtrar.
 */
export const needsBranchSelector = (branches: readonly BranchOption[]) => branches.length > 1
