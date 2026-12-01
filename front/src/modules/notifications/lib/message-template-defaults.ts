import type { MessageChannelInfo, MessageTemplate, MessageTemplateType, MessageVariable } from "../types/notification.types"

/**
 * Los mismos datos iniciales que el servidor (`MessageTemplateSeed`, MSG-02). Solo los usa la demostración: en modo
 * real, el catálogo y las plantillas salen de `GET /messaging/templates`.
 */
export const defaultMessageVariables: MessageVariable[] = [
  { token: "[nombre de la clínica]", label: "Nombre de la clínica", source: "Nombre del perfil institucional", example: "Clínica Sonrisas", fallback: "la clínica", scope: "todas" },
  { token: "[nombre del cliente]", label: "Nombre del cliente", source: "Nombres y apellidos del paciente", example: "María González", fallback: null, scope: "cita" },
  { token: "[fecha de la cita]", label: "Fecha de la cita", source: "Fecha de inicio de la cita, en la hora de la clínica", example: "12 de septiembre", fallback: null, scope: "cita" },
  { token: "[hora de la cita]", label: "Hora de la cita", source: "Hora de inicio de la cita, en la hora de la clínica", example: "10:00 am", fallback: null, scope: "cita" },
  { token: "[profesional]", label: "Profesional", source: "Nombre del profesional de la cita", example: "Dra. Carla Ríos", fallback: null, scope: "cita" },
  { token: "[especialidad]", label: "Especialidad", source: "Especialidades del profesional de la cita", example: "Ortodoncia", fallback: "", scope: "cita" },
  { token: "[consultorio]", label: "Consultorio", source: "Consultorio de la cita", example: "Consultorio 1", fallback: "por confirmar", scope: "cita" },
  { token: "[tratamiento]", label: "Tratamiento", source: "Tratamiento de la cita", example: "Limpieza dental", fallback: "por confirmar", scope: "cita" },
  { token: "[fecha anterior]", label: "Fecha anterior", source: "Fecha de la cita que el paciente conocía, antes del cambio", example: "10 de septiembre", fallback: null, scope: "reprogramacion" },
  { token: "[hora anterior]", label: "Hora anterior", source: "Hora de la cita que el paciente conocía, antes del cambio", example: "3:30 pm", fallback: null, scope: "reprogramacion" },
  { token: "[nombre del usuario]", label: "Nombre del usuario", source: "Nombre de la cuenta del personal", example: "Ana Torres", fallback: null, scope: "personal" },
  { token: "[enlace]", label: "Enlace", source: "Enlace para elegir la contraseña", example: "https://clinicapp.ec/restablecer?token=…", fallback: null, scope: "personal" },
  { token: "[vigencia]", label: "Vigencia", source: "Cuánto vale el enlace", example: "60 minutos", fallback: null, scope: "personal" },
]

export const defaultMessageChannels: MessageChannelInfo[] = [
  { code: "email", name: "Correo", inUse: true },
  { code: "whatsapp", name: "WhatsApp", inUse: true },
  { code: "sms", name: "SMS", inUse: false },
]

const emailTemplate = (type: MessageTemplateType, name: string, subject: string, body: string, editable = true): Omit<MessageTemplate, "variables" | "updatedAt"> =>
  ({ id: `demo-${type}-email`, type, channel: "email", name, subject, body, editable, active: true })

export const defaultMessageTemplates = [
  emailTemplate("confirmacion_cita", "Confirmación de cita · Correo", "Tu cita en [nombre de la clínica]",
    "Hola [nombre del cliente], tu cita en [nombre de la clínica] quedó agendada para el [fecha de la cita] a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación."),
  emailTemplate("recordatorio_cita", "Recordatorio de cita · Correo", "Recordatorio de tu cita",
    "Hola [nombre del cliente], te escribimos desde [nombre de la clínica] para recordarte tu cita del [fecha de la cita] a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación. ¡Te esperamos!"),
  emailTemplate("reprogramacion_cita", "Cambio de horario · Correo", "Tu cita cambió de horario",
    "Hola [nombre del cliente], tu cita en [nombre de la clínica] cambió. Antes: [fecha anterior] a las [hora anterior]. Ahora: [fecha de la cita] a las [hora de la cita] con [profesional]."),
  emailTemplate("cancelacion_cita", "Cancelación de cita · Correo", "Tu cita fue cancelada",
    "Hola [nombre del cliente], te confirmamos que tu cita del [fecha de la cita] a las [hora de la cita] con [profesional] en [nombre de la clínica] fue cancelada."),
  emailTemplate("recuperacion_contrasena", "Recuperación de contraseña · Correo", "Restablecer tu contraseña de ClinicApp",
    "Hola, [nombre del usuario]:\n\nPara elegir una contraseña nueva, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no lo pediste, ignora este correo.", false),
  emailTemplate("invitacion", "Invitación · Correo", "Tu acceso a ClinicApp",
    "Hola, [nombre del usuario]:\n\nTe dieron acceso a ClinicApp en [nombre de la clínica]. Para elegir tu contraseña, abre este enlace (vale [vigencia]):\n[enlace]\n\nSi no esperabas este correo, ignóralo.", false),
]

const whatsAppTemplate = (type: MessageTemplateType, name: string, templateName: string, body: string, tokens: string[]): Omit<MessageTemplate, "updatedAt"> => ({
  id: `demo-${type}-whatsapp`, type, channel: "whatsapp", name, subject: null, body, editable: true, active: false,
  variables: tokens.map((token, index) => ({ position: index + 1, token })),
  provider: { templateName, language: "es", status: "sin_configurar", statusReason: null, syncedAt: null },
})

/** MSG-03: las 4 de WhatsApp, con el texto sugerido para registrar en Meta. Inactivas y sin configurar. */
export const defaultWhatsAppTemplates = [
  whatsAppTemplate("confirmacion_cita", "Confirmación de cita · WhatsApp", "clinicapp_confirmacion_cita",
    "Hola {{1}}, tu cita en {{2}} quedó agendada para el {{3}} a las {{4}} con {{5}}. Si necesitas reprogramar, contáctanos con anticipación.",
    ["[nombre del cliente]", "[nombre de la clínica]", "[fecha de la cita]", "[hora de la cita]", "[profesional]"]),
  whatsAppTemplate("recordatorio_cita", "Recordatorio de cita · WhatsApp", "clinicapp_recordatorio_cita",
    "Hola {{1}}, te recordamos tu cita en {{2}} el {{3}} a las {{4}} con {{5}}. ¡Te esperamos!",
    ["[nombre del cliente]", "[nombre de la clínica]", "[fecha de la cita]", "[hora de la cita]", "[profesional]"]),
  whatsAppTemplate("reprogramacion_cita", "Cambio de horario · WhatsApp", "clinicapp_reprogramacion_cita",
    "Hola {{1}}, tu cita en {{2}} cambió. Antes: {{3}} a las {{4}}. Ahora: {{5}} a las {{6}} con {{7}}.",
    ["[nombre del cliente]", "[nombre de la clínica]", "[fecha anterior]", "[hora anterior]", "[fecha de la cita]", "[hora de la cita]", "[profesional]"]),
  whatsAppTemplate("cancelacion_cita", "Cancelación de cita · WhatsApp", "clinicapp_cancelacion_cita",
    "Hola {{1}}, te confirmamos que tu cita del {{2}} a las {{3}} con {{4}} en {{5}} fue cancelada.",
    ["[nombre del cliente]", "[fecha de la cita]", "[hora de la cita]", "[profesional]", "[nombre de la clínica]"]),
]
