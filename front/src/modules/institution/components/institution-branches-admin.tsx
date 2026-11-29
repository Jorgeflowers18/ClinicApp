import { useState } from "react"
import { useEditableInstitutionProfile, useSaveInstitutionProfile, useSetBranchActive } from "../api/institution.queries"
import { InstitutionBranches } from "./institution-branches"
import { useStaffInstitution } from "@/modules/saas/lib/institution-scope"
import { useDemoContext, useSaasData } from "@/modules/saas/state"
import { ConfirmDialog } from "@/shared/components/confirm-dialog"
import { getErrorMessage } from "@/shared/lib/error-message"
import { isBranchActive, type InstitutionBranch } from "../types/institution.types"
export function InstitutionBranchesAdmin({ standalone = false }: { standalone?: boolean }) {
  const { profile, error } = useEditableInstitutionProfile(), save = useSaveInstitutionProfile(), setActive = useSetBranchActive(), { organizationId } = useStaffInstitution(), data = useSaasData(), demo = Boolean(useDemoContext(ctx => ctx.userId))
  const [toggle, setToggle] = useState<InstitutionBranch | null>(null), [failure, setFailure] = useState("")
  if (!profile) return <p role={error ? "alert" : "status"}>{error ? getErrorMessage(error) : "Cargando sedes…"}</p>
  // ADM-07: con la API, el estado es `branch.active`; en la demostración, `branchStates`.
  const states = Object.fromEntries(profile.branches.map(branch => [branch.id, isBranchActive(branch, data.branchStates?.[organizationId])]))
  const activating = toggle ? !states[toggle.id] : false
  return <div className="saas-scope saas-stack"><InstitutionBranches standalone={standalone} branches={profile.branches} states={states} onToggle={branch => { setFailure(""); setToggle(branch) }} onCommit={async branches => { await save.mutateAsync({ ...profile, branches }) }} />
    {toggle && <ConfirmDialog open onOpenChange={open => !open && !setActive.isPending && setToggle(null)} title={activating ? "Activar sede" : "Desactivar sede"} description={`«${toggle.name}». Se conservarán las asignaciones y citas existentes.${activating ? "" : " La sede dejará de ofrecerse para asignaciones nuevas."}${demo ? " El estado de disponibilidad se guarda en esta configuración de demostración." : ""}${failure ? " " + failure : ""}`} confirmLabel={activating ? "Activar" : "Desactivar"} isLoading={setActive.isPending} onConfirm={async () => {
      try { await setActive.mutateAsync({ id: toggle.id, active: activating }); setToggle(null) } catch (cause) { setFailure(getErrorMessage(cause)) }
    }} />}
  </div>
}
