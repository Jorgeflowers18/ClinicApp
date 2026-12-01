import { useEffect, useRef } from "react"
import { zodResolver } from "@hookform/resolvers/zod"
import { useWatch } from "react-hook-form"
import { Copy, Minus, Plus, RefreshCw, Save } from "lucide-react"
import { toast } from "sonner"
import { Alert, AlertDescription } from "@/components/ui/alert"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select"
import { Switch } from "@/components/ui/switch"
import { Textarea } from "@/components/ui/textarea"
import { useAuthStore } from "@/modules/auth/store/auth-store"
import { useValidatedForm as useForm } from "@/shared/hooks/use-validated-form"
import { formatDateTime } from "@/shared/lib/date"
import { getErrorMessage } from "@/shared/lib/error-message"
import { applyServerFieldErrors } from "@/shared/lib/field-issues"
import { NotificationMessagePreview } from "./notification-message-preview"
import { useSaveMessageTemplate, useSyncWhatsAppTemplates } from "../api/notifications.queries"
import { useTemplateNavigationGuard } from "../hooks/use-template-navigation-guard"
import { providerStatusVariant, variableAllowed, whatsAppPlaceholderCount, whatsAppTextWithVariables } from "../lib/message-template"
import {
  messageTemplateTypeHints, messageTemplateTypeLabels, providerStatusLabels, whatsAppTemplateSchema,
  type MessageTemplate, type MessageTemplatesCatalog, type WhatsAppTemplateFormValues,
} from "../types/notification.types"

/**
 * Una plantilla de WhatsApp (MSG-03). El texto lo aprueba Meta y aquí es de solo lectura: se guardan el nombre y el
 * idioma en Meta, qué variable de la app va en cada {{n}} y si se envía (solo si Meta la aprobó). "Copiar texto"
 * sirve para registrarla en Meta, y "Sincronizar con Meta" trae su estado.
 */
export function WhatsAppTemplateForm({ template, catalog, channelName, onDirtyChange }: {
  template: MessageTemplate; catalog: MessageTemplatesCatalog; channelName: string; onDirtyChange: (dirty: boolean) => void
}) {
  const save = useSaveMessageTemplate(), sync = useSyncWhatsAppTemplates(), submitting = useRef(false)
  const canSync = useAuthStore(state => state.user?.modules.includes("administracion") ?? false)
  const provider = template.provider ?? { templateName: null, language: null, status: "sin_configurar" as const, statusReason: null, syncedAt: null }
  const initial: WhatsAppTemplateFormValues = {
    templateName: provider.templateName ?? "", language: provider.language ?? "es",
    variables: [...template.variables].sort((a, b) => a.position - b.position).map(variable => variable.token), active: template.active,
  }
  const saved = useRef(initial)
  const form = useForm<WhatsAppTemplateFormValues>({ resolver: zodResolver(whatsAppTemplateSchema), defaultValues: initial })
  const { handleSubmit, register, setValue, reset, clearErrors, setError, control, formState: { errors, isSubmitting, isDirty } } = form
  useTemplateNavigationGuard(isDirty || isSubmitting, isSubmitting, () => reset(saved.current))
  useEffect(() => { onDirtyChange(isDirty || isSubmitting) }, [isDirty, isSubmitting, onDirtyChange])
  useEffect(() => () => onDirtyChange(false), [onDirtyChange])

  const variables = useWatch({ control, name: "variables" }) ?? [], active = useWatch({ control, name: "active" })
  const approved = provider.status === "aprobada"
  const placeholders = whatsAppPlaceholderCount(template.body)
  const available = catalog.variables.filter(variable => variableAllowed(variable.scope, template.type))
  const options = Object.fromEntries(available.map(variable => [variable.token, variable.label]))
  const rows = Math.max(placeholders, variables.length)

  function setVariables(next: string[]) { setValue("variables", next, { shouldDirty: true, shouldValidate: true }) }

  async function onSubmit(values: WhatsAppTemplateFormValues) {
    if (submitting.current) return
    submitting.current = true; clearErrors("root.server")
    try {
      const updated = await save.mutateAsync({ id: template.id, values })
      const next = {
        templateName: updated.provider?.templateName ?? "", language: updated.provider?.language ?? "es",
        variables: [...updated.variables].sort((a, b) => a.position - b.position).map(variable => variable.token), active: updated.active,
      }
      saved.current = next
      reset(next)
      toast.success("Plantilla guardada")
    } catch (error) {
      if (!applyServerFieldErrors(form, error).length) setError("root.server", { message: getErrorMessage(error) })
    } finally { submitting.current = false }
  }

  async function copyText() {
    try {
      await navigator.clipboard.writeText(template.body)
      toast.success("Texto copiado: pégalo en Meta al crear la plantilla")
    } catch {
      toast.error("No se pudo copiar. Selecciona el texto y cópialo a mano.")
    }
  }

  async function syncWithMeta() {
    try {
      await sync.mutateAsync()
      toast.success("Plantillas sincronizadas con Meta")
    } catch (error) {
      toast.error(getErrorMessage(error))
    }
  }

  return <form noValidate onSubmit={event => void handleSubmit(values => onSubmit(values))(event)} className="messaging-template-layout" aria-label={template.name}>
    <fieldset disabled={isSubmitting} className="messaging-template-editor">
      <div className="messaging-template-heading">
        <h3>{messageTemplateTypeLabels[template.type]} <Badge variant="outline">{channelName}</Badge> <Badge variant={providerStatusVariant(provider.status)}>{providerStatusLabels[provider.status]}</Badge></h3>
        <p className="messaging-hint">{messageTemplateTypeHints[template.type]} Solo sale por WhatsApp si Meta la aprobó y está activa; si no, el aviso sale por correo.</p>
        <p className="messaging-hint">{provider.syncedAt ? `Última sincronización con Meta: ${formatDateTime(provider.syncedAt)}.` : "Todavía no se sincronizó con Meta."}</p>
      </div>
      {provider.statusReason && <Alert variant={provider.status === "rechazada" || provider.status === "no_coincide" ? "destructive" : "default"}><AlertDescription>{provider.statusReason}</AlertDescription></Alert>}
      <div className="messaging-template-active">
        <Switch id="template-active" checked={active} disabled={!approved && !active} onCheckedChange={checked => setValue("active", checked, { shouldDirty: true })} />
        <Label htmlFor="template-active">Enviar este mensaje</Label>
        {!approved && <span className="messaging-hint">Se puede activar cuando Meta la apruebe.</span>}
      </div>
      <div className="messaging-template-provider">
        <Field data-invalid={Boolean(errors.templateName)}><FieldLabel htmlFor="template-provider-name">Nombre en Meta</FieldLabel>
          <Input id="template-provider-name" aria-invalid={Boolean(errors.templateName)} aria-describedby={errors.templateName ? "template-provider-name-error" : undefined} {...register("templateName")} />
          <FieldError id="template-provider-name-error" errors={errors.templateName ? [errors.templateName] : undefined} />
        </Field>
        <Field data-invalid={Boolean(errors.language)}><FieldLabel htmlFor="template-provider-language">Idioma</FieldLabel>
          <Input id="template-provider-language" aria-invalid={Boolean(errors.language)} aria-describedby={errors.language ? "template-provider-language-error" : undefined} {...register("language")} />
          <FieldError id="template-provider-language-error" errors={errors.language ? [errors.language] : undefined} />
        </Field>
      </div>
      <Field>
        <FieldLabel htmlFor="template-whatsapp-body">Texto en Meta (solo lectura)</FieldLabel>
        <Textarea id="template-whatsapp-body" rows={4} readOnly value={template.body} />
        <span className="messaging-hint">{approved ? "Es el texto que aprobó Meta." : "Es el texto sugerido: créalo en Meta con este contenido, categoría Utilidad."}</span>
      </Field>
      <div>
        <p className="messaging-field-heading">Variable de cada marcador</p>
        <ol className="messaging-whatsapp-variables">
          {Array.from({ length: rows }, (_, index) => <li key={index}>
            <Label htmlFor={`template-variable-${index}`}><code>{`{{${index + 1}}}`}</code></Label>
            <Select items={options} value={variables[index] || null} onValueChange={value => { const next = [...variables]; next[index] = value ?? ""; setVariables(next) }}>
              <SelectTrigger id={`template-variable-${index}`} className="w-full" aria-invalid={Boolean(errors.variables)}><SelectValue placeholder="Elige la variable" /></SelectTrigger>
              <SelectContent>{available.map(variable => <SelectItem key={variable.token} value={variable.token}>{variable.label}</SelectItem>)}</SelectContent>
            </Select>
          </li>)}
        </ol>
        <div className="messaging-whatsapp-variable-actions">
          <Button type="button" size="sm" variant="outline" onClick={() => setVariables([...variables, ""])}><Plus aria-hidden="true" />Agregar marcador</Button>
          {variables.length > 0 && <Button type="button" size="sm" variant="ghost" onClick={() => setVariables(variables.slice(0, -1))}><Minus aria-hidden="true" />Quitar el último</Button>}
        </div>
        <FieldError errors={errors.variables ? [{ message: errors.variables.message ?? errors.variables.root?.message ?? "Elige una variable para cada marcador" }] : undefined} />
        {placeholders !== variables.length && <p className="messaging-hint" role="status">El texto tiene {placeholders} marcador(es) y hay {variables.length} variable(s): deben coincidir para que se envíe.</p>}
      </div>
      <div className="messaging-whatsapp-actions">
        <Button type="button" variant="outline" onClick={() => void copyText()}><Copy aria-hidden="true" />Copiar texto</Button>
        {canSync && <Button type="button" variant="outline" disabled={sync.isPending} onClick={() => void syncWithMeta()}><RefreshCw aria-hidden="true" />{sync.isPending ? "Sincronizando…" : "Sincronizar con Meta"}</Button>}
      </div>
    </fieldset>
    <NotificationMessagePreview subject={null} message={whatsAppTextWithVariables(template.body, variables)} type={template.type} variables={catalog.variables} />
    {errors.root?.server && <Alert variant="destructive" className="messaging-save-error"><AlertDescription>{errors.root.server.message}</AlertDescription></Alert>}
    <div className="messaging-template-actions" data-form-actions="" data-context="page"><Button type="submit" disabled={isSubmitting || !isDirty}><Save aria-hidden="true" />{isSubmitting ? "Guardando..." : "Guardar plantilla"}</Button></div>
  </form>
}
