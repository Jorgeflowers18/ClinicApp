import { Link } from "react-router-dom"
import { ShieldCheck, UserRound } from "lucide-react"

import { Alert, AlertAction, AlertDescription, AlertTitle } from "@/components/ui/alert"
import { Button } from "@/components/ui/button"

/**
 * El médico abre solo la historia clínica de sus pacientes (MC-03 D6): de otro, la API responde `404`. En lugar del
 * error genérico, este aviso explica por qué y, con `patientId`, lleva a la ficha del paciente, que sí ve.
 */
export function HistoryAccessNotice({ patientId }: { patientId?: string }) {
  return (
    <Alert>
      <ShieldCheck />
      <AlertTitle>Esta historia clínica no es de tus pacientes</AlertTitle>
      <AlertDescription>
        Solo ves la historia clínica de tus pacientes: los que tienen una cita contigo, los que atendiste o a los que
        les hiciste un tratamiento.
      </AlertDescription>
      {patientId && (
        <AlertAction>
          <Button size="sm" variant="outline" nativeButton={false} render={<Link to={`/pacientes/${patientId}`} />}>
            <UserRound />
            Ver ficha del paciente
          </Button>
        </AlertAction>
      )}
    </Alert>
  )
}
