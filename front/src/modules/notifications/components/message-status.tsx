import { Ban, CheckCheck, CircleAlert, Mail, Smartphone } from "lucide-react"
import { Badge } from "@/components/ui/badge"
import { notificationChannelLabels, type NotificationChannel, type NotificationStatus } from "../types/notification.types"

const statusLabels: Record<NotificationStatus, string> = { enviada: "Enviado", fallida: "Fallido", descartada: "Descartado" }

export function MessageStatus({ status }: { status: NotificationStatus }) {
  const Icon = status === "enviada" ? CheckCheck : status === "descartada" ? Ban : CircleAlert
  return <span className="messaging-status" data-status={status}><Badge><Icon aria-hidden="true" />{statusLabels[status] ?? status}</Badge>
    {status === "fallida" && <small>Motivo no disponible</small>}
    {status === "descartada" && <small>La cita se canceló o se reprogramó antes del envío</small>}</span>
}
export function MessageChannel({ channel }: { channel: NotificationChannel }) {
  const Icon = channel === "sms" ? Smartphone : Mail
  return <span className="messaging-channel"><Icon aria-hidden="true" />{notificationChannelLabels[channel]}</span>
}
