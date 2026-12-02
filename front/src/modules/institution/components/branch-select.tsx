import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"

import { useMyBranches } from "../api/institution.queries"
import { branchName, needsBranchSelector, sortBranches } from "../lib/branch-options"

const ALL = "all"

/**
 * Selector de sede con las sedes de la sesión (MC-03, `GET /branches/mine`): quien ve solo sus sedes no ve las demás.
 * Con una sola sede no se muestra: va esa, y la API la usa sin `branchId`.
 * - Para elegir la sede de algo nuevo: `value` es su id (vacío, la principal).
 * - Como filtro: con `allLabel` ("Todas mis sedes"), `""` es todas.
 */
export function BranchSelect({ id = "branchId", label = "Sede", value, onChange, allLabel, error, disabled }: {
  id?: string; label?: string; value: string; onChange: (branchId: string) => void; allLabel?: string; error?: string; disabled?: boolean
}) {
  const { data: branches = [] } = useMyBranches()
  if (!needsBranchSelector(branches)) return null
  const items: Record<string, string> = {
    ...(allLabel ? { [ALL]: allLabel } : {}),
    ...Object.fromEntries(sortBranches(branches).map((branch) => [branch.id, branch.isMain ? `${branchName(branch)} (principal)` : branchName(branch)])),
  }
  return (
    <Field data-invalid={Boolean(error)}>
      <FieldLabel htmlFor={id}>{label}</FieldLabel>
      <Select items={items} value={value || (allLabel ? ALL : "")} disabled={disabled} onValueChange={(next) => onChange(!next || next === ALL ? "" : next)}>
        <SelectTrigger id={id} data-validation-field={id} className="w-full" aria-invalid={Boolean(error)}>
          <SelectValue placeholder="Sede principal" />
        </SelectTrigger>
        <SelectContent>
          {Object.entries(items).map(([key, text]) => <SelectItem key={key} value={key}>{text}</SelectItem>)}
        </SelectContent>
      </Select>
      <FieldError>{error}</FieldError>
    </Field>
  )
}
