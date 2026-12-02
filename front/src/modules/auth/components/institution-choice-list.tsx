import { Building2, ChevronRight, LoaderCircle } from "lucide-react"

import { roleLabels } from "../types/user-admin.types"
import type { InstitutionChoice } from "../types/auth.types"

/**
 * Las clínicas para elegir (MC-01, plan 13): una tarjeta por clínica con su logo (o iniciales), su nombre y el rol de
 * la persona en ella. La última usada va primero y marcada. La comparten "¿A qué clínica quieres entrar?" y
 * "Cambiar de clínica".
 */
export function InstitutionChoiceList({ institutions, onChoose, pendingId = null, disabledIds = [] }: {
  institutions: InstitutionChoice[]
  onChoose: (institution: InstitutionChoice) => void
  /** La que se está abriendo: muestra su indicador y deshabilita las demás. */
  pendingId?: string | null
  /** Las que ya no se pueden elegir (por ejemplo, después de un 403). */
  disabledIds?: string[]
}) {
  return <ul className="auth-institution-list" aria-label="Clínicas">
    {institutions.map((institution) => {
      const role = roleLabels[institution.role]
      const disabled = pendingId !== null || disabledIds.includes(institution.id)
      return <li key={institution.id}>
        <button
          type="button"
          className="auth-institution-option"
          disabled={disabled}
          aria-label={`Entrar a ${institution.name}, ${role}`}
          onClick={() => onChoose(institution)}
        >
          <span className="auth-institution-logo" aria-hidden="true">
            {institution.logoImage
              ? <img src={institution.logoImage} alt="" width={36} height={36} />
              : institution.logoText || <Building2 size={18} />}
          </span>
          <span className="auth-institution-text">
            <strong>{institution.name}</strong>
            <span>{role}{institution.lastSelected ? " · Última usada" : ""}</span>
          </span>
          {pendingId === institution.id
            ? <LoaderCircle className="size-4 animate-spin" aria-hidden="true" />
            : <ChevronRight size={18} aria-hidden="true" />}
        </button>
      </li>
    })}
  </ul>
}
