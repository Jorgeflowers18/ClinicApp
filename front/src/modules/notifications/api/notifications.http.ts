import type { components } from "@/shared/api/schema"
import { apiGet, apiPost, apiPut } from "@/shared/lib/http"
import type { Paginated } from "@/shared/types/common"

import type { AlertsSnapshot, MessagingStatus, NotificationsApi } from "./notifications.contract"
import type { MessageTemplate, MessageTemplatesCatalog, NotificationLog } from "../types/notification.types"

/**
 * `GET /messaging/messages` responde con `IActionResult`, así que el OpenAPI no trae su forma: se declara aquí
 * (`MessageDto` del back). Pendiente del back: tiparla con `ProducesResponseType`.
 */
interface NotificationLogDto {
  id: string
  patientId: string
  patientName: string
  appointmentId: string | null
  type: string
  channel: string
  status: string
  sentAt: string | null
  /** El texto enviado, ya armado con las variables. */
  message: string
  deliveredAt: string | null
  readAt: string | null
  fallbackOfId: string | null
  contingency: string | null
}

const toLog = (dto: NotificationLogDto): NotificationLog => ({
  id: dto.id,
  patientId: dto.patientId,
  patientName: dto.patientName,
  appointmentId: dto.appointmentId ?? undefined,
  type: dto.type as NotificationLog["type"],
  channel: dto.channel as NotificationLog["channel"],
  status: dto.status as NotificationLog["status"],
  // Las pendientes no salen en la API: toda notificación listada tiene fecha de envío.
  sentAt: dto.sentAt ?? "",
  message: dto.message,
  deliveredAt: dto.deliveredAt,
  readAt: dto.readAt,
  fallbackOfId: dto.fallbackOfId,
  contingency: dto.contingency as NotificationLog["contingency"],
})

export const httpNotificationsApi: NotificationsApi = {
  // Servicio de mensajería: el historial vive en /messaging/messages (MSG-01) y las plantillas en
  // /messaging/templates (MSG-02).
  async list(query, signal) {
    const page = await apiGet<Paginated<NotificationLogDto>>("/messaging/messages", { params: query, signal })
    return { ...page, items: page.items.map(toLog) }
  },
  async getSummary(signal) {
    return apiGet<components["schemas"]["MessageSummaryDto"]>("/messaging/messages/summary", { signal })
  },
  async listByAppointment(appointmentId, signal) {
    return (await apiGet<NotificationLogDto[]>("/messaging/messages", { params: { appointmentId }, signal })).map(toLog)
  },
  async retry(id) {
    return toLog(await apiPost<NotificationLogDto>(`/messaging/messages/${id}/retry`))
  },
  async getStatus(signal) {
    return apiGet<components["schemas"]["MessagingStatusDto"]>("/messaging/status", { signal }) as Promise<MessagingStatus>
  },
  async sendTest(channel, to) {
    const result = await apiPost<components["schemas"]["MessagingTestResultDto"]>("/messaging/test", { channel, to })
    return { providerMessageId: result.providerMessageId ?? null }
  },
  async getTemplates(signal) {
    return apiGet<components["schemas"]["MessageTemplatesDto"]>("/messaging/templates", { signal }) as Promise<MessageTemplatesCatalog>
  },
  async saveTemplate(id, values) {
    return apiPut<components["schemas"]["MessageTemplateDto"]>(`/messaging/templates/${id}`, values) as Promise<MessageTemplate>
  },
  async syncWhatsAppTemplates() {
    return apiPost<components["schemas"]["MessageTemplatesDto"]>("/messaging/templates/whatsapp/sync") as Promise<MessageTemplatesCatalog>
  },
  async getAlerts(signal) {
    return apiGet<components["schemas"]["AlertsDto"]>("/alerts", { signal }) as Promise<AlertsSnapshot>
  },
}
