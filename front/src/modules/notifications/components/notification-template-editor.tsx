import { useEffect, useRef, useState } from "react"
import { zodResolver } from "@hookform/resolvers/zod"
import { useWatch } from "react-hook-form"
import { FileText, Lock, Plus, Save } from "lucide-react"
import { toast } from "sonner"
import { Alert, AlertDescription } from "@/components/ui/alert"
import { AlertDialog, AlertDialogContent, AlertDialogDescription, AlertDialogHeader, AlertDialogTitle } from "@/components/ui/alert-dialog"
import { Badge } from "@/components/ui/badge"
import { Button } from "@/components/ui/button"
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card"
import { Field, FieldError, FieldLabel } from "@/components/ui/field"
import { Input } from "@/components/ui/input"
import { Label } from "@/components/ui/label"
import { Skeleton } from "@/components/ui/skeleton"
import { Switch } from "@/components/ui/switch"
import { Textarea } from "@/components/ui/textarea"
import { useValidatedForm as useForm } from "@/shared/hooks/use-validated-form"
import { getErrorMessage } from "@/shared/lib/error-message"
import { applyServerFieldErrors } from "@/shared/lib/field-issues"
import { NotificationMessagePreview } from "./notification-message-preview"
import { WhatsAppTemplateForm } from "./whatsapp-template-form"
import { useMessageTemplates, useSaveMessageTemplate } from "../api/notifications.queries"
import { useTemplateNavigationGuard } from "../hooks/use-template-navigation-guard"
import { isAppointmentTemplate, providerStatusVariant, templateVariableIssue, usedVariables, variableAllowed } from "../lib/message-template"
import {
  messageTemplateLimits, messageTemplateSchema, messageTemplateTypeHints, messageTemplateTypeLabels, providerStatusLabels,
  type MessageTemplate, type MessageTemplateFormValues, type MessageTemplatesCatalog,
} from "../types/notification.types"

/**
 * Las plantillas del servicio de mensajería (MSG-02): una por tipo de mensaje y canal. Se ven todas, también las del
 * personal (solo lectura), con las variables que usan y una vista previa.
 */
export function NotificationTemplateEditor() {
  const query = useMessageTemplates()
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [dirty, setDirty] = useState(false), [requestedId, setRequestedId] = useState<string | null>(null)
  const cancelRef = useRef<HTMLButtonElement>(null)

  if (query.isPending) return <Skeleton className="h-48 w-full" aria-label="Cargando plantillas" />
  if (!query.data?.templates.length) return <Alert variant="destructive"><AlertDescription>No se pudieron cargar las plantillas. No se ha abierto un formulario vacío sobre tus datos.</AlertDescription><Button variant="outline" onClick={() => void query.refetch()}>Reintentar carga de plantillas</Button></Alert>

  const catalog = query.data
  const selected = catalog.templates.find(template => template.id === selectedId) ?? catalog.templates[0]
  const groups = [
    { label: "Avisos a pacientes", items: catalog.templates.filter(template => isAppointmentTemplate(template.type)) },
    { label: "Correos al personal", items: catalog.templates.filter(template => !isAppointmentTemplate(template.type)) },
  ].filter(group => group.items.length)
  const channelName = (code: string) => catalog.channels.find(channel => channel.code === code)?.name ?? code
  const choose = (id: string) => { if (id !== selected.id) { if (dirty) setRequestedId(id); else setSelectedId(id) } }

  return <Card className="clinic-notification-template messaging-template">
    <CardHeader><CardTitle><FileText aria-hidden="true" />Plantillas de mensajes</CardTitle><CardDescription>Cada tipo de mensaje tiene su plantilla por canal. Las de WhatsApp las aprueba Meta; las del personal se pueden ver, pero no editar.</CardDescription></CardHeader>
    <CardContent className="messaging-templates">
      {query.isError && <Alert variant="destructive"><AlertDescription>No se pudieron actualizar las plantillas desde el servidor. Tu borrador se conserva.</AlertDescription><Button variant="outline" onClick={() => void query.refetch()}>Reintentar carga de plantillas</Button></Alert>}
      <nav className="messaging-template-list" aria-label="Plantillas">
        {groups.map(group => <div key={group.label} role="group" aria-label={group.label}>
          <p className="messaging-field-heading">{group.label}</p>
          <ul>{group.items.map(template => <li key={template.id}>
            <Button type="button" variant={template.id === selected.id ? "secondary" : "ghost"} aria-current={template.id === selected.id ? "true" : undefined} onClick={() => choose(template.id)}>
              <span>{messageTemplateTypeLabels[template.type]}</span>
              <span className="messaging-template-badges">
                <Badge variant="outline">{channelName(template.channel)}</Badge>
                {!template.editable && <Badge variant="secondary"><Lock aria-hidden="true" />Solo lectura</Badge>}
                {template.provider && <Badge variant={providerStatusVariant(template.provider.status)}>{providerStatusLabels[template.provider.status]}</Badge>}
                {!template.active && (!template.provider || template.provider.status === "aprobada") && <Badge variant="destructive">Inactiva</Badge>}
              </span>
            </Button>
          </li>)}</ul>
        </div>)}
      </nav>
      {selected.channel === "whatsapp"
        ? <WhatsAppTemplateForm key={`${selected.id}:${selected.provider?.status}:${selected.body}`} template={selected} catalog={catalog} channelName={channelName(selected.channel)} onDirtyChange={setDirty} />
        : <TemplateForm key={selected.id} template={selected} catalog={catalog} channelName={channelName(selected.channel)} onDirtyChange={setDirty} />}
    </CardContent>
    <AlertDialog open={requestedId !== null} onOpenChange={open => { if (!open) setRequestedId(null) }}>
      <AlertDialogContent className="messaging-discard" initialFocus={cancelRef}>
        <AlertDialogHeader><AlertDialogTitle>¿Descartar los cambios de la plantilla?</AlertDialogTitle><AlertDialogDescription>Hay cambios sin guardar. Puedes seguir editando o pasar a la otra plantilla sin guardarlos.</AlertDialogDescription></AlertDialogHeader>
        <div className="messaging-discard-actions"><Button ref={cancelRef} variant="outline" onClick={() => setRequestedId(null)}>Continuar editando</Button><Button variant="destructive" onClick={() => { setSelectedId(requestedId); setRequestedId(null); setDirty(false) }}>Descartar cambios</Button></div>
      </AlertDialogContent>
    </AlertDialog>
  </Card>
}

function TemplateForm({ template, catalog, channelName, onDirtyChange }: {
  template: MessageTemplate; catalog: MessageTemplatesCatalog; channelName: string; onDirtyChange: (dirty: boolean) => void
}) {
  const save = useSaveMessageTemplate(), submitting = useRef(false)
  const requiresSubject = template.subject !== null
  const initial: MessageTemplateFormValues = { subject: template.subject ?? "", body: template.body, active: template.active }
  const saved = useRef(initial)
  const form = useForm<MessageTemplateFormValues>({ resolver: zodResolver(messageTemplateSchema(requiresSubject)), defaultValues: initial })
  const { handleSubmit, register, setValue, getValues, reset, clearErrors, setError, control, formState: { errors, isSubmitting, isDirty } } = form
  useTemplateNavigationGuard(isDirty || isSubmitting, isSubmitting, () => reset(saved.current))
  useEffect(() => { onDirtyChange(isDirty || isSubmitting) }, [isDirty, isSubmitting, onDirtyChange])
  useEffect(() => () => onDirtyChange(false), [onDirtyChange])

  const subject = useWatch({ control, name: "subject" }) ?? "", body = useWatch({ control, name: "body" }) ?? "", active = useWatch({ control, name: "active" })
  const subjectRef = useRef<HTMLInputElement | null>(null), bodyRef = useRef<HTMLTextAreaElement | null>(null), lastField = useRef<"subject" | "body">("body")
  const { ref: subjectRegisterRef, ...subjectRegister } = register("subject")
  const { ref: bodyRegisterRef, ...bodyRegister } = register("body")
  const available = catalog.variables.filter(variable => variableAllowed(variable.scope, template.type))
  const used = usedVariables(requiresSubject ? subject : null, body, catalog.variables)
  const readOnly = !template.editable

  function insertVariable(token: string) {
    const field = requiresSubject ? lastField.current : "body"
    const element = field === "subject" ? subjectRef.current : bodyRef.current
    const current = getValues(field) ?? ""
    const start = element?.selectionStart ?? current.length, end = element?.selectionEnd ?? current.length
    setValue(field, `${current.slice(0, start)}${token}${current.slice(end)}`, { shouldDirty: true, shouldValidate: true })
    requestAnimationFrame(() => {
      if (!element) return
      element.focus()
      element.setSelectionRange(start + token.length, start + token.length)
    })
  }

  async function onSubmit(values: MessageTemplateFormValues) {
    // Las mismas reglas de variables que el servidor (P7), para avisar antes de enviar.
    const subjectIssue = requiresSubject ? templateVariableIssue(values.subject, template.type, catalog.variables) : null
    const bodyIssue = templateVariableIssue(values.body, template.type, catalog.variables)
    if (subjectIssue) setError("subject", { message: subjectIssue })
    if (bodyIssue) setError("body", { message: bodyIssue })
    if (subjectIssue || bodyIssue || submitting.current) return
    submitting.current = true; clearErrors("root.server")
    try {
      const updated = await save.mutateAsync({ id: template.id, values })
      const next = { subject: updated.subject ?? "", body: updated.body, active: updated.active }
      saved.current = next
      reset(next)
      toast.success("Plantilla guardada")
    } catch (error) {
      if (!applyServerFieldErrors(form, error).length) setError("root.server", { message: getErrorMessage(error) })
    } finally { submitting.current = false }
  }

  return <form noValidate onSubmit={event => void handleSubmit(values => onSubmit(values))(event)} className="messaging-template-layout" aria-label={template.name}>
    <fieldset disabled={isSubmitting} className="messaging-template-editor">
      <div className="messaging-template-heading">
        <h3>{messageTemplateTypeLabels[template.type]} <Badge variant="outline">{channelName}</Badge></h3>
        <p className="messaging-hint">{messageTemplateTypeHints[template.type]}</p>
      </div>
      {readOnly
        ? <p className="messaging-template-readonly"><Lock aria-hidden="true" />Solo lectura: lleva el enlace para elegir la contraseña, así que siempre se envía y su texto solo cambia con una actualización del sistema.</p>
        : <div className="messaging-template-active">
          <Switch id="template-active" checked={active} onCheckedChange={checked => setValue("active", checked, { shouldDirty: true })} />
          <Label htmlFor="template-active">Enviar este mensaje</Label>
          {!active && <span className="messaging-hint">Inactiva: no se envía, pero se sigue viendo aquí.</span>}
        </div>}
      {!readOnly && <div><p className="messaging-field-heading">Variables disponibles</p><div className="messaging-variables" role="group" aria-label="Insertar variable">
        {available.map(variable => <Button key={variable.token} type="button" variant="outline" size="sm" title={variable.source} onClick={() => insertVariable(variable.token)}><Plus aria-hidden="true" />{variable.label}</Button>)}
      </div></div>}
      {requiresSubject && <Field data-invalid={Boolean(errors.subject)}><FieldLabel htmlFor="template-subject">Asunto</FieldLabel>
        <Input id="template-subject" readOnly={readOnly} maxLength={messageTemplateLimits.subject.max} aria-invalid={Boolean(errors.subject)} aria-describedby={errors.subject ? "template-subject-error" : undefined}
          {...subjectRegister} ref={node => { subjectRegisterRef(node); subjectRef.current = node }} onFocus={() => { lastField.current = "subject" }} />
        <FieldError id="template-subject-error" errors={errors.subject ? [errors.subject] : undefined} />
      </Field>}
      <Field data-invalid={Boolean(errors.body)}><FieldLabel htmlFor="template-body">Mensaje</FieldLabel>
        <Textarea id="template-body" rows={7} readOnly={readOnly} aria-invalid={Boolean(errors.body)} aria-describedby={errors.body ? "template-body-error template-body-count" : "template-body-count"}
          {...bodyRegister} ref={node => { bodyRegisterRef(node); bodyRef.current = node }} onFocus={() => { lastField.current = "body" }} />
        <FieldError id="template-body-error" errors={errors.body ? [errors.body] : undefined} /><span id="template-body-count" className="messaging-character-count">{body.length} de {messageTemplateLimits.body.max} caracteres</span>
      </Field>
      <div>
        <p className="messaging-field-heading">Variables que usa</p>
        {used.length ? <ol className="messaging-template-used">{used.map(variable => <li key={variable.token}>
          <code>{variable.token}</code><span>{variable.source}</span>
          {variable.fallback !== null && <span className="messaging-hint">Si falta: {variable.fallback ? `"${variable.fallback}"` : "se deja vacío"}</span>}
        </li>)}</ol> : <p className="messaging-hint">Esta plantilla no usa variables.</p>}
      </div>
      {!readOnly && <p className="messaging-hint">Las variables se insertan donde esté el cursor y se reemplazan al enviar el mensaje.</p>}
    </fieldset>
    <NotificationMessagePreview subject={requiresSubject ? subject : null} message={body} type={template.type} variables={catalog.variables} />
    {errors.root?.server && <Alert variant="destructive" className="messaging-save-error"><AlertDescription>{errors.root.server.message}</AlertDescription></Alert>}
    {!readOnly && <div className="messaging-template-actions" data-form-actions="" data-context="page"><Button type="submit" disabled={isSubmitting || !isDirty}><Save aria-hidden="true" />{isSubmitting ? "Guardando..." : "Guardar plantilla"}</Button></div>}
  </form>
}
