import { useEffect, useMemo, useState } from "react"
import { useQuery } from "@tanstack/react-query"
import { format, isValid, parseISO } from "date-fns"
import { useAuthStore } from "@/modules/auth/store/auth-store"
import { hasModule } from "@/modules/auth/lib/modules"
import { inventoryUnit } from "@/modules/inventory/lib/inventory-display"
import { notificationsApi } from "../api/notifications.api"
import type { AlertsSnapshot } from "../api/notifications.contract"
import { notificationsKeys } from "../api/notifications.queries"
import { messageTemplateTypeLabels, notificationChannelLabels, notificationTypeLabels, providerStatusLabels, type MessageTemplateType, type NotificationChannel, type ProviderTemplateStatus } from "../types/notification.types"

// Presentation data only: API models and delivery status remain untouched.
export type GlobalAlert = {
  id: string; kind: "inventory" | "appointment" | "birthday" | "delivery" | "template"
  title: string; detail: string; meta?: string; to: string; important: boolean
}


/**
 * Las alertas del centro de notificaciones desde `GET /alerts`. Los ids no cambian entre consultas (así se
 * conservan las ya leídas en `use-alert-reads.ts`). El servidor ya
 * filtra: citas programadas o confirmadas de hoy, cumpleaños de hoy, stock crítico y envíos fallidos (7 días).
 */
export function alertsFromSnapshot(snapshot: AlertsSnapshot, now: Date): GlobalAlert[] {
  const day = format(now, "yyyy-MM-dd")
  const alerts: GlobalAlert[] = []
  for (const item of snapshot.criticalItems) alerts.push({
    id: `inventory:${item.itemId}:${day}:${item.stock}:${item.minStock}`, kind: "inventory", important: true,
    title: item.stock === 0 ? "Sin existencias de insumos" : "Stock bajo de insumos",
    detail: item.name,
    meta: `${item.stock} ${inventoryUnit(item.unit, item.stock)} disponibles · Mínimo: ${item.minStock} ${inventoryUnit(item.unit, item.minStock)}`,
    to: `/inventario/${encodeURIComponent(item.itemId)}`,
  })
  for (const log of snapshot.failedDeliveries) alerts.push({
    id: `delivery:${log.id}:${log.sentAt ?? ""}`, kind: "delivery", important: true,
    title: "Mensaje no enviado",
    detail: `${log.patientName || "Paciente no disponible"} · ${notificationChannelLabels[log.channel as NotificationChannel] ?? log.channel}`,
    meta: notificationTypeLabels[log.type as keyof typeof notificationTypeLabels],
    to: `/notificaciones?envio=${encodeURIComponent(log.id)}`,
  })
  // MSG-03 (W15): una plantilla de WhatsApp rechazada o pausada deja ese aviso sin WhatsApp (sale por correo).
  for (const problem of snapshot.templateProblems ?? []) alerts.push({
    id: `template:${problem.id}:${problem.status}:${problem.syncedAt ?? ""}`, kind: "template", important: true,
    title: `Plantilla de WhatsApp ${(providerStatusLabels[problem.status as ProviderTemplateStatus] ?? problem.status).toLowerCase()}`,
    detail: messageTemplateTypeLabels[problem.type as MessageTemplateType] ?? problem.name,
    meta: problem.reason ?? "Revísala en Meta y vuelve a sincronizar.",
    to: "/notificaciones?seccion=template",
  })
  for (const appointment of [...snapshot.appointmentsToday].sort((a, b) => a.start.localeCompare(b.start))) {
    const start = parseISO(appointment.start)
    if (!isValid(start)) continue
    alerts.push({
      id: `appointment:${appointment.id}:${appointment.start}:${appointment.status}`, kind: "appointment", important: false,
      title: `${start.getTime() > now.getTime() ? "Próxima cita" : "Cita de hoy"} · ${format(start, "HH:mm")}`,
      detail: appointment.patientName || "Paciente no disponible",
      meta: `${appointment.status === "confirmada" ? "Confirmada" : "Programada"}${start.getTime() > now.getTime() ? ` · En ${Math.ceil((start.getTime() - now.getTime()) / 60000)} min` : ""}`,
      to: "/citas",
    })
  }
  for (const birthday of snapshot.birthdaysToday) alerts.push({
    id: `birthday:${birthday.patientId}:${day}`, kind: "birthday", important: false,
    title: "Cumpleaños de paciente", detail: birthday.patientName || "Paciente no disponible", meta: "Cumple años hoy",
    to: `/pacientes/${encodeURIComponent(birthday.patientId)}`,
  })
  return alerts
}

function useNow() {
  const [now, setNow] = useState(() => new Date())
  useEffect(() => {
    const update = () => setNow(new Date())
    const timer = window.setInterval(update, 60_000)
    document.addEventListener("visibilitychange", update)
    return () => { clearInterval(timer); document.removeEventListener("visibilitychange", update) }
  }, [])
  return now
}

/**
 * Una sola petición cada 5 minutos (`GET /alerts`). Las citas y los cumpleaños llegan a todos; el stock, solo con
 * "Inventario", y los envíos y las plantillas con problemas, solo con "Mensajería" (MC-03: deciden los módulos).
 */
export function useGlobalAlerts(userId: string) {
  const user = useAuthStore(state => state.user)
  const canOpenMessaging = hasModule(user, "mensajeria")
  const kinds: GlobalAlert["kind"][] = ["appointment", "birthday", ...(hasModule(user, "inventario") ? ["inventory" as const] : []), ...(canOpenMessaging ? ["delivery" as const, "template" as const] : [])]
  const now = useNow()
  const snapshot = useQuery({
    queryKey: [...notificationsKeys.all, "alerts", userId],
    queryFn: ({ signal }) => notificationsApi.getAlerts(signal),
    staleTime: 60_000, refetchInterval: 300_000,
  })
  const alerts = useMemo(() => snapshot.data ? alertsFromSnapshot(snapshot.data, now) : [], [snapshot.data, now])
  return {
    alerts, kinds, canOpenMessaging, loading: snapshot.isPending, error: snapshot.isError, refreshing: snapshot.isFetching,
    refresh: () => { void snapshot.refetch() },
  }
}
