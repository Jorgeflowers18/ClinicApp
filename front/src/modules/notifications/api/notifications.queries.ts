import { keepPreviousData, useMutation, useQuery } from "@tanstack/react-query"

import { queryClient } from "@/shared/lib/query-client"

import { notificationsApi } from "./notifications.api"
import type { NotificationLogQuery } from "./notifications.contract"
import type { MessageTemplateFormValues, MessageTemplatesCatalog } from "../types/notification.types"

export const notificationsKeys = {
  all: ["notifications"] as const,
  lists: () => [...notificationsKeys.all, "list"] as const,
  list: (query: NotificationLogQuery) => [...notificationsKeys.lists(), query] as const,
  summary: () => [...notificationsKeys.all, "summary"] as const,
  status: () => [...notificationsKeys.all, "status"] as const,
  byAppointment: (appointmentId: string) => [...notificationsKeys.all, "appointment", appointmentId] as const,
  templates: () => [...notificationsKeys.all, "templates"] as const,
}

export function useNotificationsList(query: NotificationLogQuery) {
  return useQuery({
    queryKey: notificationsKeys.list(query),
    queryFn: ({ signal }) => notificationsApi.list(query, signal),
    placeholderData: keepPreviousData,
  })
}

export function useNotificationsSummary() {
  return useQuery({
    queryKey: notificationsKeys.summary(),
    queryFn: ({ signal }) => notificationsApi.getSummary(signal),
  })
}

/** Reenvía un mensaje fallido y refresca el historial, los indicadores y el estado del servicio. */
export function useRetryMessage() {
  return useMutation({
    mutationFn: (id: string) => notificationsApi.retry(id),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: notificationsKeys.lists() })
      void queryClient.invalidateQueries({ queryKey: notificationsKeys.summary() })
      void queryClient.invalidateQueries({ queryKey: notificationsKeys.status() })
    },
  })
}

export function useMessagingStatus() {
  return useQuery({
    queryKey: notificationsKeys.status(),
    queryFn: ({ signal }) => notificationsApi.getStatus(signal),
  })
}

export function useSendTestMessage() {
  return useMutation({
    mutationFn: ({ to }: { to: string }) => notificationsApi.sendTest("email", to),
    onSettled: () => void queryClient.invalidateQueries({ queryKey: notificationsKeys.status() }),
  })
}

export function useAppointmentNotifications(appointmentId: string | undefined) {
  return useQuery({
    queryKey: notificationsKeys.byAppointment(appointmentId ?? ""),
    queryFn: ({ signal }) => notificationsApi.listByAppointment(appointmentId as string, signal),
    enabled: Boolean(appointmentId),
  })
}

/** Las plantillas, el catálogo de variables y los canales (`GET /messaging/templates`). */
export function useMessageTemplates() {
  return useQuery({
    queryKey: notificationsKeys.templates(),
    // Sin `signal`: es una sola lectura chica; cancelarla en el doble montaje de StrictMode solo la repite.
    queryFn: () => notificationsApi.getTemplates(),
  })
}

/** Guarda una plantilla y la reemplaza en la lista (con sus variables recalculadas por el servidor). */
export function useSaveMessageTemplate() {
  return useMutation({
    mutationFn: ({ id, values }: { id: string; values: MessageTemplateFormValues }) => notificationsApi.saveTemplate(id, values),
    onSuccess: (template) => {
      queryClient.setQueryData<MessageTemplatesCatalog>(notificationsKeys.templates(), current =>
        current && { ...current, templates: current.templates.map(item => item.id === template.id ? template : item) })
    },
  })
}
