import { useState, type FormEvent, type ReactNode } from "react"
import { Mail, MessageCircle, Send } from "lucide-react"
import { toast } from "sonner"

import { Alert, AlertDescription } from "@/components/ui/alert"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { useAuthStore } from "@/modules/auth/store/auth-store"
import { useDemoContext } from "@/modules/saas/state"
import { formatDateTime } from "@/shared/lib/date"
import { getErrorMessage } from "@/shared/lib/error-message"
import { toWhatsAppNumber } from "@/shared/lib/phone"

import { useMessagingStatus, useSendTestMessage } from "../api/notifications.queries"

const providerLabels: Record<string, string> = { smtp: "SMTP", cloud: "API Cloud de Meta", log: "Solo registro (desarrollo)", "": "Sin configurar" }
const qualityLabels: Record<string, string> = { GREEN: "Alta", YELLOW: "Media", RED: "Baja", UNKNOWN: "Sin datos" }
const when = (value: string | null) => value ? formatDateTime(value, { day: "2-digit", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" }) : "—"

interface ChannelSummary {
  enabled: boolean
  provider: string
  lastSentAt: string | null
  lastError: string | null
  lastErrorAt: string | null
  pending: number
}

/**
 * Estado del servicio de mensajería (MSG-01, C13; MSG-03): si cada canal está configurado, el último envío, el último
 * error y los pendientes, para saber por qué "no llegan los mensajes" sin entrar al servidor. En WhatsApp, además, el
 * número, el nombre verificado, la calidad y el último evento del webhook. Con el módulo `administracion` se puede
 * enviar una prueba por cada canal.
 */
export function MessagingServiceStatus() {
  const status = useMessagingStatus()
  const canTest = useAuthStore(state => state.user?.modules.includes("administracion") ?? false)
  const demo = Boolean(useDemoContext(state => state.userId))

  if (status.isError) return <Alert variant="destructive"><AlertDescription>{getErrorMessage(status.error)}</AlertDescription></Alert>
  if (status.isPending) return <p className="messaging-hint">Consultando el estado del servicio…</p>
  const { email, whatsApp } = status.data

  return <div className="messaging-service-status">
    <ChannelCard title="WhatsApp" icon={MessageCircle} status={whatsApp}
      description="Avisos de citas a pacientes con celular, con las plantillas aprobadas por Meta. Si no se puede usar, el aviso sale por correo."
      details={<>
        {whatsApp.provider === "cloud" && <>
          <div><dt>Número</dt><dd>{whatsApp.displayPhoneNumber ?? "—"}</dd></div>
          <div><dt>Nombre verificado</dt><dd>{whatsApp.verifiedName ?? "—"}</dd></div>
          <div><dt>Calidad</dt><dd>{whatsApp.qualityRating ? qualityLabels[whatsApp.qualityRating] ?? whatsApp.qualityRating : "—"}</dd></div>
        </>}
        {whatsApp.enabled && <div><dt>Último evento de Meta</dt><dd>{when(whatsApp.lastWebhookAt)}</dd></div>}
      </>}>
      {canTest && !demo && whatsApp.enabled && <TestForm channel="whatsapp" />}
    </ChannelCard>
    <ChannelCard title="Correo" icon={Mail} status={email}
      description="Avisos de citas cuando WhatsApp no se puede usar, recuperación de contraseña e invitaciones del personal."
      details={email.enabled && email.from !== null ? <div><dt>Remitente</dt><dd>{email.from || "—"}</dd></div> : null}>
      {canTest && !demo && email.enabled && <TestForm channel="email" />}
    </ChannelCard>
  </div>
}

function ChannelCard({ title, description, icon: Icon, status, details, children }: {
  title: string; description: string; icon: typeof Mail; status: ChannelSummary; details?: ReactNode; children?: ReactNode
}) {
  return <Card className="messaging-channel-card">
    <CardHeader>
      <CardTitle><Icon aria-hidden="true" />{title}<Badge variant={status.enabled ? "secondary" : "outline"}>{status.enabled ? "Activo" : "Apagado"}</Badge></CardTitle>
      <CardDescription>{description}</CardDescription>
    </CardHeader>
    <CardContent className="grid gap-3">
      <dl className="messaging-status-list">
        <div><dt>Proveedor</dt><dd>{providerLabels[status.provider] ?? status.provider}</dd></div>
        {details}
        <div><dt>Último envío</dt><dd>{when(status.lastSentAt)}</dd></div>
        <div><dt>En cola</dt><dd>{status.pending}</dd></div>
        <div><dt>Último error</dt><dd>{status.lastError ? <>{status.lastError} <small>({when(status.lastErrorAt)})</small></> : "—"}</dd></div>
      </dl>
      {!status.enabled && <p className="messaging-hint">Mientras el canal esté apagado, sus mensajes no se registran ni se envían.</p>}
      {children}
    </CardContent>
  </Card>
}

/** Correo: a una dirección. WhatsApp: la plantilla de recordatorio aprobada, con valores de ejemplo, a un celular. */
function TestForm({ channel }: { channel: "email" | "whatsapp" }) {
  const [to, setTo] = useState("")
  const send = useSendTestMessage()
  const whatsApp = channel === "whatsapp", value = to.trim()
  const invalidPhone = whatsApp && value.length > 0 && !toWhatsAppNumber(value)
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!value || invalidPhone) return
    try {
      await send.mutateAsync({ channel, to: value })
      toast.success(whatsApp ? `WhatsApp de prueba enviado a ${value}` : `Correo de prueba enviado a ${value}`)
    } catch (error) {
      toast.error(getErrorMessage(error))
    }
  }
  const id = `messaging-test-${channel}`
  return <form className="messaging-test-form" onSubmit={event => void submit(event)} noValidate>
    <Label htmlFor={id}>{whatsApp ? "Enviar el recordatorio de prueba al celular" : "Enviar un correo de prueba a"}</Label>
    <div>
      <Input id={id} type={whatsApp ? "tel" : "email"} value={to} onChange={event => setTo(event.target.value)}
        placeholder={whatsApp ? "0991234567" : "correo@ejemplo.com"} aria-invalid={invalidPhone} aria-describedby={invalidPhone ? `${id}-error` : undefined} />
      <Button type="submit" variant="outline" disabled={send.isPending || !value || invalidPhone}><Send aria-hidden="true" />{send.isPending ? "Enviando…" : "Enviar prueba"}</Button>
    </div>
    {invalidPhone && <p id={`${id}-error`} className="messaging-hint" role="alert">No es un celular: usa 09XXXXXXXX o el número con su código de país.</p>}
    {whatsApp && <p className="messaging-hint">Usa la plantilla de recordatorio aprobada por Meta, con datos de ejemplo. Cada mensaje entregado se cobra.</p>}
  </form>
}
