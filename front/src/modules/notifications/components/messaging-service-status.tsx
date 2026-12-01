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

import type { MessagingChannelStatus } from "../api/notifications.contract"
import { useMessagingStatus, useSendTestMessage } from "../api/notifications.queries"

const providerLabels: Record<string, string> = { smtp: "SMTP", log: "Solo registro (desarrollo)", "": "Sin configurar" }
const when = (value: string | null) => value ? formatDateTime(value, { day: "2-digit", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" }) : "—"

/**
 * Estado del servicio de mensajería (MSG-01, C13): si cada canal está configurado, el último envío, el último error y
 * los pendientes, para saber por qué "no llegan los mensajes" sin entrar al servidor. Con el módulo
 * `administracion` se puede enviar un correo de prueba.
 */
export function MessagingServiceStatus() {
  const status = useMessagingStatus()
  const canTest = useAuthStore(state => state.user?.modules.includes("administracion") ?? false)
  const demo = Boolean(useDemoContext(state => state.userId))

  if (status.isError) return <Alert variant="destructive"><AlertDescription>{getErrorMessage(status.error)}</AlertDescription></Alert>
  if (status.isPending) return <p className="messaging-hint">Consultando el estado del servicio…</p>

  return <div className="messaging-service-status">
    <ChannelCard title="Correo" icon={Mail} status={status.data.email}
      description="Avisos de citas a pacientes con correo, recuperación de contraseña e invitaciones del personal.">
      {canTest && !demo && status.data.email.enabled && <TestEmailForm />}
    </ChannelCard>
    <ChannelCard title="WhatsApp" icon={MessageCircle} status={status.data.whatsApp}
      description="Avisos de citas a pacientes con celular. Se conecta con la cuenta de Meta de la clínica (MSG-03)." />
  </div>
}

function ChannelCard({ title, description, icon: Icon, status, children }: {
  title: string; description: string; icon: typeof Mail; status: MessagingChannelStatus; children?: ReactNode
}) {
  return <Card className="messaging-channel-card">
    <CardHeader>
      <CardTitle><Icon aria-hidden="true" />{title}<Badge variant={status.enabled ? "secondary" : "outline"}>{status.enabled ? "Activo" : "Apagado"}</Badge></CardTitle>
      <CardDescription>{description}</CardDescription>
    </CardHeader>
    <CardContent className="grid gap-3">
      <dl className="messaging-status-list">
        <div><dt>Proveedor</dt><dd>{providerLabels[status.provider] ?? status.provider}</dd></div>
        {status.enabled && status.from !== null && <div><dt>Remitente</dt><dd>{status.from || "—"}</dd></div>}
        <div><dt>Último envío</dt><dd>{when(status.lastSentAt)}</dd></div>
        <div><dt>En cola</dt><dd>{status.pending}</dd></div>
        <div><dt>Último error</dt><dd>{status.lastError ? <>{status.lastError} <small>({when(status.lastErrorAt)})</small></> : "—"}</dd></div>
      </dl>
      {!status.enabled && <p className="messaging-hint">Mientras el canal esté apagado, sus mensajes no se registran ni se envían.</p>}
      {children}
    </CardContent>
  </Card>
}

function TestEmailForm() {
  const [to, setTo] = useState("")
  const send = useSendTestMessage()
  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!to.trim()) return
    try {
      await send.mutateAsync({ to: to.trim() })
      toast.success(`Correo de prueba enviado a ${to.trim()}`)
    } catch (error) {
      toast.error(getErrorMessage(error))
    }
  }
  return <form className="messaging-test-form" onSubmit={event => void submit(event)} noValidate>
    <Label htmlFor="messaging-test-to">Enviar un correo de prueba a</Label>
    <div>
      <Input id="messaging-test-to" type="email" value={to} onChange={event => setTo(event.target.value)} placeholder="correo@ejemplo.com" />
      <Button type="submit" variant="outline" disabled={send.isPending || !to.trim()}><Send aria-hidden="true" />{send.isPending ? "Enviando…" : "Enviar prueba"}</Button>
    </div>
  </form>
}
