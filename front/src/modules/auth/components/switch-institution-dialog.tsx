import { useEffect, useState } from "react"
import { useNavigate } from "react-router-dom"

import { Button } from "@/components/ui/button"
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/components/ui/dialog"
import { ApiError } from "@/shared/types/common"
import { getErrorMessage } from "@/shared/lib/error-message"

import { useSelectInstitution } from "../api/auth.queries"
import { useAuthStore } from "../store/auth-store"
import { onInstitutionChange } from "../lib/institution-switch"
import { InstitutionChoiceList } from "./institution-choice-list"
import type { InstitutionChoice } from "../types/auth.types"

/**
 * "Cambiar de clínica" (MC-01, plan 13 § 3.3): las otras clínicas de la persona. Al elegir una, la sesión pasa a esa
 * clínica (sin volver a escribir la contraseña), se borra lo que había en memoria y se vuelve al inicio, porque los
 * permisos pueden ser otros.
 */
export function SwitchInstitutionDialog({ open, onOpenChange }: { open: boolean; onOpenChange: (open: boolean) => void }) {
  const user = useAuthStore((state) => state.user)
  const select = useSelectInstitution()
  const navigate = useNavigate()
  const [pendingId, setPendingId] = useState<string | null>(null)
  const others = (user?.institutions ?? []).filter((institution) => institution.id !== user?.institution?.id)

  function choose(institution: InstitutionChoice) {
    if (pendingId) return
    setPendingId(institution.id)
    select.mutate({ institutionId: institution.id }, {
      onSuccess: () => {
        onOpenChange(false)
        navigate("/", { replace: true })
      },
      onSettled: () => setPendingId(null),
    })
  }

  const error = select.error instanceof ApiError && select.error.status === 403
    ? "Ya no tienes acceso a esa clínica."
    : select.error ? getErrorMessage(select.error) : null

  return <Dialog open={open} onOpenChange={(next) => { if (!pendingId) onOpenChange(next) }}>
    <DialogContent variant="medium">
      <DialogHeader>
        <DialogTitle>Cambiar de clínica</DialogTitle>
        <DialogDescription>
          Estás en {user?.institution?.name ?? "esta clínica"}. Guarda lo que estés editando: al cambiar de clínica se cierran los formularios abiertos.
        </DialogDescription>
      </DialogHeader>
      <InstitutionChoiceList institutions={others} onChoose={choose} pendingId={pendingId} />
      {error && <p role="alert" className="text-sm text-destructive">{error}</p>}
      <DialogFooter>
        <Button type="button" variant="outline" disabled={pendingId !== null} onClick={() => onOpenChange(false)}>Cancelar</Button>
      </DialogFooter>
    </DialogContent>
  </Dialog>
}

/**
 * El aviso de que otra pestaña cambió de clínica (plan 13 § 3.4). Escucha a las demás pestañas y, si la clínica es otra,
 * muestra un diálogo que no se puede cerrar y recarga la página. También aparece si la renovación de la sesión
 * descubre el cambio (\`session.ts\`).
 */
export function InstitutionSwitchNotice() {
  const switched = useAuthStore((state) => state.switchedInstitution)
  const current = useAuthStore((state) => state.user?.institution?.id)
  const setSwitched = useAuthStore((state) => state.setSwitchedInstitution)

  useEffect(() => onInstitutionChange((message) => {
    if (current && message.institutionId && message.institutionId !== current) setSwitched(message.name || "otra clínica")
  }), [current, setSwitched])

  useEffect(() => {
    if (!switched) return
    const timer = window.setTimeout(() => window.location.reload(), 4000)
    return () => window.clearTimeout(timer)
  }, [switched])

  return <Dialog open={Boolean(switched)} onOpenChange={() => {}}>
    <DialogContent variant="medium" showCloseButton={false}>
      <DialogHeader>
        <DialogTitle>Cambiaste de clínica en otra pestaña</DialogTitle>
        <DialogDescription>
          Ahora estás en {switched}. Esta pestaña se va a recargar para que no se guarde nada en la clínica equivocada.
        </DialogDescription>
      </DialogHeader>
      <DialogFooter>
        <Button type="button" onClick={() => window.location.reload()}>Recargar ahora</Button>
      </DialogFooter>
    </DialogContent>
  </Dialog>
}
