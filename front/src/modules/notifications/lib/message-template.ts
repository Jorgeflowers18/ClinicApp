import type { Appointment, Professional } from "@/modules/appointments/types/appointment.types"
import type { Patient } from "@/modules/patients/types/patient.types"
import type { MessageTemplateType, MessageVariable, MessageVariableScope, ProviderTemplateStatus } from "../types/notification.types"

/**
 * Variables de las plantillas (MSG-02). Las mismas reglas que el servidor (`TemplateVariables` y `TemplateRenderer`),
 * para que la vista previa coincida con lo que se envía.
 */
const variablePattern = /\[[^[\]\r\n]+\]|\{[^{}\r\n]+\}/g

/** Variantes con llaves que ofrecía el editor antes de MSG-02: se envían igual y se guardan con corchetes. */
const variableAliases: Record<string, string> = {
  "{nombre_paciente}": "[nombre del cliente]",
  "{nombre_institucion}": "[nombre de la clínica]",
  "{fecha_cita}": "[fecha de la cita]",
  "{hora_cita}": "[hora de la cita]",
  "{profesional}": "[profesional]",
  "{especialidad}": "[especialidad]",
  "{tratamiento}": "[tratamiento]",
  "{consultorio}": "[consultorio]",
}

const canonicalToken = (token: string) => variableAliases[token] ?? token

/** El texto con las variantes con llaves convertidas a corchetes (lo mismo que hace el servidor al guardar). */
export const normalizeTemplateText = (text: string) => text.replace(variablePattern, canonicalToken)

const appointmentTypes: readonly string[] = ["confirmacion_cita", "recordatorio_cita", "reprogramacion_cita", "cancelacion_cita"]

export const isAppointmentTemplate = (type: MessageTemplateType) => appointmentTypes.includes(type)

/** Si una variable de `scope` se puede usar en una plantilla de `type`. */
export function variableAllowed(scope: MessageVariableScope, type: MessageTemplateType) {
  if (scope === "todas") return true
  if (scope === "cita") return isAppointmentTemplate(type)
  if (scope === "reprogramacion") return type === "reprogramacion_cita"
  return !isAppointmentTemplate(type)
}

/** Las variables del catálogo que usa el texto, sin repetir, en el orden en que aparecen (primero el asunto). */
export function usedVariables(subject: string | null, body: string, catalog: MessageVariable[]): MessageVariable[] {
  const byToken = new Map(catalog.map(variable => [variable.token, variable]))
  const tokens = [...`${subject ?? ""}\n${body}`.matchAll(variablePattern)].map(match => canonicalToken(match[0]))
  return [...new Set(tokens)].flatMap(token => byToken.get(token) ?? [])
}

/** El primer problema de variables de un campo, con el mismo texto que el `400` del servidor; `null` si no hay. */
export function templateVariableIssue(text: string, type: MessageTemplateType, catalog: MessageVariable[]): string | null {
  for (const match of text.matchAll(variablePattern)) {
    const token = canonicalToken(match[0]), variable = catalog.find(item => item.token === token)
    if (!variable) return `La variable ${match[0]} no existe. Usa las variables del editor.`
    if (!variableAllowed(variable.scope, type)) return `La variable ${token} no se puede usar en esta plantilla.`
  }
  return null
}

export interface MessageIssue { field: "appointmentId" | "institutionName" | "patientId" | "professionalId" | "start" | "message"; message: string }
export interface AppointmentMessageContext {
  institutionName: string | null
  appointment?: Appointment | null
  patient?: Pick<Patient, "id" | "firstName" | "lastName"> | null
  professional?: Pick<Professional, "id" | "name"> | null
  specialty?: string | null
  treatmentName?: string | null
  roomName?: string | null
}
export interface ResolvedMessage { message: string; issues: MessageIssue[]; complete: boolean }

/** Active appointment states, the same ones the server uses for reminders. */
export const hasActiveAppointmentStatus = (appointment: Pick<Appointment, "status">) => ["programada", "confirmada"].includes(appointment.status)

/** Variables que, si faltan en una cita real, se explican con un aviso propio. */
const missing: Record<string, MessageIssue> = {
  "[nombre del cliente]": { field: "patientId", message: "No se pudo identificar al paciente vinculado a esta cita." },
  "[nombre de la clínica]": { field: "institutionName", message: "Configura el nombre de la institución en Perfil institucional." },
  "[fecha de la cita]": { field: "start", message: "Esta cita no tiene una fecha de inicio válida." },
  "[hora de la cita]": { field: "start", message: "Esta cita no tiene una hora de inicio válida." },
  "[profesional]": { field: "professionalId", message: "Esta cita no tiene un profesional asignado disponible." },
}

/**
 * Una sola pasada, sustitución literal: un valor nunca se interpreta como otra variable. Si falta el valor, va el
 * texto de respaldo del catálogo (como en el servidor); si tampoco hay, el ejemplo, con un aviso.
 */
function resolve(text: string, values: Record<string, string | null | undefined>, catalog: MessageVariable[]): ResolvedMessage {
  const issues: MessageIssue[] = []
  const message = text.replace(variablePattern, original => {
    const token = canonicalToken(original), variable = catalog.find(item => item.token === token)
    if (!variable) {
      issues.push({ field: "message", message: `La variable ${original} no existe. Usa las variables del editor.` })
      return original
    }
    const value = values[token]
    if (value?.trim()) return value
    if (missing[token]) issues.push(missing[token])
    if (variable.fallback !== null) return variable.fallback
    if (!missing[token]) issues.push({ field: "message", message: `${variable.label}: se completa al enviar el mensaje.` })
    return variable.example
  })
  const unique = issues.filter((issue, index) => issues.findIndex(other => other.field === issue.field && other.message === issue.message) === index)
  return { message, issues: unique, complete: unique.length === 0 }
}

const timeZone = "America/Guayaquil"

/** "12 de septiembre" y "10:00 am", en la hora de la clínica: el mismo formato que el servidor. */
export function appointmentDateTime(start: string | undefined) {
  if (!start || !Number.isFinite(new Date(start).getTime())) return null
  const value = new Date(start)
  return {
    date: new Intl.DateTimeFormat("es-EC", { day: "numeric", month: "long", timeZone }).format(value),
    time: new Intl.DateTimeFormat("en-US", { hour: "numeric", minute: "2-digit", hour12: true, timeZone }).format(value).toLowerCase(),
  }
}

export function resolveAppointmentMessage(text: string, context: AppointmentMessageContext, catalog: MessageVariable[]): ResolvedMessage {
  const { appointment } = context
  const patient = appointment && context.patient?.id === appointment.patientId ? context.patient : null
  const professional = appointment && context.professional?.id === appointment.professionalId ? context.professional : null
  const date = appointmentDateTime(appointment?.start)
  const result = resolve(text, {
    "[nombre del cliente]": patient ? `${patient.firstName} ${patient.lastName}`.trim() : null,
    "[nombre de la clínica]": context.institutionName,
    "[fecha de la cita]": date?.date,
    "[hora de la cita]": date?.time,
    "[profesional]": professional?.name,
    "[especialidad]": professional ? context.specialty : null,
    "[tratamiento]": context.treatmentName,
    "[consultorio]": context.roomName,
  }, catalog)
  if (!appointment) {
    result.issues.unshift({ field: "appointmentId", message: "Selecciona una cita para generar la vista previa." })
    result.complete = false
  }
  return result
}

/** Solo esta vista previa, rotulada como de ejemplo, usa los valores de ejemplo del catálogo. */
export function resolveExampleMessage(text: string, institutionName: string | null, catalog: MessageVariable[]): ResolvedMessage {
  return resolve(text, Object.fromEntries(catalog.map(variable =>
    [variable.token, variable.token === "[nombre de la clínica]" ? institutionName : variable.example])), catalog)
}

export function whatsappUrl(phone: string | undefined, message: string) {
  let digits = (phone ?? "").replace(/\D/g, "")
  if (/^0\d{9}$/.test(digits)) digits = "593" + digits.slice(1)
  if (!/^[1-9]\d{9,14}$/.test(digits)) return null
  return `https://wa.me/${digits}?text=${encodeURIComponent(message)}`
}

const whatsAppPlaceholder = /\{\{(\d+)\}\}/g

/** Cuántos {{n}} distintos tiene un texto de WhatsApp (el mismo cálculo que la sincronización del servidor). */
export const whatsAppPlaceholderCount = (body: string) => new Set([...body.matchAll(whatsAppPlaceholder)].map(match => match[1])).size

/** El texto de WhatsApp con cada {{n}} cambiado por la variable de la app que va ahí (para la vista previa). */
export const whatsAppTextWithVariables = (body: string, tokens: string[]) =>
  body.replace(whatsAppPlaceholder, (match, position: string) => tokens[Number(position) - 1] || match)

/** Presentation only: approved, waiting, inactive and failed use the shared semantic badges. */
export const providerStatusVariant = (status: ProviderTemplateStatus) =>
  status === "aprobada" ? "success" as const
    : status === "pendiente" || status === "pausada" ? "warning" as const
    : status === "rechazada" || status === "no_coincide" ? "destructive" as const
    : "muted" as const
