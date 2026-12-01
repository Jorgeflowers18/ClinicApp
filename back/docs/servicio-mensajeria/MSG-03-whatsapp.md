# MSG-03 — Canal de WhatsApp (API Cloud de Meta) y contingencia por correo

- **Responsable:** Jorge Flores
- **Orden:** 3 de [`MSG-00-indice.md`](./MSG-00-indice.md).
- **Estado:** ✅ aprobado el 2026-11-30 e implementado el 2026-12-01 (back y front), con los cambios de § 8. Falta la cuenta de Meta de la clínica para la prueba real.
- **Depende de:**
  - [MSG-02](./MSG-02-plantillas.md);
  - la cuenta de Meta de la clínica (MSG-00 § 6), pero **solo para la prueba real**. Todo se implementa y se prueba con el canal `log` y un cliente HTTP falso.
- **Sección del front:** Mensajería (historial, plantillas y estado del servicio) y Pacientes (`patients/components/patient-form.tsx`).

## 1. Qué se resuelve

El 92 % de los pacientes tiene celular y solo el 4 % tiene correo: sin WhatsApp casi nadie recibe los avisos de citas.

WhatsApp impone reglas que el resto del sistema no tiene:
- **Fuera de la ventana de 24 h** desde que el paciente escribió, solo se pueden enviar **plantillas aprobadas por Meta**. Los avisos de citas siempre caen fuera de esa ventana.
- El texto fijo de la plantilla lo aprueba Meta. La app solo manda los valores de las variables (`{{1}}`, `{{2}}`…), en orden.
- **Cada mensaje entregado se cobra**, con una tarifa por país y categoría ("utilidad" para los avisos de citas).
- Meta informa después, por un **webhook**, si el mensaje se entregó, se leyó o falló.

Cuando WhatsApp no puede entregar el aviso, el mensaje tiene que salir por correo. Eso lo decide la tabla de contingencia (W7).

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| W1 | Proveedor | La **API Cloud de Meta**, directa, sin intermediario (Twilio, 360dialog…): no tiene recargo ni otra cuenta que mantener. `Messaging:WhatsApp:Provider`: `""` (apagado), `log` o `cloud`. |
| W2 | Plantillas | Las 4 de citas existen en `message_templates` con canal `whatsapp` (§ 3.3), y se ven en el front aunque no estén aprobadas ni activas (MSG-02, P2). La clínica las crea **en el panel de Meta** (categoría "Utilidad", idioma `es`), con el texto que sugiere la app. En la app se guarda el nombre de cada una en Meta, y en `message_template_variables` qué variable va en cada `{{n}}`. Solo se envían las **aprobadas y activas**. |
| W3 | Sincronizar | Con el botón (`POST /messaging/templates/whatsapp/sync`) y sola una vez al día en el despachador. Trae el texto aprobado y el estado. Si el número de `{{n}}` del texto de Meta no coincide con las variables guardadas, la plantilla queda `no_coincide` y no se usa. |
| W4 | Teléfonos | `PhoneNumbers.ToWhatsApp(phone)`, sin cambiar los datos del paciente: · `09XXXXXXXX` → `+5939XXXXXXXX` · `9XXXXXXXX` → `+5939XXXXXXXX` · `+593 9…` / `593 9…` → `+5939XXXXXXXX` · `+<país>…` de otro país, con 8 a 15 dígitos → se usa tal cual · fijos (`02…` a `07…`) y todo lo demás → **no es celular**. |
| W5 | Errores al enviar | **Se reintentan** (MSG-01, C6): sin conexión, tiempo agotado, HTTP 5xx, HTTP 429 y los códigos de límite de envío de Meta. También se reintenta un token inválido o vencido, para que alcance a corregirse sin perder el mensaje, y `GET /messaging/status` lo muestra. **Son definitivos:** el resto de los 4xx (plantilla inexistente o con otras variables, número sin WhatsApp, número inválido…). `error_code` guarda el código de Meta. |
| W6 | Consentimiento | Se envía solo a pacientes con `notificationsEnabled`. El formulario del paciente muestra junto a la casilla: *"Acepta recibir confirmaciones y recordatorios de sus citas por WhatsApp o correo."* Columna nueva `notifications_consent_at`: la fecha en que se marcó la casilla. Los pacientes que ya existen quedan sin fecha y se les envía igual. **La clínica debe confirmar** que su ficha de registro ya incluye ese consentimiento. |
| W7 | Contingencia | Tabla `message_contingency_rules`, **sin CRUD** (la llena la migración, MSG-00 A8). Cada regla dice: canal principal, canal de respaldo, en qué caso se aplica y para qué tipo de mensaje (null = todos). La migración crea tres reglas **WhatsApp → correo**, para todos los tipos de citas: · `fallo_envio`: WhatsApp falló del todo (error definitivo, 3 intentos agotados o "failed" en el webhook) · `sin_destinatario`: el paciente no tiene un celular válido (W4) · `plantilla_no_disponible`: la plantilla de WhatsApp de ese tipo está inactiva, sin aprobar, rechazada, pausada o `no_coincide`. El correo sale solo si el paciente tiene correo y la plantilla de correo de ese tipo está activa. Si no, el mensaje queda `fallida` (o no se crea, en los dos últimos casos), y el motivo queda en el historial. |
| W8 | Cómo queda registrada | En `fallo_envio`, el mensaje de WhatsApp queda `fallida` con su contenido y su error, y se crea **otra fila** por correo, con `fallback_of_id` (el WhatsApp fallido) y `contingency_rule_id`. En `sin_destinatario` y `plantilla_no_disponible` no se intenta WhatsApp: se crea directamente la fila de correo con `contingency_rule_id`. Así el historial muestra siempre por qué un mensaje salió por correo. |
| W9 | WhatsApp apagado | Si `Messaging:WhatsApp:Provider` está vacío, el correo es el canal principal (como en MSG-01) y no se aplica ninguna regla. |
| W10 | Estados | Se agregan `entregada` y `leida` (`delivered_at`, `read_at`), que solo avanzan: `enviada` → `entregada` → `leida`. Un "failed" del webhook pasa a `fallida` aunque estuviera `enviada`, y dispara `fallo_envio`. |
| W11 | Webhook | `GET` verifica la suscripción (`hub.mode=subscribe` y `hub.verify_token` = `VerifyToken` → devuelve `hub.challenge`; si no, `403`). `POST`: · valida `X-Hub-Signature-256` (HMAC-SHA256 del cuerpo exacto con `AppSecret`, comparación en tiempo constante); firma inválida → `401` · aplica los `statuses` por `provider_message_id` · ignora los ids desconocidos y los mensajes entrantes del paciente · responde `200` aunque no haya aplicado nada, para que Meta no reintente · cuerpo máximo 1 MB. El payload no se guarda; lo que importa (estado, código y error) queda en la fila del mensaje. |
| W12 | Respuestas del paciente | Fuera de alcance (MSG-00 § 7). Solo se cuentan en el log, sin su contenido. |
| W13 | Costos | `GET /messaging/messages/summary` acepta `dateFrom` y `dateTo` y devuelve los conteos por canal, para comparar con la factura de Meta. |
| W14 | Prueba | `POST /messaging/test` con `channel: "whatsapp"` envía la plantilla de recordatorio aprobada, con valores de ejemplo, al número indicado. `409` si no hay una plantilla aprobada. |
| W15 | Alertas | `GET /api/alerts` (módulo `mensajeria`) agrega "Plantilla de WhatsApp rechazada o pausada" cuando la sincronización encuentra una en ese estado (`IMessagingService.TemplateProblemsAsync`). Los envíos fallidos ya salen. |

## 3. Modelo de datos

### 3.1 `message_contingency_rules` (nueva, sin CRUD)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `Id` | `id` | `uuid` | PK (v7) |
| `PrimaryChannel` | `primary_channel` | `varchar(10)` | FK `message_channels.code` (restrict). |
| `FallbackChannel` | `fallback_channel` | `varchar(10)` | FK `message_channels.code` (restrict). Check: distinto del principal. |
| `Trigger` | `trigger` | `varchar(25)` | Check: `fallo_envio`, `sin_destinatario`, `plantilla_no_disponible`. |
| `MessageType` | `message_type` | `varchar(25)` null | Null = todos los tipos de citas. Mismo check de tipos que `outbound_messages`. |
| `Description` | `description` | `varchar(200)` | Para leerla en la base: "Si WhatsApp no entrega el mensaje, se envía por correo". |
| `Active` | `active` | `bool` | Default `true`. |
| `CreatedAt` | `created_at` | `timestamptz` | |

Índice único `(primary_channel, trigger, message_type)` con `NULLS NOT DISTINCT`: una sola regla por caso.

**Filas iniciales:**

| Principal | Respaldo | Caso | Tipo |
|---|---|---|---|
| `whatsapp` | `email` | `fallo_envio` | todos |
| `whatsapp` | `email` | `sin_destinatario` | todos |
| `whatsapp` | `email` | `plantilla_no_disponible` | todos |

### 3.2 `outbound_messages` (cambios)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `Status` | `status` | `varchar(10)` | 🔧 El check agrega `entregada` y `leida`. |
| `Parameters` | `parameters` | `jsonb` null | 🆕 Los valores de `{{1}}…{{n}}`, en orden (solo WhatsApp). `message` guarda el texto completo, como en todos los canales. |
| `ProviderTemplateName` | `provider_template_name` | `varchar(100)` null | 🆕 Nombre de la plantilla en Meta al momento del envío (solo WhatsApp). |
| `DeliveredAt` | `delivered_at` | `timestamptz` null | 🆕 W10 |
| `ReadAt` | `read_at` | `timestamptz` null | 🆕 W10 |
| `FallbackOfId` | `fallback_of_id` | `uuid` null | 🆕 FK a `outbound_messages` (restrict): la copia por correo apunta al WhatsApp fallido (W8). |
| `ContingencyRuleId` | `contingency_rule_id` | `uuid` null | 🆕 FK `message_contingency_rules` (restrict): la regla que mandó este mensaje por correo (W8). |

### 3.3 `message_templates` (cambios y filas nuevas)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `ProviderTemplateName` | `provider_template_name` | `varchar(100)` null | 🆕 Nombre en Meta (minúsculas, números y `_`). Solo WhatsApp. |
| `ProviderLanguage` | `provider_language` | `varchar(10)` null | 🆕 Default `es`. |
| `ProviderStatus` | `provider_status` | `varchar(15)` null | 🆕 Check: `sin_configurar`, `pendiente`, `aprobada`, `rechazada`, `pausada`, `desactivada`, `no_coincide` (W3). |
| `ProviderStatusReason` | `provider_status_reason` | `varchar(300)` null | 🆕 Motivo del rechazo, o qué no coincide. |
| `ProviderSyncedAt` | `provider_synced_at` | `timestamptz` null | 🆕 |

Check nuevo: una plantilla de WhatsApp solo puede estar `active` si `provider_status = 'aprobada'`.

Con canal `whatsapp`, `body` es el texto aprobado por Meta, con `{{n}}`, y lo llena la sincronización; antes de sincronizar, es el texto sugerido. Sus variables van en `message_template_variables`, con `position` = `n`.

**Filas nuevas** (editables, inactivas, `sin_configurar`):

| Tipo | Nombre sugerido en Meta | Texto sugerido para registrar en Meta | `{{1}}…{{n}}` |
|---|---|---|---|
| Confirmación | `clinicapp_confirmacion_cita` | Hola {{1}}, tu cita en {{2}} quedó agendada para el {{3}} a las {{4}} con {{5}}. Si necesitas reprogramar, contáctanos con anticipación. | cliente, clínica, fecha, hora, profesional |
| Recordatorio | `clinicapp_recordatorio_cita` | Hola {{1}}, te recordamos tu cita en {{2}} el {{3}} a las {{4}} con {{5}}. ¡Te esperamos! | cliente, clínica, fecha, hora, profesional |
| Cambio de horario | `clinicapp_reprogramacion_cita` | Hola {{1}}, tu cita en {{2}} cambió. Antes: {{3}} a las {{4}}. Ahora: {{5}} a las {{6}} con {{7}}. | cliente, clínica, fecha anterior, hora anterior, fecha, hora, profesional |
| Cancelación | `clinicapp_cancelacion_cita` | Hola {{1}}, te confirmamos que tu cita del {{2}} a las {{3}} con {{4}} en {{5}} fue cancelada. | cliente, fecha, hora, profesional, clínica |

### 3.4 `patients` (cambio)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `NotificationsConsentAt` | `notifications_consent_at` | `timestamptz` null | 🆕 Se llena al pasar `notificationsEnabled` a `true` desde la API; se borra al pasarlo a `false` (W6). |

**Migración `CanalWhatsApp`:**
- crea `message_contingency_rules` con sus 3 reglas;
- agrega las columnas de § 3.2, 3.3 y 3.4, y los checks;
- crea las 4 plantillas de WhatsApp con sus variables.

## 4. Endpoints

### 4.1 Propios

| Método y ruta | Acceso | Qué hace |
|---|---|---|
| `GET /api/messaging/webhooks/whatsapp` | Público | 🆕 Verificación de Meta (W11). |
| `POST /api/messaging/webhooks/whatsapp` | Público, firma | 🆕 Estados (W10, W11) y contingencia `fallo_envio` (W7). Sin límite de intentos por IP (Meta envía en ráfagas); la firma es la protección. |
| `GET /api/messaging/templates` | `mensajeria` | 🔧 Incluye las 4 de WhatsApp, con `provider: { templateName, language, status, statusReason, syncedAt }`. |
| `PUT /api/messaging/templates/{id}` | `mensajeria` | 🔧 WhatsApp: `{ templateName, language, variables: ["[nombre del cliente]", …], active }`. `400` si el nombre no tiene el formato de Meta, si una variable no existe o no se permite en ese tipo. `409` al activar una plantilla que no está `aprobada`. |
| `POST /api/messaging/templates/whatsapp/sync` | `administracion` | 🆕 Consulta a Meta las 4 plantillas → la lista actualizada. `409` si WhatsApp no está configurado; `502` si Meta no responde. |
| `GET /api/messaging/status` | `mensajeria` | 🔧 `whatsapp: { enabled, provider, displayPhoneNumber, verifiedName, qualityRating, lastSentAt, lastError, lastErrorAt, lastWebhookAt, pending }`. |
| `POST /api/messaging/test` | `administracion` | 🔧 `channel: "whatsapp"` (W14). `400` si `to` no es un celular válido. |
| `GET /api/messaging/messages` | `mensajeria` | 🔧 `channel=whatsapp`; `status=entregada` y `leida`. El DTO agrega `deliveredAt`, `readAt`, `fallbackOfId` y `contingency` (el caso, si salió por una regla). |
| `GET /api/messaging/messages/summary` | `mensajeria` | 🔧 `{ total, sent, delivered, read, failed, byChannel: [{ channel, sent, failed }], byContingency }`, con `dateFrom` y `dateTo` opcionales (W13). |
| `GET /api/alerts` | Con sesión | 🔧 Plantillas rechazadas o pausadas (W15). |
| `POST /api/patients`, `PUT /api/patients/{id}` | Sin cambios de acceso | 🔧 Llenan `notifications_consent_at` (W6). `GET` lo devuelve como `notificationsConsentAt`. |

No hay endpoints para `message_contingency_rules` (W7).

### 4.2 De Meta

**Enviar** (`WhatsAppClient.SendTemplateAsync`):

```http
POST https://graph.facebook.com/{ApiVersion}/{PhoneNumberId}/messages
Authorization: Bearer {AccessToken}
Content-Type: application/json

{
  "messaging_product": "whatsapp",
  "to": "593991234567",
  "type": "template",
  "template": {
    "name": "clinicapp_recordatorio_cita",
    "language": { "code": "es" },
    "components": [{ "type": "body", "parameters": [
      { "type": "text", "text": "María González" },
      { "type": "text", "text": "Clínica …" },
      { "type": "text", "text": "12 de septiembre" },
      { "type": "text", "text": "10:00 am" },
      { "type": "text", "text": "Dra. Carla Ríos" }
    ]}]
  }
}
```

Respuesta: `{ "messages": [{ "id": "wamid.…" }] }` → `provider_message_id`. Error: `{ "error": { "code", "message", … } }` → W5.

**Plantillas** (`WhatsAppClient.GetTemplatesAsync`): `GET https://graph.facebook.com/{ApiVersion}/{BusinessAccountId}/message_templates?name={nombre}` → `status` y `components[type=BODY].text`.

**Número** (`WhatsAppClient.GetPhoneInfoAsync`): `GET https://graph.facebook.com/{ApiVersion}/{PhoneNumberId}?fields=display_phone_number,verified_name,quality_rating`. Se guarda en memoria 10 minutos, para no consultar a Meta en cada apertura de la pantalla.

**Webhook que llega** (campo `messages`):

```json
{ "entry": [{ "changes": [{ "value": { "statuses": [
  { "id": "wamid.…", "status": "failed", "timestamp": "1764424800",
    "errors": [{ "code": 131026, "title": "Message undeliverable" }] }
]}}]}]}
```

`status`: `sent`, `delivered`, `read` o `failed`; `errors` solo viene con `failed`.

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Messaging/
├── ContingencyRules.cs                   ← entidad MessageContingencyRule + configuración EF + reglas iniciales; Find(primary, trigger, type)
├── PhoneNumbers.cs                       ← W4
├── WhatsAppTemplateSync.cs               ← W3: compara el texto de Meta con las variables guardadas
├── WhatsAppWebhookController.cs          ← GET y POST /messaging/webhooks/whatsapp
├── WhatsAppWebhookHandler.cs             ← W7, W10, W11
├── WhatsAppSignature.cs                  ← HMAC-SHA256 en tiempo constante
└── Channels/
    ├── WhatsAppClient.cs                 ← HttpClient tipado: SendTemplateAsync, GetTemplatesAsync, GetPhoneInfoAsync
    ├── WhatsAppChannel.cs                ← IMessageChannel; clasifica los errores (W5)
    └── LogWhatsAppChannel.cs             ← desarrollo y pruebas (devuelve un wamid de mentira)
back/src/ClinicApp.Api/Data/Migrations/…_CanalWhatsApp.cs
back/tests/ClinicApp.Api.Tests/Integration/WhatsAppTests.cs
back/tests/ClinicApp.Api.Tests/Integration/ContingencyTests.cs
back/tests/ClinicApp.Api.Tests/Unit/PhoneNumbersTests.cs
back/tests/ClinicApp.Api.Tests/Infrastructure/FakeMetaHandler.cs   ← HttpMessageHandler que guarda las peticiones y responde lo que se le pida
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Modules/Messaging/MessagingEntities.cs`, `MessageTemplates.cs` | Columnas de § 3.2 y § 3.3. |
| `Modules/Messaging/ChannelSelector.cs` | WhatsApp como canal principal de los pacientes; `sin_destinatario` y `plantilla_no_disponible` (W7). |
| `Modules/Messaging/MessageDispatcher.cs` | `fallo_envio` al agotar intentos o en un error definitivo; sincronización diaria (W3). |
| `Modules/Messaging/MessagingService.cs`, `TemplateRenderer.cs` | Arman `parameters` en el orden de `message_template_variables`, y `message` con el texto completo; `TemplateProblemsAsync` (W15). |
| `Modules/Messaging/MessageTemplatesController.cs`, `MessagingStatusController.cs`, `MessagesController.cs` | § 4.1. |
| `Modules/Messaging/MessagingSettings.cs` | `Messaging:WhatsApp:*`; con `cloud`, la API no arranca si falta `ApiVersion`, `PhoneNumberId`, `BusinessAccountId`, `AccessToken`, `AppSecret` o `VerifyToken`. |
| `Modules/Notifications/AlertsController.cs` | Alerta de plantillas (W15), por `IMessagingService`. |
| `Modules/Patients/Patient.cs`, `PatientConfiguration.cs`, `PatientDtos.cs`, `PatientsController.cs` | `NotificationsConsentAt` (W6). |
| `Program.cs` | `AddHttpClient<WhatsAppClient>` (tiempo máximo 15 s) y registro de los canales según `Messaging:WhatsApp:Provider`. |
| `appsettings.json`, `appsettings.Development.json` | `Messaging:WhatsApp:*` (desarrollo: `log`). |
| `back/docker-compose.yml`, `back/.env.example` | `WHATSAPP_ACCESS_TOKEN`, `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN`. |
| `documentacion/proceso-despliegue-prod.md` | Paso a paso en Meta: app, número, token de un usuario del sistema, plantillas y suscripción del webhook a `https://<dominio>/api/messaging/webhooks/whatsapp`. nginx no cambia: ya redirige `/api/`. |
| `docs/endpoints-api.md`, `docs/estructura-base.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación. |

## 6. Pruebas

- **Teléfonos (unitarias):** cada caso de W4, con espacios, guiones, paréntesis, `+593`, fijos y números de otros países.
- **Envío:**
  - la petición a Meta lleva el nombre, el idioma y los parámetros en el orden de `message_template_variables` (`FakeMetaHandler`);
  - el `wamid` queda en `provider_message_id`, y `message` tiene el texto completo.
- **Errores:**
  - 500, 429 y tiempo agotado se reintentan;
  - un 400 de plantilla queda `fallida` al primer intento, con `error_code`;
  - el token inválido se reintenta.
- **Contingencia:**
  - `fallo_envio`: tras 3 intentos fallidos, un error definitivo o un "failed" del webhook → una fila de correo con `fallback_of_id` y `contingency_rule_id`;
  - `sin_destinatario`: paciente con teléfono fijo y correo → directo por correo, con la regla;
  - `plantilla_no_disponible`: plantilla de WhatsApp sin aprobar o inactiva → directo por correo, con la regla;
  - sin correo, o con la plantilla de correo inactiva → no hay copia, y el WhatsApp queda `fallida`;
  - con una regla `active = false` → no se aplica;
  - con WhatsApp apagado → correo directo, sin regla (W9).
- **Webhook:**
  - la verificación responde el `challenge`, y con otro token, `403`;
  - firma inválida → `401` y no cambia nada;
  - `delivered` y `read` avanzan; un `delivered` después de `read` no retrocede;
  - un id desconocido → `200` sin cambios.
- **Plantillas:**
  - las 4 de WhatsApp salen en `GET` aunque estén inactivas;
  - sincronizar: una aprobada se puede activar; una rechazada guarda el motivo y genera la alerta; con un número distinto de `{{n}}` queda `no_coincide`;
  - activar una no aprobada → `409`.
- **Consentimiento:** marcar la casilla llena `notificationsConsentAt` y desmarcarla lo borra.
- **Resumen:** conteos por canal y por contingencia entre dos fechas.
- **Configuración:** `cloud` sin `AppSecret` → la API no arranca.

## 7. Cambios en el front

- `notification.types.ts`:
  - canal `whatsapp` ("WhatsApp");
  - estados `entregada` ("Entregada") y `leida` ("Leída");
  - el canal `sms` se conserva solo para mostrar el historial viejo.
- `use-global-alerts.ts`: la etiqueta del canal sale de `notificationChannelLabels` (hoy decide entre "SMS" y "Correo" a mano), y aparece la alerta de plantilla rechazada.
- `notifications-report-page.tsx`:
  - filtros por canal y estado nuevos;
  - entregado y leído en el detalle;
  - "Enviado por correo porque …" (el caso de contingencia) y el enlace al WhatsApp fallido cuando hay `fallbackOfId`;
  - indicadores por canal.
- **Editor de plantillas, canal WhatsApp:**
  - las 4 plantillas siempre visibles, con el estado de aprobación (insignia) y el motivo del rechazo;
  - nombre en Meta, idioma, y qué variable de la app va en cada `{{n}}`;
  - vista previa con los valores de ejemplo;
  - "Copiar texto sugerido", para pegarlo en Meta, y "Sincronizar con Meta";
  - el texto es de solo lectura (lo fija Meta).
- **Estado del servicio:** el número, el nombre verificado, la calidad, el último evento del webhook y "Enviar prueba por WhatsApp".
- `patient-form.tsx`:
  - el texto de consentimiento junto a "Recibir notificaciones";
  - el aviso "Este número no es un celular: los avisos irán por correo" cuando el teléfono no pasa W4. El front tiene la misma regla en `shared/lib/phone.ts`.
- `npm run api:types`; se documenta en `documentacion/arquitectura-frontend.md`.

## 8. Implementación

**Commit:** "canal de WhatsApp y contingencia por correo (MSG-03)". Migración `20261201055426_CanalWhatsApp`.

**Cambios respecto de lo aprobado:**
- **Idioma en el mensaje:** `outbound_messages` tiene además `provider_template_language`: el canal lo necesita al enviar y la plantilla puede cambiar después.
- **Índice único de avisos:** excluye las copias por correo (`fallback_of_id IS NULL`): la copia repite cita, tipo y hora del WhatsApp que falló.
- **`fallo_envio` (W7):** no crea la copia si la cita se canceló, cambió de horario o (el recordatorio) ya empezó: las mismas reglas que reenviar. Un "failed" repetido del webhook crea una sola copia.
- **WhatsApp con copia:** no sale en las alertas de envíos fallidos (ya salió por correo), y reenviarlo responde `409` "Este aviso ya salió por correo.".
- **Parámetros:** Meta no acepta saltos de línea, tabulaciones, más de 3 espacios seguidos ni un texto vacío: se limpian, y uno vacío (por ejemplo `[especialidad]` sin dato) va como "-".
- **Guardar una de WhatsApp (§ 4.1):** cambiar el nombre o el idioma la deja `sin_configurar` ("Sincroniza con Meta…"); si solo cambian las variables, se compara otra vez con el texto de Meta (`aprobada` ↔ `no_coincide`). Todo lo que no queda aprobado se desactiva.
- **Sincronizar con `log`** (desarrollo): no consulta a Meta y da por aprobadas las que tienen nombre, con su texto actual. Así se puede probar el flujo completo sin cuenta. En desarrollo, `appsettings.Development.json` trae WhatsApp en `log` con un `VerifyToken` y un `AppSecret` de prueba.
- **Estado (W, § 4.1):** `lastWebhookAt` se guarda en memoria del proceso; los datos del número se piden a Meta y se guardan 10 minutos en `WhatsAppClient`.
- **Resumen (W13):** `sent` cuenta los aceptados por el proveedor (también entregados y leídos) y `delivered` incluye los leídos.
- **Envíos de prueba:** el límite de 5 por minuto es configurable (`RateLimits:MessagingTestPerMinute`); solo las pruebas lo suben.
- **Versión de la Graph API:** `v23.0` en `appsettings.json` y en el compose (`WHATSAPP_API_VERSION`); se cambia sin tocar código.
- **Variables del servidor:** además de los tres secretos, van en el `.env` `WHATSAPP_PROVIDER`, `WHATSAPP_API_VERSION`, `WHATSAPP_PHONE_NUMBER_ID` y `WHATSAPP_BUSINESS_ACCOUNT_ID`, como en el correo.
- **Migración:** se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después) con mensajes enviados, fallidos, descartados y un `sms` viejo: se conservaron al aplicar, revertir y volver a aplicar; las 4 plantillas, las 3 reglas y las variables quedaron creadas, y los pacientes existentes sin fecha de consentimiento. `Down` pasa `entregada` y `leida` a `enviada` y suelta la referencia a las plantillas de WhatsApp (también comprobado); si ya hay copias por correo, no se puede revertir (no se borran mensajes).
- **Archivos:** `ChannelSelector` ya no existe: la elección del canal y las reglas están en `MessagingService`. `LogWhatsAppChannel` está en `Channels/WhatsAppChannel.cs`, y la firma, el estado y el manejador del webhook en `WhatsAppWebhook.cs`. Las ayudas de las pruebas están en `Infrastructure/WhatsAppKit.cs`.
- **Front:**
  - el estado del servicio muestra WhatsApp primero;
  - una plantilla rechazada o pausada es una alerta que lleva a la pestaña de plantillas;
  - el formulario de WhatsApp permite agregar o quitar marcadores y avisa si no coinciden con el texto;
  - la demostración tiene las 4 plantillas de WhatsApp y no se conecta con Meta;
  - E2E: `tests/admin.spec.ts` prueba configurar, sincronizar (con `log`) y activar una plantilla de WhatsApp.

**Pruebas:** back 549 (`WhatsAppTests`, `ContingencyTests` y `PhoneNumbersTests` nuevas; casos nuevos en las de MSG-01 y MSG-02). Las pruebas usan WhatsApp `cloud` contra `FakeMetaHandler`. Front: `tsc`, lint y 75 unitarias (`phone.test.mjs` nueva). E2E: ver el informe del commit.

**Detalle vigente:** [`endpoints-api.md` § 12](../endpoints-api.md), [`estructura-base.md` § 13](../estructura-base.md) y [`proceso-despliegue-prod.md` § 3.4](../../../documentacion/proceso-despliegue-prod.md).
