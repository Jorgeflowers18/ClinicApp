import { useState } from "react"
import { Link, Navigate, useLocation, useNavigate } from "react-router-dom"

import { ApiError } from "@/shared/types/common"
import { getErrorMessage } from "@/shared/lib/error-message"

import { useSelectInstitution } from "../api/auth.queries"
import { AuthLayout, AuthNotice } from "../components/auth-layout"
import { InstitutionChoiceList } from "../components/institution-choice-list"
import type { InstitutionChoice } from "../types/auth.types"

/** Lo que el login deja en el \`state\` del router. El pase vive solo en memoria: nunca en el almacenamiento del navegador. */
export interface InstitutionSelectionState {
  selectionToken: string
  institutions: InstitutionChoice[]
  from?: string
}

/**
 * "¿A qué clínica quieres entrar?" (MC-01, plan 13 § 3.2): después de un login con varias clínicas. Sin pase (recarga o
 * enlace directo) vuelve al login.
 */
export function SelectInstitutionPage() {
  const location = useLocation()
  const navigate = useNavigate()
  const select = useSelectInstitution()
  const state = location.state as InstitutionSelectionState | null
  const [pendingId, setPendingId] = useState<string | null>(null)
  const [forbidden, setForbidden] = useState<string[]>([])

  if (!state?.selectionToken || !state.institutions?.length) return <Navigate to="/login" replace />

  function choose(institution: InstitutionChoice) {
    if (pendingId) return
    setPendingId(institution.id)
    select.mutate({ institutionId: institution.id, selectionToken: state!.selectionToken }, {
      onSuccess: (session) => {
        const ready = session.user.profile?.fullName.trim()
        navigate(ready ? state!.from ?? "/" : "/perfil-usuario", { replace: true })
      },
      onError: (error) => {
        setPendingId(null)
        if (error instanceof ApiError && error.status === 401) {
          navigate("/login", { replace: true, state: { from: state!.from, selectionExpired: true } })
        } else if (error instanceof ApiError && error.status === 403) {
          setForbidden((current) => [...current, institution.id])
        }
      },
    })
  }

  const error = select.error instanceof ApiError && select.error.status === 403
    ? "Ya no tienes acceso a esa clínica. Elige otra."
    : select.error && !(select.error instanceof ApiError && select.error.status === 401) ? getErrorMessage(select.error) : null

  return (
    <AuthLayout title="¿A qué clínica quieres entrar?" description="Trabajas en varias clínicas. Elige con cuál vas a trabajar ahora; puedes cambiarla después desde tu menú.">
      <div className="auth-form">
        <InstitutionChoiceList institutions={state.institutions} onChoose={choose} pendingId={pendingId} disabledIds={forbidden} />
        {error && <AuthNotice error>{error}</AuthNotice>}
        <p className="auth-navigation">
          <Link className="auth-link" to="/login" replace>Usar otra cuenta</Link>
        </p>
      </div>
    </AuthLayout>
  )
}
