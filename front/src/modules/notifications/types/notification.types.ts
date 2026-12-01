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

/** Variables que el usuario puede insertar en la plantilla; se reemplazan por el valor real al enviar la notificación. */
export interface NotificationVariable {
  token: string
  label: string
  example: string
}

export const notificationVariables: NotificationVariable[] = [
  { token: "[nombre del cliente]", label: "Nombre del cliente", example: "María González" },
  { token: "[nombre de la clínica]", label: "Nombre de la clínica", example: "" },
  { token: "[fecha de la cita]", label: "Fecha de la cita", example: "12 de septiembre" },
  { token: "[hora de la cita]", label: "Hora de la cita", example: "10:00 am" },
  { token: "[profesional]", label: "Profesional", example: "Dra. Carla Ríos" },
  { token: "{nombre_paciente}", label: "Paciente", example: "Paciente de ejemplo" },
  { token: "{nombre_institucion}", label: "Institución", example: "" },
  { token: "{fecha_cita}", label: "Fecha", example: "25 de noviembre" },
  { token: "{hora_cita}", label: "Hora", example: "10:00" },
  { token: "{profesional}", label: "Profesional", example: "Profesional de ejemplo" },
  { token: "{especialidad}", label: "Especialidad", example: "Odontología general" },
  { token: "{tratamiento}", label: "Tratamiento", example: "Control general" },
  { token: "{consultorio}", label: "Consultorio", example: "Consultorio de ejemplo" },
  { token: "{sede}", label: "Sede", example: "Sede de ejemplo" },
]

export const notificationTemplateSchema = z.object({
  message: z.string().min(10, "El mensaje debe tener al menos 10 caracteres"),
})

export type NotificationTemplateFormValues = z.infer<typeof notificationTemplateSchema>

export interface NotificationTemplate extends NotificationTemplateFormValues {
  id: string
  updatedAt: string
}
