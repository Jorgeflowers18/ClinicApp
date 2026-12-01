# MSG-00 — Servicio de mensajería: arquitectura, endpoints y orden

- **Responsable:** Jorge Flores
- **Estado:** ✅ aprobado el 2026-11-30 (ajustado, § 8). MSG-01 implementado el 2026-11-30, y MSG-02 y MSG-03 el 2026-12-01. Falta la cuenta de Meta de la clínica (§ 6).
- **Alcance:** solo ClinicApp. Un único servicio envía **todos** los mensajes de la aplicación:
  - a los pacientes: confirmación, recordatorio, cambio de horario y cancelación de citas, por **WhatsApp** y **correo**;
  - al personal: recuperación de contraseña e invitación, **solo por correo** (por ahora).
- **Planes:**

| Plan | Qué hace | Depende de |
|---|---|---|
| [MSG-01](./MSG-01-cola-y-correo.md) ✅ | Módulo `Messaging`: catálogo de canales, cola única, despachador, canal de correo (SMTP), aviso de cambio de horario. La recuperación de contraseña y la invitación salen por la cola. | Nada. Se puede hacer ya. |
| [MSG-02](./MSG-02-plantillas.md) ✅ | Todas las plantillas en la base, por tipo de mensaje y canal, con las variables que usa cada una. | MSG-01 |
| [MSG-03](./MSG-03-whatsapp.md) ✅ | Canal de WhatsApp (API Cloud de Meta): envío con plantillas aprobadas, webhook de estados (entregado, leído, fallido), teléfonos en formato internacional y tabla de contingencia (WhatsApp → correo). | MSG-02, y la cuenta de Meta de la clínica (§ 6) |

Al terminar los tres, su contenido pasa a [`estructura-base.md`](../estructura-base.md) y [`endpoints-api.md`](../endpoints-api.md) y la carpeta se borra (un commit por plan, como los ADM).

## 1. Decisiones de arquitectura

| # | Decisión | Propuesta |
|---|---|---|
| A1 | ¿Microservicio o módulo? | **Módulo `Messaging` dentro de la API**, con una frontera estricta: el resto de la aplicación solo conoce `IMessagingService`. Ningún módulo sabe qué canal ni qué proveedor se usa. Motivos: un solo VPS de 1–2 GB, volumen de cientos de mensajes al día, y el mensaje se guarda **en la misma transacción** que la cita (hoy ya es así y no se pierde). |
| A2 | Preparado para separarse | El despachador se puede apagar en la API (`Messaging:RunDispatcher`) y correr en otro contenedor con la misma imagen, contra la misma base. Toma los mensajes con `FOR UPDATE SKIP LOCKED`, así dos procesos nunca envían el mismo. |
| A3 | Una sola cola | `notification_logs` se convierte en `outbound_messages` (conserva sus datos) y guarda también los correos del personal. Un solo despachador, un solo historial y una sola política de reintentos. |
| A4 | Canales intercambiables | Cada canal implementa `IMessageChannel`, con un proveedor real (`smtp`, `cloud`) y uno de desarrollo (`log`). Cada canal se activa por separado en la configuración. |
| A5 | SMS | **Se deja de usar.** El celular se atiende por WhatsApp. `sms` queda en el catálogo de canales marcado "solo historial" (en producción no hay filas: hoy no se registra nada sin proveedor). |
| A6 | Ruta propia | **Todo lo que es del servicio vive bajo `/api/messaging/`**: historial, plantillas, estado, prueba y webhook. `/api/notifications` desaparece. Lo que queda fuera de esa ruta (`/api/auth/*`, `/api/users/*`, `/api/alerts`) es de los módulos que **usan** el servicio y no se migra. Así: · si se separa, nginx manda `/api/messaging/` al contenedor nuevo con un solo `location` · la URL del webhook registrada en Meta no cambia · en el código, `Modules/Messaging/` y la ruta coinciden. |
| A7 | Todo queda guardado | El **contenido completo** de cada mensaje se guarda siempre, con su error si falló, para poder revisar cualquier problema. Vale también para los correos de contraseña: el enlace queda en la base. El riesgo es acotado (un solo uso, 60 min o 72 h), y **ningún endpoint ni pantalla** muestra los correos del personal. |
| A8 | Catálogos en la base, sin CRUD | Canales (`message_channels`), variables (`message_variables`) y reglas de contingencia (`message_contingency_rules`) son tablas que **llena la migración**. No hay endpoints para crearlas ni editarlas; cambian con una migración. Las plantillas se ven todas en el front, aunque no se usen. |

## 2. Cómo está construido

```text
 Agenda (AppointmentsController)        Auth (password-recovery, users)
        │ IAppointmentEvents                   │
        ▼                                      ▼
 AppointmentMessages ──────────► IMessagingService.EnqueueAsync(MessageRequest)
                                    │  · elige el canal (MessagingService + reglas de contingencia)
                                    │  · arma el texto (TemplateRenderer + message_templates + message_variables)
                                    │  · guarda la fila "pendiente" en outbound_messages
                                    │    (en la transacción de quien llama)
                                    │  · al guardar, despierta al despachador (no espera 10 s)
                                    ▼
                           ┌────────────────────┐
                           │  outbound_messages │  ← historial y cola a la vez (contenido completo)
                           └─────────┬──────────┘
                                     │ MessageDispatcher (BackgroundService, cada 10 s o al despertar)
                                     │ · crea los recordatorios que tocan
                                     │ · toma las pendientes (FOR UPDATE SKIP LOCKED)
                                     │ · reintenta con espera: 1 y 5 min (3 intentos)
                                     │ · si falla del todo, aplica la regla de contingencia
                         ┌───────────┴────────────┐
                         ▼                        ▼
               EmailChannel (SMTP)       WhatsAppChannel (Graph API)
                         │                        │
                         ▼                        ▼
               servidor SMTP del          graph.facebook.com
               proveedor de correo                │
                                                  │ estados: enviado, entregado, leído, fallido
                                                  ▼
                              POST /api/messaging/webhooks/whatsapp
                              (WhatsAppWebhookHandler: valida la firma, actualiza la fila y,
                               si falló, aplica la regla de contingencia → copia por correo)
```

### Piezas (carpeta `back/src/ClinicApp.Api/Modules/Messaging/`)

| Pieza | Responsabilidad |
|---|---|
| `IMessagingService` / `MessagingService` | Única entrada del resto de la app. `EnqueueAsync(MessageRequest)` elige el canal, arma el texto y agrega la fila al `DbContext` de quien llama (no guarda: guarda quien llama, junto con su cambio). `RecentFailuresAsync` y `TemplateProblemsAsync` son para las alertas. |
| `MessageRequest` | Qué se quiere enviar, sin canal: tipo, destinatario (paciente o usuario) y los datos para las variables. |
| `MessagingService` (elección del canal) | Decide el canal. Para los pacientes, WhatsApp si el canal está activo; si no se puede, aplica las reglas de contingencia (MSG-03). Al personal, siempre correo. |
| `ContingencyRules` | Lee `message_contingency_rules` y dice a qué canal pasar y por qué (MSG-03). |
| `TemplateRenderer` | Reemplaza las variables con el catálogo `message_variables` (ya existe; se mueve aquí y se amplía en MSG-02). |
| `MessageDispatcher` | Tarea en segundo plano: recordatorios, envío, reintentos, contingencia y mensajes vencidos. `RunOnceAsync` lo llaman las pruebas. |
| `IMessageChannel` | `Channel` (`email`, `whatsapp`) y `SendAsync(OutboundMessage) → ChannelResult` (id del proveedor). Una excepción `ChannelException` dice si **se reintenta** o es **definitiva**, con su código. |
| `EmailChannel` (`smtp`) | MailKit contra el SMTP del proveedor elegido (Brevo, Amazon SES, Google Workspace, Zoho…): no ata a ninguno. |
| `WhatsAppChannel` (`cloud`) | `HttpClient` contra la API Cloud de Meta. |
| `LogEmailChannel` / `LogWhatsAppChannel` (`log`) | Desarrollo y pruebas: escriben en el log. |
| `WhatsAppWebhookHandler` | Verifica la suscripción, valida la firma y aplica los estados. |
| `PhoneNumbers` | Convierte el teléfono a formato internacional (E.164) y dice si es un celular. |
| `MessagingSettings` | Configuración (`Messaging:*`), § 5. |
| `MessagesController`, `MessagingStatusController`, `MessageTemplatesController`, `WhatsAppWebhookController` | Endpoints del servicio, todos bajo `/api/messaging/` (§ 3). `MessagesController` es el historial que hoy está en `NotificationsController`. |

El módulo `Notifications` se queda solo con el centro de alertas (`AlertsController`), que **usa** el servicio por `IMessagingService` y no lee sus tablas.

### Tablas del servicio

| Tabla | Qué guarda | CRUD | Plan |
|---|---|---|---|
| `message_channels` | Catálogo de canales: `email`, `whatsapp` y `sms` (solo historial). La referencian las otras tablas. | No (migración) | 01 |
| `outbound_messages` | Cada mensaje: destinatario, canal, tipo, **contenido completo**, estado, intentos, error, id del proveedor. Es la cola y el historial. | No (lo escribe el servicio) | 01, 02, 03 |
| `message_templates` | **Todas** las plantillas: una por tipo de mensaje y canal, con el canal en una columna que referencia a `message_channels`. Las del personal son de solo lectura. | Solo se editan las de pacientes | 02, 03 |
| `message_variables` | Catálogo de variables: cuál es, de dónde sale el valor, ejemplo y qué poner si falta. | No (migración) | 02 |
| `message_template_variables` | Qué variables usa cada plantilla y en qué posición (en WhatsApp, la posición es el `{{n}}`). | Se recalcula al guardar la plantilla | 02 |
| `message_contingency_rules` | Si falla un canal, a cuál pasar y en qué casos (WhatsApp → correo). | No (migración) | 03 |

### Tipos de mensaje

| Tipo | A quién | Cuándo |
|---|---|---|
| `confirmacion_cita` | Paciente | Al agendar la cita. |
| `recordatorio_cita` | Paciente | 24 h antes. **No** se envía si la cita se agendó (o se reprogramó) cuando faltaban menos de 24 h: basta con la confirmación (o el aviso de cambio). |
| `reprogramacion_cita` | Paciente | 🆕 Al cambiar la fecha, la hora o el profesional de la cita. Lleva la fecha y hora anteriores y las nuevas. |
| `cancelacion_cita` | Paciente | Al cancelar. Solo confirma que se canceló (sin "te esperamos"). |
| `recuperacion_contrasena` | Personal | Al pedir "Recuperar contraseña". |
| `invitacion` | Personal | Al crear una cuenta o pedir un enlace nuevo, si el admin marca "Enviar por correo". |

### Estados de un mensaje

```text
pendiente ──envío aceptado──► enviada ──► entregada ──► leida     (los dos últimos solo en WhatsApp, por el webhook)
    │                            │
    │ 3 intentos fallidos         │ el webhook avisa "failed"
    │ o error definitivo          ▼
    └──────────────────────► fallida ──(regla de contingencia)──► copia nueva por correo
```

Los estados solo avanzan: si el webhook manda "entregado" después de "leído" (Meta no garantiza el orden), se ignora.

Un mensaje `pendiente` que ya no corresponde (la cita se canceló o se volvió a reprogramar) pasa a `descartada`, con su contenido y el motivo. **Ninguna fila se borra** (A7).

## 3. Endpoints (los que expone ClinicApp)

🆕 nuevo · 🔀 cambia de ruta · 🔧 cambia · ❌ se elimina

**Del servicio (bajo `/api/messaging/`, A6):**

| Método y ruta | Acceso | Qué hace | Plan |
|---|---|---|---|
| `GET /api/messaging/messages` | `mensajeria` (y cualquier sesión con `?appointmentId=`) | 🔀 Antes `GET /api/notifications`, mismos parámetros y respuesta. Historial de los mensajes **a pacientes**, con su contenido. `type` acepta `reprogramacion_cita`; `channel` acepta `whatsapp` y `status` acepta `entregada` y `leida` (MSG-03). | 01, 03 |
| `GET /api/messaging/messages/summary` | `mensajeria` | 🔀 Antes `GET /api/notifications/summary`. Más `delivered`, `read` y por canal (MSG-03). | 01, 03 |
| `POST /api/messaging/messages/{id}/retry` | `mensajeria` | 🆕 Vuelve a encolar un mensaje `fallida` (reinicia los intentos). `409` si no está fallido, si es un recordatorio de una cita que ya pasó o si la cita está cancelada. | 01 |
| `GET /api/messaging/status` | `mensajeria` | 🆕 Estado de cada canal: configurado o no, remitente o número, último envío, último error y último evento del webhook. Para saber si "no llegan los mensajes" sin entrar al servidor. | 01, 03 |
| `POST /api/messaging/test` | `administracion` | 🆕 `{ channel, to }` → envía **en ese momento** un mensaje de prueba fijo (no usa la cola ni sale en el historial). `200` o `502` con el error del proveedor. Límite: 5 por minuto. | 01, 03 |
| `GET /api/messaging/templates` | `mensajeria` | 🆕 **Todas** las plantillas (también las del personal y las inactivas), cada una con sus variables en orden, más el catálogo de variables y el de canales. | 02, 03 |
| `PUT /api/messaging/templates/{id}` | `mensajeria` | 🆕 Correo: `{ subject, body, active }`. WhatsApp: `{ templateName, language, variables, active }`. `409` en las de solo lectura (las del personal). | 02, 03 |
| `POST /api/messaging/templates/whatsapp/sync` | `administracion` | 🆕 Trae de Meta el texto y el estado de aprobación de las plantillas de WhatsApp. | 03 |
| `GET /api/messaging/webhooks/whatsapp` | Público (token de verificación) | 🆕 Meta verifica la URL al suscribirla: responde `hub.challenge`. | 03 |
| `POST /api/messaging/webhooks/whatsapp` | Público (firma `X-Hub-Signature-256`) | 🆕 Estados de los mensajes. `401` si la firma no vale; `200` en todo lo demás, para que Meta no reintente. | 03 |

No hay endpoints para los canales, las variables ni las reglas de contingencia (A8): los canales y las variables se leen dentro de `GET /api/messaging/templates`.

**Los que desaparecen:**

| Método y ruta | Qué pasa | Plan |
|---|---|---|
| `GET /api/notifications` y `GET /api/notifications/summary` | ❌ Pasan a `/api/messaging/messages` y `/api/messaging/messages/summary`. Sin alias: el front cambia en el mismo commit. | 01 |
| `GET /api/notifications/template` y `PUT /api/notifications/template` | ❌ Los reemplazan `/api/messaging/templates` (eliminados en MSG-02). | 02 |

**De los módulos que usan el servicio (fuera de `/api/messaging/`, no se migran):**

| Método y ruta | Acceso | Qué cambia | Plan |
|---|---|---|---|
| `POST /api/auth/password-recovery` | Público | 🔧 Mismo contrato. El correo sale por la cola. | 01 |
| `POST /api/users` y `POST /api/users/{id}/password-link` | `accesos` | 🔧 `sendEmail` opcional: además de devolver el enlace, lo envía por correo. Devuelve `emailQueued`. | 01 |
| `PUT /api/appointments/{id}` | Sin cambios de acceso | 🔧 Si cambia la fecha, la hora o el profesional, encola el aviso de cambio de horario. | 01 |
| `GET /api/alerts` | Con sesión | 🔧 Envíos fallidos (sin cambio visible) y plantillas de WhatsApp rechazadas (MSG-03). | 01, 03 |

### Lo que falta para separarlo de verdad

La ruta propia deja claro **qué** se migra. Para que la migración sea solo mover código, el servicio tampoco debe depender por dentro del resto de la app:
- **Hecho desde el inicio:** · nadie fuera de `Messaging` lee ni escribe sus tablas; las alertas usan `IMessagingService` · el despachador es separable (A2).
- **Queda acoplado hoy** (se resuelve el día que se separe, no antes):
  - el historial busca por nombre o cédula del paciente con un join a `patients`;
  - al encolar, el servicio lee el paciente, el profesional y la clínica para armar el texto.

  Al separarlo, quien encola mandaría esos datos ya resueltos en `MessageRequest`, y el historial guardaría el nombre y la cédula del paciente en la fila.

## 4. Endpoints externos que usa el servicio

| Servicio | Endpoint | Para qué | Plan |
|---|---|---|---|
| Proveedor de correo | SMTP `host:587` con STARTTLS, usuario y contraseña | Enviar los correos. | 01 |
| Meta (API Cloud de WhatsApp) | `POST https://graph.facebook.com/{versión}/{phone-number-id}/messages` | Enviar un mensaje de plantilla. Responde el id `wamid…`. | 03 |
| Meta | `GET https://graph.facebook.com/{versión}/{waba-id}/message_templates?name=…` | Leer el texto, las variables y el estado de aprobación de las plantillas. | 03 |
| Meta | `GET https://graph.facebook.com/{versión}/{phone-number-id}?fields=display_phone_number,verified_name,quality_rating` | El número y su calidad, para `GET /api/messaging/status`. | 03 |
| Meta → ClinicApp | Webhook a `https://<dominio>/api/messaging/webhooks/whatsapp`, campo `messages` | Meta avisa los estados. Se configura una vez en el panel de la app de Meta. | 03 |

La versión de la Graph API va en la configuración (`Messaging:WhatsApp:ApiVersion`), no en el código: se fija la vigente al implementar.

## 5. Configuración

En `appsettings.json` (no secreto):

```json
"Messaging": {
  "RunDispatcher": true,
  "ReminderHoursBefore": 24,
  "DispatchIntervalSeconds": 10,
  "RetryDelaysMinutes": [1, 5],
  "Email":    { "Provider": "", "Host": "", "Port": 587, "FromAddress": "", "FromName": "" },  // en el servidor: EMAIL_PROVIDER, SMTP_HOST, SMTP_PORT, EMAIL_FROM_*
  "WhatsApp": { "Provider": "", "ApiVersion": "", "PhoneNumberId": "", "BusinessAccountId": "", "Language": "es" }
}
```

En el `.env` del servidor (secreto, nunca en el repositorio), pasados por `docker-compose.yml`:

| Variable | Va a |
|---|---|
| `SMTP_USERNAME`, `SMTP_PASSWORD` | `Messaging__Email__Username`, `Messaging__Email__Password` |
| `WHATSAPP_ACCESS_TOKEN` | `Messaging__WhatsApp__AccessToken` (token permanente de un usuario del sistema de Meta) |
| `WHATSAPP_APP_SECRET` | `Messaging__WhatsApp__AppSecret` (valida la firma del webhook) |
| `WHATSAPP_VERIFY_TOKEN` | `Messaging__WhatsApp__VerifyToken` (lo inventamos; se pega también en Meta) |

- `Provider` vacío = canal apagado. Con los dos apagados pasa lo de hoy: no se registran mensajes a pacientes, para no mostrar "cliente notificado" cuando nadie envió nada.
- `Notifications:*` desaparece; sus valores pasan a `Messaging:*`.
- Al arrancar, si un canal está activo y le falta un dato obligatorio, la API no arranca y dice cuál falta (mismo criterio que `Auth:SigningKey`).

## 6. Lo que tiene que conseguir la clínica

**Para MSG-01 (correo):**
- Un proveedor de correo con SMTP y el remitente (por ejemplo `no-responder@<dominio de la clínica>`).
- Acceso al DNS del dominio para los registros SPF, DKIM y DMARC; sin ellos los correos caen en spam.

**Para MSG-03 (WhatsApp):**
- Cuenta de Meta Business **verificada** a nombre de la clínica.
- Un número de teléfono dedicado a la API, con el nombre visible aprobado por Meta.
- Un método de pago en Meta: cada mensaje de plantilla entregado se cobra, con tarifa por país y categoría (los de citas son de "utilidad"). Hay que revisar la tarifa de Ecuador en la tabla oficial de Meta.
- Aprobación de las cuatro plantillas (confirmación, recordatorio, cambio de horario y cancelación); suele tardar de minutos a horas.
- Revisar con su asesor legal el texto de consentimiento del paciente (Meta exige que el paciente haya aceptado recibir mensajes; la ley de protección de datos de Ecuador también aplica). Ver MSG-03, W6.

## 7. Fuera de alcance (va al backlog al cerrar los planes)

- CRUD de canales, variables y reglas de contingencia (A8).
- Respuestas del paciente por WhatsApp (por ejemplo, botones "Confirmar" o "Reprogramar" que cambian la cita solos). El webhook ya las recibiría; hoy se ignoran.
- Rebotes de correo (correo inexistente): con SMTP solo se sabe que el servidor lo aceptó.
- Crear o editar plantillas de WhatsApp desde la app (se crean en el panel de Meta).
- Avisar a los admins de una solicitud de acceso nueva (ya está en el backlog; con MSG-01 basta con un tipo nuevo).
- Cuánto tiempo se guarda el historial de mensajes (protección de datos): hoy se guarda todo, sin plazo.
- SMS y cualquier canal nuevo.
- Varias clínicas con su propio número y remitente (va con [`plan-multiclinica.md`](../plan-multiclinica.md)).

## 8. Revisión del 2026-11-30

Decisiones del usuario sobre la primera versión:

1. **Canal en las plantillas:** columna `channel`, que referencia al catálogo `message_channels` (A8).
2. **Cancelación:** el texto solo confirma que se canceló la cita.
3. **Cita agendada a menos de 24 h:** solo la confirmación, sin recordatorio.
4. **Cambio de horario:** tipo nuevo `reprogramacion_cita`, con su plantilla. Se dispara al cambiar la fecha, la hora o el profesional (el consultorio no).
5. **Contenido:** se guarda siempre completo, también el de los correos de contraseña (A7). Esos correos solo quedan en la base: no los muestra ningún endpoint. Por la misma regla, los pendientes que ya no corresponden pasan a `descartada` en vez de borrarse (hoy cancelar una cita borra la confirmación pendiente).
6. **Plantillas:** todas en la base con sus variables (`message_variables`, `message_template_variables`), visibles en el front aunque no se usen. Las del personal (recuperación e invitación) son de solo lectura.
7. **Contingencia:** tabla `message_contingency_rules`, sin CRUD. WhatsApp → correo cuando: falla el envío, el paciente no tiene un celular válido o la plantilla de WhatsApp no está disponible.
8. **Ruta propia:** todo el servicio bajo `/api/messaging/` (A6).
