import { z } from "zod"

/** `sms` solo existe por el historial viejo (MSG-00, A5): ya no se envía. */
export const notificationChannels = ["whatsapp", "email", "sms"] as const
export type NotificationChannel = (typeof notificationChannels)[number]

export const notificationChannelLabels: Record<NotificationChannel, string> = {
  whatsapp: "WhatsApp",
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

/**
 * `descartada` (MSG-01): no salió porque la cita se canceló o se reprogramó; solo se lista si se filtra por él.
 * `entregada` y `leida` (MSG-03): solo WhatsApp, por el webhook de Meta.
 */
export const notificationStatuses = ["enviada", "entregada", "leida", "fallida", "descartada"] as const
export type NotificationStatus = (typeof notificationStatuses)[number]

export const notificationStatusLabels: Record<NotificationStatus, string> = {
  enviada: "Enviado",
  entregada: "Entregado",
  leida: "Leído",
  fallida: "Fallido",
  descartada: "Descartado",
}

/** Por qué un aviso salió por correo en vez de WhatsApp (MSG-03, W7). */
export type ContingencyTrigger = "fallo_envio" | "sin_destinatario" | "plantilla_no_disponible"

export const contingencyLabels: Record<ContingencyTrigger, string> = {
  fallo_envio: "WhatsApp no pudo entregarlo",
  sin_destinatario: "el paciente no tiene un celular válido",
  plantilla_no_disponible: "la plantilla de WhatsApp no está aprobada y activa",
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
  /** WhatsApp: cuándo lo entregó Meta y cuándo lo leyó el paciente. */
  deliveredAt?: string | null
  readAt?: string | null
  /** Copia por correo de un WhatsApp fallido: el id de ese WhatsApp. */
  fallbackOfId?: string | null
  /** Por qué salió por correo, si fue por una regla de contingencia. */
  contingency?: ContingencyTrigger | null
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

/** Estado de una plantilla de WhatsApp en Meta (MSG-03, W3). */
export type ProviderTemplateStatus = "sin_configurar" | "pendiente" | "aprobada" | "rechazada" | "pausada" | "desactivada" | "no_coincide"

export const providerStatusLabels: Record<ProviderTemplateStatus, string> = {
  sin_configurar: "Sin configurar",
  pendiente: "En revisión",
  aprobada: "Aprobada",
  rechazada: "Rechazada",
  pausada: "Pausada",
  desactivada: "Desactivada",
  no_coincide: "No coincide",
}

/** Solo WhatsApp: la plantilla en Meta. */
export interface MessageTemplateProvider {
  templateName: string | null
  language: string | null
  status: ProviderTemplateStatus
  statusReason: string | null
  syncedAt: string | null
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
  /** Las variables que usa, en orden (las recalcula el servidor al guardar). En WhatsApp, la posición es el {{n}}. */
  variables: Array<{ position: number; token: string }>
  updatedAt: string
  /** Solo WhatsApp. */
  provider?: MessageTemplateProvider | null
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

/** WhatsApp (MSG-03): el texto lo fija Meta; aquí van el nombre, el idioma y la variable de cada {{n}}. */
export const whatsAppTemplateSchema = z.object({
  templateName: z.string().trim().regex(/^[a-z0-9_]{1,100}$/, "El nombre en Meta solo admite minúsculas, números y guion bajo (hasta 100)."),
  language: z.string().trim().regex(/^[a-z]{2,3}(_[A-Z]{2})?$/, "Usa el código de idioma de Meta, por ejemplo es o es_EC."),
  variables: z.array(z.string().min(1, "Elige la variable")),
  active: z.boolean(),
})

export type WhatsAppTemplateFormValues = z.infer<typeof whatsAppTemplateSchema>
