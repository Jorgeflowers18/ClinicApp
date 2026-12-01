import { z } from "zod"

export const notificationChannels = ["email", "sms"] as const
export type NotificationChannel = (typeof notificationChannels)[number]

export const notificationChannelLabels: Record<NotificationChannel, string> = {
  email: "Correo",
  sms: "SMS",
}

export const notificationTypes = ["confirmacion_cita", "recordatorio_cita", "reprogramacion_cita", "cancelacion_cita"] as const
export type NotificationType = (typeof notificationTypes)[number]

export const notificationTypeLabels: Record<NotificationType, string> = {
  recordatorio_cita: "Recordatorio de cita",
  confirmacion_cita: "Confirmación de cita",
  reprogramacion_cita: "Cambio de horario",
  cancelacion_cita: "Cancelación de cita",
}

/** `descartada` (MSG-01): no salió porque la cita se canceló o se reprogramó; solo se lista si se filtra por él. */
export const notificationStatuses = ["enviada", "fallida", "descartada"] as const
export type NotificationStatus = (typeof notificationStatuses)[number]

export const notificationStatusLabels: Record<NotificationStatus, string> = {
  enviada: "Enviada",
  fallida: "Fallida",
  descartada: "Descartada",
}

export interface NotificationLog {
  id: string
  patientId: string
  appointmentId?: string
  type: NotificationType
  channel: NotificationChannel
  status: NotificationStatus
  sentAt: string
  /** "Nombres Apellidos" del paciente; lo trae la API. */
  patientName?: string
  /** El texto enviado, ya armado con las variables (solo con la API). */
  message?: string
}

/** Tipos de plantilla (MSG-02): los cuatro avisos de citas y los dos correos del personal. */
export const messageTemplateTypes = [...notificationTypes, "recuperacion_contrasena", "invitacion"] as const
export type MessageTemplateType = (typeof messageTemplateTypes)[number]

export const messageTemplateTypeLabels: Record<MessageTemplateType, string> = {
  ...notificationTypeLabels,
  recuperacion_contrasena: "Recuperación de contraseña",
  invitacion: "Invitación al personal",
}

/** Cuándo se envía cada tipo; lo muestra el editor. */
export const messageTemplateTypeHints: Record<MessageTemplateType, string> = {
  confirmacion_cita: "Se envía al agendar la cita.",
  recordatorio_cita: "Se envía 24 horas antes de la cita. Si se agendó con menos anticipación, basta la confirmación.",
  reprogramacion_cita: "Se envía cuando cambia la fecha, la hora o el profesional de una cita.",
  cancelacion_cita: "Se envía al cancelar la cita.",
  recuperacion_contrasena: "Se envía al personal que pide restablecer su contraseña.",
  invitacion: "Se envía al crear una cuenta, o al pedir un enlace nuevo para quien todavía no eligió su contraseña.",
}

/** En qué plantillas se puede usar una variable: `cita` (las 4 de citas), `reprogramacion`, `personal` o `todas`. */
export type MessageVariableScope = "cita" | "reprogramacion" | "personal" | "todas"

/** Una variable del catálogo (`message_variables`). En modo real la trae `GET /messaging/templates`. */
export interface MessageVariable {
  token: string
  label: string
  /** De dónde sale el valor. */
  source: string
  example: string
  /** Qué se envía si falta el dato; `null`: el dato siempre existe. */
  fallback: string | null
  scope: MessageVariableScope
}

export interface MessageChannelInfo {
  code: string
  name: string
  /** `false` en `sms`: solo existe por el historial. */
  inUse: boolean
}

/** Una plantilla de un tipo de mensaje para un canal. */
export interface MessageTemplate {
  id: string
  type: MessageTemplateType
  channel: string
  name: string
  /** Solo en correo. */
  subject: string | null
  body: string
  /** `false` en las del personal: se ven, pero no se editan. */
  editable: boolean
  /** Una inactiva no se envía. */
  active: boolean
  /** Las variables que usa, en orden (las recalcula el servidor al guardar). */
  variables: Array<{ position: number; token: string }>
  updatedAt: string
}

export interface MessageTemplatesCatalog {
  channels: MessageChannelInfo[]
  variables: MessageVariable[]
  templates: MessageTemplate[]
}

export const messageTemplateLimits = { subject: { min: 3, max: 150 }, body: { min: 10, max: 2000 } } as const

const between = (field: "subject" | "body", label: string) => {
  const { min, max } = messageTemplateLimits[field]
  const message = `${label} debe tener entre ${min} y ${max} caracteres.`
  return z.string().trim().min(min, message).max(max, message)
}

/** El asunto solo se valida en correo (`requiresSubject`). */
export const messageTemplateSchema = (requiresSubject: boolean) => z.object({
  subject: requiresSubject ? between("subject", "El asunto") : z.string(),
  body: between("body", "El mensaje"),
  active: z.boolean(),
})

export type MessageTemplateFormValues = z.infer<ReturnType<typeof messageTemplateSchema>>
