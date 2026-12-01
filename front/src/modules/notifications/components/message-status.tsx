import { Ban, Check, CheckCheck, CircleAlert, Eye, Mail, MessageCircle, Smartphone } from "lucide-react"
import { Badge } from "@/components/ui/badge"
import { notificationChannelLabels, notificationStatusLabels, type NotificationChannel, type NotificationStatus } from "../types/notification.types"

const statusIcons: Record<NotificationStatus, typeof Check> = { enviada: Check, entregada: CheckCheck, leida: Eye, fallida: CircleAlert, descartada: Ban }

export function MessageStatus({ status }: { status: NotificationStatus }) {
  const Icon = statusIcons[status] ?? CircleAlert
  return <span className="messaging-status" data-status={status}><Badge><Icon aria-hidden="true" />{notificationStatusLabels[status] ?? status}</Badge>
    {status === "fallida" && <small>Motivo no disponible</small>}
    {status === "descartada" &&<small>La cita se canceló o se reprogramó antes del envío</small>}</span>
}

const channelIcons: Record<NotificationChannel, typeof Mail> = { whatsapp: MessageCircle, email: Mail, sms: Smartphone }

export function MessageChannel({ channel }: { channel: NotificationChannel }) {
  const Icon = channelIcons[channel] ?? Mail
  return <span className="messaging-channel"><Icon aria-hidden="true" />{notificationChannelLabels[channel] ?? channel}</span>
}
