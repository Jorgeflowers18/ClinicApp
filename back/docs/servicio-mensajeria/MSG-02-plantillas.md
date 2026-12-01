# MSG-02 — Todas las plantillas en la base, con sus variables

- **Responsable:** Jorge Flores
- **Orden:** 2 de [`MSG-00-indice.md`](./MSG-00-indice.md).
- **Estado:** ✅ aprobado el 2026-11-30 e implementado el 2026-12-01 (back y front), con los cambios de § 8.
- **Depende de:** [MSG-01](./MSG-01-cola-y-correo.md).
- **Sección del front:** Mensajería → plantillas (`notifications/components/notification-template-editor.tsx`, `notification-message-preview.tsx`, `lib/message-template.ts`, `lib/prepare-appointment-message.ts`).

## 1. Qué se resuelve

- **Una sola plantilla para los tres tipos.** `notification_templates` tiene una fila. La confirmación y la cancelación salen con el texto del recordatorio, y un paciente que cancela recibe "¡Te esperamos!".
- **Plantillas fuera de la base:** los correos del personal y el aviso de cambio de horario tienen el texto en el código (MSG-01), y el usuario no puede ver cómo se arman.
- **Variables que el servidor no conoce.** El editor ofrece `{especialidad}`, `{tratamiento}`, `{consultorio}`, `{sede}` y las variantes con llaves (`{nombre_paciente}`…), pero `TemplateRenderer` solo reemplaza las cinco con corchetes. Si la recepción usa `{sede}`, el paciente recibe el texto `{sede}` tal cual.
- **No queda registro de qué variables usa cada plantilla.**

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| P1 | Todas las plantillas en la base | `message_templates`: una fila por **tipo** de mensaje y **canal**, para los 6 tipos (los 4 de citas y los 2 del personal). El canal es una columna que referencia a `message_channels` (MSG-01, C18). En este plan se crean las 6 de correo; MSG-03 agrega las 4 de WhatsApp. `notification_templates` se borra. |
| P2 | Se ven todas | `GET /messaging/templates` devuelve **todas**, activas o no y editables o no, cada una con sus variables en orden. El front las muestra con una vista previa armada con los valores de ejemplo, para que se vea cómo queda el mensaje. |
| P3 | Solo lectura | Las del personal (`recuperacion_contrasena`, `invitacion`) tienen `editable = false`: se ven, pero `PUT` responde `409` *"Esta plantilla es de solo lectura."* Su texto cambia con una migración. Las de pacientes son editables. |
| P4 | Activar o desactivar | `active` por plantilla. Por ejemplo, la clínica puede no enviar confirmaciones y sí recordatorios. Una inactiva no se usa, pero se sigue viendo. Las del personal no se pueden desactivar (sin ellas no hay forma de recuperar la contraseña). |
| P5 | Catálogo de variables | Tabla `message_variables`, sin CRUD (MSG-00, A8): cada variable dice de dónde sale su valor, un ejemplo, qué poner si falta y en qué plantillas se puede usar (`scope`). El servidor sabe resolver exactamente las que están en la tabla. |
| P6 | Variables de cada plantilla | Tabla `message_template_variables`: qué variables usa cada plantilla y en qué posición. En correo, la posición es el orden en que aparecen en el asunto y el cuerpo, y se **recalcula** al guardar. En WhatsApp es el `{{n}}` (MSG-03). |
| P7 | Variable no permitida | `PUT` responde `400` en `body` (o `subject`): *"La variable [sede] no existe. Usa las variables del editor."*, o *"La variable [enlace] no se puede usar en esta plantilla."* si existe pero su `scope` no corresponde. |
| P8 | Variantes con llaves | Se aceptan al **enviar**, por si una plantilla vieja las tiene. Pero el editor ya no las ofrece, y `PUT` las guarda convertidas a la forma con corchetes. |
| P9 | `[sede]` | No está en el catálogo: las citas no tienen sede (backlog: agenda por sede). Se agrega con una migración cuando la tengan. |
| P10 | Datos actuales | La migración copia el texto actual de `notification_templates` a la plantilla de **recordatorio** por correo. Las demás reciben los textos de § 3.4. |
| P11 | Longitud | Correo: asunto de 3 a 150 caracteres, cuerpo de 10 a 2000. El aviso de 160 caracteres del SMS (backlog) ya no aplica. |
| P12 | Qué plantilla se usó | `outbound_messages.template_id`: la plantilla con la que se armó cada mensaje. Junto con el contenido completo (MSG-01, C4), sirve para revisar cualquier problema. |
| P13 | Ruta | `PUT /messaging/templates/{id}`: por id, porque ahora cada plantilla es una fila. |

## 3. Modelo de datos

### 3.1 `message_templates` (nueva)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `Id` | `id` | `uuid` | PK (v7) |
| `Type` | `type` | `varchar(25)` | Check: los 6 tipos (MSG-01, C2). |
| `Channel` | `channel` | `varchar(10)` | **Canal por el que se usa la plantilla.** FK a `message_channels.code` (restrict). Único `(type, channel)`. |
| `Name` | `name` | `varchar(80)` | Nombre para el front: "Confirmación de cita · Correo". |
| `Subject` | `subject` | `varchar(150)` null | Obligatorio en correo (check: `channel <> 'email' OR subject IS NOT NULL`). |
| `Body` | `body` | `varchar(2000)` | Texto con variables. |
| `Editable` | `editable` | `bool` | `false` en las del personal (P3). |
| `Active` | `active` | `bool` | Default `true`. Check: `editable OR active` (las de solo lectura siempre activas, P4). |
| `UpdatedAt` | `updated_at` | `timestamptz` | |
| `UpdatedByUserId` | `updated_by_user_id` | `uuid` null | FK `users` (set null). |

### 3.2 `message_variables` (nueva, sin CRUD)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `Token` | `token` | `varchar(40)` | PK. Ej.: `[nombre del cliente]`. |
| `Label` | `label` | `varchar(60)` | "Nombre del cliente". |
| `Source` | `source` | `varchar(200)` | De dónde sale: "Nombres y apellidos del paciente". |
| `Example` | `example` | `varchar(100)` | Para la vista previa. |
| `Fallback` | `fallback` | `varchar(60)` null | Qué se pone si falta el dato; null = siempre existe. |
| `Scope` | `scope` | `varchar(15)` | Check: `cita` (las 4 de citas), `reprogramacion` (solo el aviso de cambio), `personal` (las 2 del personal), `todas`. |
| `SortOrder` | `sort_order` | `int` | Orden en el editor. |

### 3.3 `message_template_variables` (nueva)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `TemplateId` | `template_id` | `uuid` | FK `message_templates` (cascade). |
| `Position` | `position` | `int` | 1, 2, 3… PK `(template_id, position)`. |
| `VariableToken` | `variable_token` | `varchar(40)` | FK `message_variables.token` (restrict). |

### 3.4 Catálogo inicial de variables

| Variable | Valor | Si falta | Scope |
|---|---|---|---|
| `[nombre de la clínica]` | Nombre del perfil institucional | "la clínica" | `todas` |
| `[nombre del cliente]` | Nombres y apellidos del paciente | — | `cita` |
| `[fecha de la cita]` | "12 de septiembre", en la hora de la clínica | — | `cita` |
| `[hora de la cita]` | "10:00 am" | — | `cita` |
| `[profesional]` | Nombre del profesional | — | `cita` |
| `[especialidad]` | Especialidades del profesional (`professionals.specialty`) | "" | `cita` |
| `[consultorio]` | Nombre del consultorio de la cita | "por confirmar" | `cita` |
| `[tratamiento]` | Nombre del tratamiento de la cita | "por confirmar" | `cita` |
| `[fecha anterior]` | Fecha de la cita antes del cambio | — | `reprogramacion` |
| `[hora anterior]` | Hora de la cita antes del cambio | — | `reprogramacion` |
| `[nombre del usuario]` | Nombre de la cuenta | — | `personal` |
| `[enlace]` | Enlace para elegir la contraseña | — | `personal` |
| `[vigencia]` | Cuánto vale el enlace: "60 minutos", "72 horas" | — | `personal` |

### 3.5 Plantillas iniciales (correo)

| Tipo | Editable | Asunto | Cuerpo |
|---|---|---|---|
| Confirmación | Sí | Tu cita en [nombre de la clínica] | Hola [nombre del cliente], tu cita en [nombre de la clínica] quedó agendada para el [fecha de la cita] a las [hora de la cita] con [profesional]. Si necesitas reprogramar, contáctanos con anticipación. |
| Recordatorio | Sí | Recordatorio de tu cita | (el texto actual de `notification_templates`) |
| Cambio de horario | Sí | Tu cita cambió de horario | Hola [nombre del cliente], tu cita en [nombre de la clínica] cambió. Antes: [fecha anterior] a las [hora anterior]. Ahora: [fecha de la cita] a las [hora de la cita] con [profesional]. |
| Cancelación | Sí | Tu cita fue cancelada | Hola [nombre del cliente], te confirmamos que tu cita del [fecha de la cita] a las [hora de la cita] con [profesional] en [nombre de la clínica] fue cancelada. |
| Recuperación de contraseña | No | Restablecer tu contraseña de ClinicApp | Hola, [nombre del usuario]: Para elegir una contraseña nueva, abre este enlace (vale [vigencia]): [enlace] Si no lo pediste, ignora este correo. |
| Invitación | No | Tu acceso a ClinicApp | Hola, [nombre del usuario]: Te dieron acceso a ClinicApp en [nombre de la clínica]. Para elegir tu contraseña, abre este enlace (vale [vigencia]): [enlace] |

Los dos del personal conservan los saltos de línea del texto actual del código.

### 3.6 `outbound_messages` (cambio)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `TemplateId` | `template_id` | `uuid` null | 🆕 FK `message_templates` (restrict). Null en los mensajes anteriores a este plan (P12). |

**Migración `PlantillasPorTipo`:**
- crea las tres tablas;
- llena el catálogo de variables (§ 3.4) y las 6 plantillas de correo (§ 3.5), con sus filas en `message_template_variables`;
- copia el texto actual al recordatorio, convirtiendo las variantes con llaves;
- agrega `template_id` y borra `notification_templates`.

## 4. Endpoints

| Método y ruta | Acceso | Qué hace |
|---|---|---|
| `GET /api/messaging/templates` | `mensajeria` | 🆕 `{ channels: [{ code, name, inUse }], variables: [{ token, label, source, example, fallback, scope }], templates: [{ id, type, channel, name, subject, body, editable, active, variables: [{ position, token }], updatedAt }] }` |
| `PUT /api/messaging/templates/{id}` | `mensajeria` | 🆕 Correo: `{ subject, body, active }` → la plantilla guardada, con sus variables recalculadas. `400` por P7 y P11; `404` si no existe; `409` si es de solo lectura (P3). |
| `GET /api/notifications/template` | — | ❌ Se elimina |
| `PUT /api/notifications/template` | — | ❌ Se elimina |

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Messaging/MessageTemplates.cs            ← MessageTemplate, MessageVariable, MessageTemplateVariable + configuración EF + datos iniciales
back/src/ClinicApp.Api/Modules/Messaging/MessageTemplatesController.cs  ← GET y PUT
back/src/ClinicApp.Api/Modules/Messaging/TemplateVariables.cs           ← lee el catálogo, extrae las variables de un texto (P6), alias (P8) y validación (P7)
back/src/ClinicApp.Api/Data/Migrations/…_PlantillasPorTipo.cs
back/tests/ClinicApp.Api.Tests/Integration/MessageTemplatesTests.cs
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Modules/Messaging/TemplateRenderer.cs` | Resuelve cada variable del catálogo, con su texto de respaldo, en el asunto y el cuerpo. |
| `Modules/Messaging/MessagingService.cs`, `ChannelSelector.cs` | Usan la plantilla del tipo y canal, y guardan `template_id`. Una plantilla inactiva no se envía. |
| `Modules/Messaging/StaffMessages.cs`, `AppointmentMessages.cs` | Se borran los textos fijos de MSG-01: todo sale de la tabla. |
| `Modules/Messaging/MessagingEntities.cs` | `OutboundMessage.TemplateId`. |
| `Modules/Notifications/NotificationEntities.cs`, `NotificationsController.cs` | Se borran los dos: eran lo último de `/api/notifications` (MSG-01, C16). Desde aquí, todo lo del servicio está bajo `/api/messaging/` y el módulo `Notifications` queda solo con las alertas. |
| `Data/AppDbContext.cs` | `DbSet` de las tres tablas, en lugar de `NotificationTemplates`. |
| `tests/…/Integration/NotificationsTests.cs` | Las pruebas de la plantilla pasan a `MessageTemplatesTests.cs`. |
| `docs/endpoints-api.md`, `docs/estructura-base.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación. |

## 6. Pruebas

- **Textos:** cada tipo sale con su texto, su asunto y su `template_id`; la cancelación ya no dice "te esperamos".
- **Personal:** la recuperación y la invitación salen de la tabla, con el enlace y la vigencia correctos.
- **Variables:**
  - las nuevas se reemplazan; sin consultorio ni tratamiento → "por confirmar";
  - una variante con llaves guardada en la base se reemplaza al enviar, y `PUT` la guarda con corchetes;
  - al guardar, `message_template_variables` queda con las variables en el orden en que aparecen.
- **Validación:**
  - `PUT` con `[sede]` o una variable inventada → `400` en `body`;
  - `[enlace]` en una plantilla de cita o `[fecha anterior]` en un recordatorio → `400`;
  - asunto vacío → `400` en `subject`.
- **Solo lectura:** `PUT` a la plantilla de recuperación → `409`, y el texto no cambia.
- **Inactiva:** una plantilla de cita inactiva no se envía, pero sigue en `GET`.
- **`GET`:** devuelve las 6 plantillas, el catálogo de variables y los canales.
- **Acceso:** `GET` y `PUT` sin el módulo `mensajeria` → `403`; id inexistente → `404`.
- **Migración:** en `clinicapp_migcheck`, el texto editado de la plantilla vieja queda en el recordatorio por correo.

## 7. Cambios en el front

- `notification-template-editor.tsx`: una lista con **todas** las plantillas, agrupadas por tipo, cada una con su canal (en este plan, solo Correo). Cada plantilla muestra:
  - asunto y cuerpo (editables, o con la etiqueta "Solo lectura");
  - "Enviar este mensaje" (activo);
  - las variables que usa, en orden, con su origen;
  - una vista previa armada con los valores de ejemplo.
- `notification.types.ts`: en modo real, las variables y los canales salen de la API; en la demostración se queda la lista local, ya sin `[sede]` ni las variantes con llaves.
- `lib/message-template.ts`: los mismos textos de respaldo que el servidor, para que la vista previa coincida con lo que se envía.
- `lib/prepare-appointment-message.ts` y `notification-message-preview.tsx`: usan la plantilla del tipo que corresponde.
- `notifications.contract.ts`, `notifications.http.ts`, `notifications.queries.ts`: `getTemplates` y `saveTemplate(id, …)`, en lugar de `getTemplate` y `updateTemplate`.
- `npm run api:types`; se documenta en `documentacion/arquitectura-frontend.md`.

## 8. Implementación

**Commit:** "plantillas por tipo y canal, con su catálogo de variables (MSG-02)". Migración `20261201051021_PlantillasPorTipo`.

**Cambios respecto de lo aprobado:**
- **Posiciones (P6):** una variable que aparece dos veces cuenta una sola vez, en el lugar de su primera aparición.
- **Validación (P7):** se informa el primer problema de cada campo. Una variante con llaves desconocida (`{sede}`) también da `400` ("La variable {sede} no existe…").
- **Recordatorios (P4):** si la plantilla de recordatorio está inactiva, el despachador ni siquiera busca las citas. Si la de confirmación está inactiva, al reprogramar una cita que nunca la recibió no sale nada (el aviso que tocaba era una confirmación).
- **Al enviar (P8):** una variante con llaves que no está en el catálogo (`{sede}`) queda tal cual, igual que una variable con corchetes desconocida. La migración tampoco la toca.
- **Ids fijos:** las 6 plantillas iniciales tienen ids `00000000-0000-7000-8000-0000000000e1` a `…e6` (confirmación, recordatorio, cambio de horario, cancelación, recuperación, invitación).
- **Migración:** se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después) con un texto propio en la plantilla vieja que usaba variantes con llaves: al aplicar quedó en el recordatorio con corchetes y sus variables en orden; al revertir volvió a `notification_templates`; al volver a aplicar, igual.
- **Archivos:** `StaffMessages.cs` (con `AppointmentTexts`) se borró. `ChannelSelector` vive en `MessagingService.cs` y no cambió: la plantilla se busca después de elegir el canal.
- **Front:**
  - el editor es una lista de plantillas (avisos a pacientes y correos al personal) y, al lado, la elegida con su asunto, su mensaje, "Enviar este mensaje", las variables que admite, las que usa (en orden, con su origen y su texto de respaldo) y la vista previa. Cambiar de plantilla con cambios sin guardar pide confirmación;
  - el editor revisa las variables con las mismas reglas que el servidor antes de guardar;
  - la vista previa con una cita existente (y el enlace manual de WhatsApp) solo aparece en los avisos de citas;
  - la fecha y la hora de la vista previa usan el formato del servidor ("12 de septiembre", "10:00 am"; antes llevaban el año y la hora de 24 h);
  - la demostración guarda las plantillas por organización (`lib/message-template-defaults.ts`); su plantilla única anterior pasa al recordatorio;
  - E2E: `tests/admin.spec.ts` prueba `/messaging/templates` (`400` y `409`) y el editor (aviso de variable, confirmación al cambiar de plantilla, solo lectura).

**Pruebas:** back 498 (`MessageTemplatesTests` nueva; casos nuevos en `MessagingRulesTests` y `MessagingTests`; `NotificationsTests` se borró). Front: `tsc`, lint y 57 unitarias. E2E: todas, salvo las 3 fallas conocidas de `administration.spec.ts`.

**Detalle vigente:** [`endpoints-api.md` § 12](../endpoints-api.md) y [`estructura-base.md` § 13](../estructura-base.md).
