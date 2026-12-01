import type { PageQuery, Paginated } from "@/shared/types/common"

import type {
  MessageTemplate,
  MessageTemplateFormValues,
  MessageTemplatesCatalog,
  WhatsAppTemplateFormValues,
  NotificationChannel,
  NotificationLog,
  NotificationStatus,
  NotificationType,
} from "../types/notification.types"

/** Filtros del historial; los aplica el servidor. `search`: nombre o cédula del paciente. */
export interface NotificationLogQuery extends PageQuery {
  /** Días de la clínica, `YYYY-MM-DD`, inclusivos. */
  dateFrom?: string
  dateTo?: string
  channel?: NotificationChannel
  status?: NotificationStatus
  type?: NotificationType
  /** Solo esa notificación (el enlace de una alerta de envío fallido). */
  id?: string
}

/**
 * Indicadores del historial (`GET /messaging/messages/summary`), sin leerlo completo. `sent`: aceptados por el
 * proveedor (también los entregados y leídos). Por canal y por caso de contingencia (MSG-03).
 */
export interface NotificationSummary {
  total: number
  sent: number
  delivered: number
  read: number
  failed: number
  byChannel: Array<{ channel: string; sent: number; failed: number }>
  byContingency: Array<{ trigger: string; count: number }>
}

/** Estado de un canal del servicio de mensajería (`GET /messaging/status`). Sin datos secretos. */
export interface MessagingChannelStatus {
  enabled: boolean
  /** `""` (apagado), `log` (desarrollo) o `smtp`. */
  provider: string
  from: string | null
  lastSentAt: string | null
  lastError: string | null
  lastErrorAt: string | null
  pending: number
}

/** WhatsApp (MSG-03): además, el número en Meta y el último evento del webhook. */
export interface WhatsAppChannelStatus {
  enabled: boolean
  /** `""` (apagado), `log` (desarrollo) o `cloud`. */
  provider: string
  displayPhoneNumber: string | null
  verifiedName: string | null
  /** GREEN, YELLOW o RED (calidad del número en Meta). */
  qualityRating: string | null
  lastSentAt: string | null
  lastError: string | null
  lastErrorAt: string | null
  lastWebhookAt: string | null
  pending: number
}

export interface MessagingStatus {
  email: MessagingChannelStatus
  whatsApp: WhatsAppChannelStatus
}

/** Lo del día para el centro de alertas, en una sola petición (`GET /alerts`). */
export interface AlertsSnapshot {
  date: string
  appointmentsToday: Array<{ id: string; start: string; end: string; status: string; patientId: string; patientName: string; professionalId: string; professionalName: string }>
  birthdaysToday: Array<{ patientId: string; patientName: string; birthDate: string }>
  /** Vacío para el médico. */
  criticalItems: Array<{ itemId: string; name: string; stock: number; minStock: number; unit: string }>
  /** Últimos 7 días. Vacío para el médico. */
  failedDeliveries: Array<{ id: string; patientId: string; patientName: string; appointmentId: string | null; channel: string; type: string; sentAt: string | null }>
  /** Plantillas de WhatsApp rechazadas o pausadas en Meta (MSG-03). Vacío sin el módulo `mensajeria`. */
  templateProblems: Array<{ id: string; name: string; type: string; status: string; reason: string | null; syncedAt: string | null }>
}

/**
 * Notificaciones a pacientes. `notifications.http.ts` lo cumple con la API.
 *
 * Las notificaciones de las citas las crea el servidor (al crear o cancelar la cita, y los recordatorios):
 * el frontend no las registra.
 */
export interface NotificationsApi {
  list(query: NotificationLogQuery, signal?: AbortSignal): Promise<Paginated<NotificationLog>>
  listByAppointment(appointmentId: string, signal?: AbortSignal): Promise<NotificationLog[]>
  getSummary(signal?: AbortSignal): Promise<NotificationSummary>
  /** Vuelve a encolar un mensaje fallido (`409` si ya no corresponde: cita cancelada, cambió de horario o ya empezó). */
  retry(id: string): Promise<NotificationLog>
  /** Estado de los canales: configurado, último envío, último error y pendientes. */
  getStatus(signal?: AbortSignal): Promise<MessagingStatus>
  /**
   * Envía en el momento un mensaje de prueba (módulo `administracion`): un correo, o la plantilla de recordatorio
   * de WhatsApp aprobada con valores de ejemplo. `502` con el error del proveedor.
   */
  sendTest(channel: "email" | "whatsapp", to: string): Promise<{ providerMessageId: string | null }>
  /** Todas las plantillas (activas o no, editables o no), el catálogo de variables y los canales (MSG-02). */
  getTemplates(signal?: AbortSignal): Promise<MessageTemplatesCatalog>
  /**
   * Guarda una plantilla editable: correo `{ subject, body, active }`; WhatsApp `{ templateName, language,
   * variables, active }`. `400` por largo o variables; `409` si es de solo lectura o si se activa una de WhatsApp
   * que Meta no aprobó.
   */
  saveTemplate(id: string, values: MessageTemplateFormValues | WhatsAppTemplateFormValues): Promise<MessageTemplate>
  /** Trae de Meta el estado y el texto de las plantillas de WhatsApp (módulo `administracion`). */
  syncWhatsAppTemplates(): Promise<MessageTemplatesCatalog>
  getAlerts(signal?: AbortSignal): Promise<AlertsSnapshot>
}
