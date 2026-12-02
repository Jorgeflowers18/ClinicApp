import { useNavigate } from "react-router-dom"
import { toast } from "sonner"
import { Pencil, Stethoscope } from "lucide-react"

import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import {
  Dialog,
  DialogContent,
  DialogBody,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog"
import { getErrorMessage } from "@/shared/lib/error-message"
import { formatDateTime, formatTime } from "@/shared/lib/date"
import { useHasModule } from "@/modules/auth/hooks/use-has-module"
import { useAppointmentNotifications } from "@/modules/notifications/api/notifications.queries"

import { useUpdateAppointmentStatus } from "../api/appointments.queries"
import {
  appointmentStatusLabels,
  appointmentStatusVariants,
  type Appointment,
  type AppointmentStatus,
} from "../types/appointment.types"

interface AppointmentDetailDialogProps {
  open: boolean
  onOpenChange: (open: boolean) => void
  appointment: Appointment | null
  patientName: string
  professionalName: string
  treatmentName?: string
  roomName?: string
  /** MC-03: la agenda del médico; sin cambiar el estado ni reprogramar. */
  readOnly?: boolean
  onEdit: () => void
}

/** Estados en los que la cita se puede abrir (o vincular) en la historia clínica del paciente. */
const CLINICAL_HISTORY_STATUSES: AppointmentStatus[] = ["programada", "confirmada", "completada"]

export function AppointmentDetailDialog({
  open,
  onOpenChange,
  appointment,
  patientName,
  professionalName,
  treatmentName,
  roomName,
  readOnly = false,
  onEdit,
}: AppointmentDetailDialogProps) {
  const navigate = useNavigate()
  // MC-03: decide el módulo, no el rol (un rol propio puede tener la historia clínica).
  const canOpenClinicalHistory = useHasModule("historia_clinica")
  const updateStatus = useUpdateAppointmentStatus()
  const { data: notifications, isLoading: isLoadingNotifications } = useAppointmentNotifications(
    appointment?.id
  )

  if (!appointment) return null

  const sentNotifications = (notifications ?? []).filter((log) => log.status === "enviada")
  const wasNotified = sentNotifications.length > 0
  const lastNotifiedAt = wasNotified
    ? sentNotifications.reduce((latest, log) => (log.sentAt > latest ? log.sentAt : latest), sentNotifications[0].sentAt)
    : undefined

  function changeStatus(status: AppointmentStatus) {
    if (!appointment) return
    updateStatus.mutate(
      { id: appointment.id, status },
      {
        onSuccess: () => toast.success(`Cita marcada como ${appointmentStatusLabels[status].toLowerCase()}`),
        onError: (err) => toast.error(getErrorMessage(err)),
      }
    )
  }

  return (
    <Dialog open={open} onOpenChange={onOpenChange}>
      <DialogContent variant="medium">
        <DialogHeader>
          <DialogTitle className="flex items-center gap-2">
            {patientName}
            <Badge variant={appointmentStatusVariants[appointment.status]}>
              {appointmentStatusLabels[appointment.status]}
            </Badge>
          </DialogTitle>
        </DialogHeader>

        <DialogBody className="space-y-2 text-sm">
          <div className="flex justify-between">
            <span className="text-muted-foreground">Profesional</span>
            <span className="font-medium">{professionalName}</span>
          </div>
          {treatmentName && (
            <div className="flex justify-between">
              <span className="text-muted-foreground">Tratamiento</span>
              <span className="font-medium">{treatmentName}</span>
            </div>
          )}
          {roomName && (
            <div className="flex justify-between">
              <span className="text-muted-foreground">Consultorio</span>
              <span className="font-medium">{roomName}</span>
            </div>
          )}
          <div className="flex justify-between">
            <span className="text-muted-foreground">Inicio</span>
            <span className="font-medium">
              {formatDateTime(appointment.start, {
                weekday: "short",
                day: "2-digit",
                month: "short",
                hour: "2-digit",
                minute: "2-digit",
              })}
            </span>
          </div>
          <div className="flex justify-between">
            <span className="text-muted-foreground">Fin</span>
            <span className="font-medium">{formatTime(appointment.end)}</span>
          </div>
          <div className="flex items-center justify-between">
            <span className="text-muted-foreground">Cliente notificado</span>
            <div className="flex items-center gap-2">
              {!isLoadingNotifications && (
                <Badge variant={wasNotified ? "secondary" : "outline"}>
                  {wasNotified ? "Sí" : "No"}
                </Badge>
              )}
              {wasNotified && lastNotifiedAt && (
                <span className="text-xs text-muted-foreground">
                  {formatDateTime(lastNotifiedAt, { day: "2-digit", month: "short", hour: "2-digit", minute: "2-digit" })}
                </span>
              )}
            </div>
          </div>
          {appointment.notes && (
            <div className="border-t pt-2">
              <p className="text-muted-foreground">Notas</p>
              <p>{appointment.notes}</p>
            </div>
          )}
        </DialogBody>

        <DialogFooter className="flex-wrap gap-2 sm:justify-between">
          <div className="flex flex-wrap gap-2">
            {!readOnly && appointment.status === "programada" && (
              <Button size="sm" variant="outline" onClick={() => changeStatus("confirmada")}>
                Confirmar
              </Button>
            )}
            {!readOnly && appointment.status !== "completada" &&
              appointment.status !== "cancelada" &&
              appointment.status !== "no_asistio" && (
                <Button size="sm" variant="outline" onClick={() => changeStatus("completada")}>
                  Completar
                </Button>
              )}
            {!readOnly && appointment.status !== "cancelada" &&
              appointment.status !== "completada" &&
              appointment.status !== "no_asistio" && (
                <>
                  <Button size="sm" variant="outline" onClick={() => changeStatus("no_asistio")}>
                    Marcar inasistencia
                  </Button>
                  <Button size="sm" variant="outline" onClick={() => changeStatus("cancelada")}>
                    Cancelar cita
                  </Button>
                </>
              )}
          </div>
          <div className="flex flex-wrap gap-2">
            {canOpenClinicalHistory && CLINICAL_HISTORY_STATUSES.includes(appointment.status) && (
              <Button
                size="sm"
                variant="outline"
                onClick={() => {
                  onOpenChange(false)
                  navigate(`/historial-clinico/paciente/${appointment.patientId}?cita=${appointment.id}`)
                }}
              >
                <Stethoscope />
                Abrir historia clínica
              </Button>
            )}
            {!readOnly && (
              <Button size="sm" onClick={onEdit}>
                <Pencil />
                Editar / reprogramar
              </Button>
            )}
          </div>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  )
}
