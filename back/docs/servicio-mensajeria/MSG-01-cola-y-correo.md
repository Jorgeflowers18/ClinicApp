# MSG-01 — Cola única de mensajes, canal de correo y aviso de cambio de horario

- **Responsable:** Jorge Flores
- **Orden:** 1 de [`MSG-00-indice.md`](./MSG-00-indice.md).
- **Estado:** ✅ aprobado e implementado el 2026-11-30 (back y front), con los cambios de § 8.
- **Depende de:** nada. Para probar con correos reales hace falta un proveedor SMTP (MSG-00 § 6); sin él todo funciona con el canal `log`.
- **Sección del front:** Mensajería (`notifications/pages/notifications-report-page.tsx`) y Administración → Usuarios (`auth/components/users-admin.tsx`, `password-link-dialog.tsx`).

## 1. Qué se resuelve

**Hoy hay dos caminos de envío y ninguno envía en producción:**
- `IEmailSender` (`Common/Email.cs`): lo usa solo `POST /auth/password-recovery`. Se llama directo, sin cola ni reintentos, y `LogEmailSender` solo escribe en el log.
- `INotificationSender` (`Modules/Notifications/`): citas. Ya tiene cola (`notification_logs`), despachador y 3 intentos, pero solo existe el proveedor `log`.

**Además:**
- La invitación y el enlace de "Restablecer acceso" los copia el admin a mano (backlog de `auth`).
- Una cita agendada a menos de 24 h recibe **dos mensajes a la vez**: la confirmación y el recordatorio.
- Si una cita cambia de fecha, hora o profesional, **el paciente no se entera**, y el recordatorio ya enviado tenía los datos viejos (el índice único `appointment_id + type` impide enviar otro).

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| C1 | Tabla | `notification_logs` se **renombra** a `outbound_messages` (conserva los datos) y recibe también los correos del personal. Entidad `OutboundMessage`. |
| C2 | Tipos | `type` acepta además `reprogramacion_cita`, `recuperacion_contrasena` e `invitacion` (MSG-00, "Tipos de mensaje"). |
| C3 | Destinatario | `patient_id` pasa a opcional y se agrega `user_id`: exactamente uno de los dos (check). El historial (`GET /messaging/messages`) muestra **solo** los de pacientes. |
| C4 | Contenido | **Se guarda siempre completo** (MSG-00, A7): el asunto y el texto tal como salieron, también en los correos de contraseña, con su enlace. Los del personal no los muestra ningún endpoint. Esos correos llevan `expires_at` (el vencimiento del enlace): si vencen sin enviarse, quedan `fallida` con "El enlace venció antes de enviarse", y el contenido se conserva. |
| C5 | Envío inmediato | Al guardar un mensaje, el despachador se despierta en el momento (no espera la vuelta de 10 s). Importa para la recuperación de contraseña. |
| C6 | Reintentos | 3 intentos, a 1, 5 y 15 min (`next_attempt_at`), en vez de cada 10 s. Un error **definitivo** (correo rechazado por el servidor, dirección inválida) pasa a `fallida` sin reintentar. |
| C7 | Cambio de horario | Evento nuevo `IAppointmentEvents.AppointmentRescheduledAsync(appointment, previousStart, previousProfessionalId)`. Lo llama `PUT /appointments/:id` **solo si cambió la fecha, la hora o el profesional**; el consultorio, el tratamiento y las notas no avisan. El evento: · marca como `descartada` (C20) la confirmación, el recordatorio y el aviso de cambio que **todavía no salieron** de esa cita · encola un `reprogramacion_cita` con la fecha y hora anteriores y las nuevas. Si una cita se reprograma dos veces antes de que salga el primer aviso, el paciente recibe uno solo, el último. |
| C8 | Recordatorio | **No** se crea recordatorio si la cita se agendó, o se reprogramó, cuando ya faltaban menos de `ReminderHoursBefore` (24) horas: el paciente ya recibió la confirmación o el aviso de cambio. Para saberlo, la fila guarda `appointment_start` y el despachador compara la hora del último aviso con la de la cita. Si la nueva hora queda a más de 24 h, el recordatorio sale normal 24 h antes de la **nueva** hora. Por eso el índice único pasa a `(appointment_id, type, appointment_start)`. |
| C9 | Correo | SMTP con MailKit (STARTTLS, puerto 587). Se envía en texto y en HTML simple: el texto de la plantilla, con el nombre de la clínica arriba y una línea de pie "Este es un mensaje automático; no respondas a este correo". Sin imágenes ni enlaces de seguimiento. |
| C10 | Correos del personal | En este plan, el texto de la recuperación y la invitación está en el código (`StaffMessages.cs`), igual que hoy. MSG-02 los pasa a `message_templates` como plantillas de **solo lectura**. |
| C11 | Invitación por correo | `sendEmail` opcional (por defecto `false`) en `POST /users` y `POST /users/{id}/password-link`. El enlace se sigue devolviendo al admin como hoy. La respuesta agrega `emailQueued`: `false` si el canal de correo está apagado o la cuenta no tiene correo. |
| C12 | Reenviar un fallido | `POST /messaging/messages/{id}/retry` (módulo `mensajeria`): `fallida` → `pendiente` con los intentos en 0. `409` si no está fallido, si la cita está cancelada o si es un recordatorio de una cita que ya empezó. Los del personal no aparecen en el historial, así que no se pueden reenviar: se pide un enlace nuevo. |
| C13 | Estado del servicio | `GET /messaging/status` (módulo `mensajeria`) y `POST /messaging/test` (módulo `administracion`, 5 por minuto). La prueba de correo envía en el momento "Prueba de ClinicApp" a la dirección indicada; no pasa por la cola ni queda en el historial; responde `200` o `502` con el error del servidor SMTP. |
| C14 | Configuración | `Notifications:*` pasa a `Messaging:*` (MSG-00 § 5). `Messaging:Email:Provider`: `""` (apagado), `log` o `smtp`. Con `smtp` y sin `Host`, `FromAddress`, usuario o contraseña, la API no arranca. |
| C15 | Despachador separable | `Messaging:RunDispatcher` (por defecto `true`). Las pendientes se toman con `FOR UPDATE SKIP LOCKED`, así se puede correr en otro contenedor sin envíos dobles (MSG-00, A2). |
| C16 | Ruta del servicio | El historial pasa de `/api/notifications` a `/api/messaging/messages`, con los mismos parámetros y la misma respuesta, sin alias (MSG-00, A6). `GET` y `PUT /api/notifications/template` se quedan donde están hasta MSG-02, que los elimina. |
| C17 | Alertas | `AlertsController` pide los envíos fallidos con `IMessagingService.RecentFailuresAsync(since)` y deja de leer la tabla: fuera de `Messaging` nadie toca las tablas del servicio. |
| C18 | Catálogo de canales | Tabla `message_channels` (MSG-00, A8). `outbound_messages.channel` pasa de check a **FK** a ese catálogo. MSG-02 la usa para las plantillas y MSG-03 para la contingencia. |
| C20 | Nada se borra | Un mensaje pendiente que ya no corresponde **no se borra**: pasa a `descartada`, con su contenido y el motivo en `error` ("La cita se canceló", "La cita se reprogramó"). Hoy cancelar una cita borra la confirmación pendiente; eso también cambia. El historial no lista las descartadas salvo con `status=descartada`, y el resumen no las cuenta. |
| C19 | Plantilla del aviso de cambio | Hasta MSG-02 sigue habiendo una sola plantilla. El aviso de cambio usa un texto fijo en el código (§ 3.3), que MSG-02 pasa a la tabla. |

## 3. Modelo de datos

### 3.1 `message_channels` (nueva, sin CRUD)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `Code` | `code` | `varchar(10)` | PK. `email`, `whatsapp`, `sms`. |
| `Name` | `name` | `varchar(40)` | "Correo", "WhatsApp", "SMS". |
| `Description` | `description` | `varchar(200)` | Para qué se usa. |
| `InUse` | `in_use` | `bool` | `false` en `sms` ("solo historial", MSG-00 A5). Que el canal esté configurado lo dice la configuración, no esta columna. |
| `SortOrder` | `sort_order` | `int` | Orden en el front. |

### 3.2 `outbound_messages` (antes `notification_logs`)

| Propiedad C# | Columna | Tipo | Reglas |
|---|---|---|---|
| `Id` | `id` | `uuid` | PK (v7) |
| `PatientId` | `patient_id` | `uuid` null | 🔧 Ahora opcional. FK `patients` (restrict). |
| `UserId` | `user_id` | `uuid` null | 🆕 FK `users` (restrict: el historial no se borra). Check `ck_outbound_messages_recipient`: `(patient_id IS NULL) <> (user_id IS NULL)`. |
| `AppointmentId` | `appointment_id` | `uuid` null | FK `appointments` (restrict) |
| `AppointmentStart` | `appointment_start` | `timestamptz` null | 🆕 Hora de la cita cuando se armó el mensaje (C8). La migración la llena desde `appointments.start`. |
| `Type` | `type` | `varchar(25)` | 🔧 Check: `confirmacion_cita`, `recordatorio_cita`, `reprogramacion_cita`, `cancelacion_cita`, `recuperacion_contrasena`, `invitacion`. |
| `Channel` | `channel` | `varchar(10)` | 🔧 FK a `message_channels.code` (restrict), en lugar del check. |
| `Status` | `status` | `varchar(10)` | 🔧 Check: `pendiente`, `enviada`, `fallida` y `descartada` (C20). |
| `Recipient` | `recipient` | `varchar(254)` | Correo o teléfono. No se expone. |
| `Subject` | `subject` | `varchar(200)` null | 🆕 Asunto (solo correo). |
| `Message` | `message` | `varchar(2000)` | 🔧 Pasa de 1200 a 2000. **Siempre** el texto completo (C4). |
| `ExpiresAt` | `expires_at` | `timestamptz` null | 🆕 Solo en los correos con enlace (C4). |
| `Attempts` | `attempts` | `int` | Sin cambios |
| `NextAttemptAt` | `next_attempt_at` | `timestamptz` | 🆕 Cuándo se puede intentar (C6). La migración copia `created_at`. |
| `ProviderMessageId` | `provider_message_id` | `varchar(128)` null | 🆕 Id que devuelve el proveedor (el `Message-ID` del correo, el `wamid` de WhatsApp). Único cuando no es null. |
| `ErrorCode` | `error_code` | `varchar(20)` null | 🆕 Código del proveedor (por ejemplo `550` SMTP, `131026` WhatsApp). |
| `Error` | `error` | `varchar(500)` null | Sin cambios |
| `CreatedAt` | `created_at` | `timestamptz` | Sin cambios |
| `SentAt` | `sent_at` | `timestamptz` null | Sin cambios |

**Índices:**
- 🔧 Único `(appointment_id, type, appointment_start)` cuando `appointment_id` no es null y el estado no es `descartada` (C8, C20). Reemplaza al de `(appointment_id, type)`. Así, si una cita vuelve a su hora original, su recordatorio se puede crear otra vez.
- 🔧 `(status, next_attempt_at)`: la cola. Reemplaza al de `(status, created_at)`.
- Se conserva `sent_at` y se agregan `user_id` y `provider_message_id` (único, filtrado).

### 3.3 Texto provisional del aviso de cambio (C19)

> Hola [nombre del cliente], tu cita en [nombre de la clínica] cambió. Antes: [fecha anterior] a las [hora anterior]. Ahora: [fecha de la cita] a las [hora de la cita] con [profesional].

**Migración `ColaMensajes`:**
- crea `message_channels` con sus 3 filas;
- renombra la tabla, sus índices, checks y FK;
- agrega las columnas y llena `appointment_start` y `next_attempt_at`;
- cambia el check de `channel` por la FK, y cambia el check de `type` y los índices.

Se prueba en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después) con filas de cada tipo, incluidas filas `sms`.

`notification_templates` no cambia en este plan (MSG-02).

## 4. Endpoints

| Método y ruta | Acceso | Qué hace |
|---|---|---|
| `GET /api/messaging/messages` | `mensajeria` / cualquier sesión con `?appointmentId=` | 🔀 Antes `GET /api/notifications` (C16). Lee `outbound_messages`, solo los de pacientes. Parámetros y respuesta sin cambios; `type` acepta `reprogramacion_cita` y `status` acepta `descartada` (C20). |
| `GET /api/messaging/messages/summary` | `mensajeria` | 🔀 Antes `GET /api/notifications/summary` (C16). Solo los de pacientes. |
| `POST /api/messaging/messages/{id}/retry` | `mensajeria` | 🆕 C12 → el mensaje (`MessageDto`, el mismo `NotificationLogDto` de hoy con otro nombre). `404` si no existe o es del personal. |
| `GET /api/messaging/status` | `mensajeria` | 🆕 `{ email: { enabled, provider, from, lastSentAt, lastError, lastErrorAt, pending }, whatsapp: { enabled: false, … } }`. Sin datos secretos. |
| `POST /api/messaging/test` | `administracion` | 🆕 `{ channel: "email", to }` → `200 { providerMessageId }` o `502` con `title` "El proveedor de correo rechazó el envío" y el detalle. `409` si el canal está apagado. `400` si `to` no es un correo. |
| `GET /api/notifications` y `GET /api/notifications/summary` | — | ❌ Se eliminan (C16). |
| `POST /api/auth/password-recovery` | Público | 🔧 Mismo contrato y siempre `202`. Encola el correo. |
| `POST /api/users` | `accesos` | 🔧 `sendEmail` opcional; respuesta + `emailQueued`. |
| `POST /api/users/{id}/password-link` | `accesos` | 🔧 `sendEmail` opcional; respuesta + `emailQueued`. |
| `PUT /api/appointments/{id}` | Sin cambios | 🔧 Dispara C7. Contrato sin cambios. |
| `GET /api/alerts` | Con sesión | 🔧 Envíos fallidos: solo los de pacientes (sin cambio visible). |

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Messaging/
├── MessagingEntities.cs          ← MessageChannel, OutboundMessage, MessageTypes, MessageStatuses + configuración EF
├── MessagingService.cs           ← IMessagingService, MessageRequest, EnqueueAsync (C5), RecentFailuresAsync (C17)
├── ChannelSelector.cs            ← canal según el destinatario y los canales activos
├── MessageDispatcher.cs          ← (antes NotificationDispatcher) recordatorios C8, cola C6, SKIP LOCKED C15, vencidos C4
├── MessagingSettings.cs          ← (antes NotificationSettings) Messaging:*; validación al arrancar C14
├── TemplateRenderer.cs           ← (movido de NotificationSending.cs) + [fecha anterior] y [hora anterior]
├── AppointmentMessages.cs        ← (antes AppointmentNotifications) creada, reprogramada (C7) y cancelada
├── StaffMessages.cs              ← textos de la recuperación y la invitación (C10; MSG-02 los pasa a la tabla)
├── MessagesController.cs         ← (antes NotificationsController, sin la plantilla) historial, resumen y retry
├── MessagingStatusController.cs  ← GET /messaging/status, POST /messaging/test
└── Channels/
    ├── IMessageChannel.cs        ← IMessageChannel, ChannelResult, ChannelException (reintentable o definitiva)
    ├── EmailChannel.cs           ← MailKit (C9)
    └── LogEmailChannel.cs        ← desarrollo y pruebas
back/src/ClinicApp.Api/Data/Migrations/…_ColaMensajes.cs
back/tests/ClinicApp.Api.Tests/Integration/MessagingTests.cs
back/tests/ClinicApp.Api.Tests/Infrastructure/FakeMessageChannel.cs   ← canal en memoria: guarda lo enviado o falla a pedido
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Modules/Notifications/NotificationsController.cs` | Se queda solo con `GET` y `PUT /notifications/template` (el historial pasa a `MessagesController`). MSG-02 lo borra. |
| `Modules/Notifications/AlertsController.cs` | Envíos fallidos con `IMessagingService.RecentFailuresAsync` (C17). |
| `Modules/Notifications/NotificationEntities.cs` | Se queda solo con `NotificationTemplate` (lo demás pasa a `Messaging`). |
| `Modules/Notifications/NotificationSending.cs`, `NotificationDispatcher.cs`, `AppointmentNotifications.cs` | Se borran (pasan a `Messaging`). |
| `Common/Email.cs` | Se borra: `IEmailSender` lo reemplaza `IMessagingService`. |
| `Modules/Auth/AuthController.cs` | La recuperación encola con `IMessagingService`. |
| `Modules/Auth/UsersController.cs`, `UserDtos.cs` | `sendEmail` y `emailQueued` (C11). |
| `Modules/Appointments/AvailabilityService.cs` (`IAppointmentEvents`), `AppointmentsController.cs` | Evento `AppointmentRescheduledAsync` en el `PUT` (C7). |
| `Data/AppDbContext.cs` | `DbSet<MessageChannel>` y `DbSet<OutboundMessage> OutboundMessages` en lugar de `NotificationLogs`. |
| `Program.cs` | Registro de `Messaging` y de los canales según `Messaging:Email:Provider`. |
| `appsettings.json`, `appsettings.Development.json` | `Messaging:*` (desarrollo: correo `log`). |
| `ClinicApp.Api.csproj` | Paquete `MailKit`. |
| `back/docker-compose.yml`, `back/.env.example` | `SMTP_USERNAME`, `SMTP_PASSWORD` → `Messaging__Email__*`. |
| `documentacion/proceso-despliegue-prod.md` | Variables del correo, registros SPF, DKIM y DMARC, y prueba con `POST /messaging/test`. |
| `tests/…/Infrastructure/ApiFactory.cs` | `Messaging:*` con el canal falso en lugar de `Notifications:*`. |
| `tests/…/Integration/NotificationsTests.cs`, `AlertsTests.cs`, `UsersTests.cs`, `SessionTests.cs`, `AppointmentsTests.cs` | Nombres nuevos y casos nuevos (§ 6). |
| `docs/endpoints-api.md`, `docs/estructura-base.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación. |

## 6. Pruebas

- **Cola:**
  - crear una cita encola la confirmación (por correo si el paciente solo tiene correo);
  - un error reintentable reintenta a 1 y 5 min, y al tercero queda `fallida`;
  - un error definitivo queda `fallida` al primer intento;
  - dos despachadores a la vez no envían dos veces el mismo mensaje.
- **Recordatorios:**
  - cita a 30 h: recordatorio al entrar en las 24 h;
  - cita agendada a 5 h: solo la confirmación, nunca el recordatorio (C8).
- **Cambio de horario:**
  - cambiar la hora o el profesional → un `reprogramacion_cita` con la fecha y hora anteriores y las nuevas;
  - cambiar solo el consultorio o las notas → nada;
  - los avisos pendientes de esa cita quedan `descartada` con su contenido, y dos cambios seguidos antes del envío → un solo aviso enviado;
  - cancelar una cita con la confirmación pendiente → la confirmación queda `descartada` (ya no se borra) y sale la cancelación;
  - reprogramada a más de 24 h → el recordatorio sale con la fecha nueva; a menos de 24 h → sin recordatorio.
- **Contenido (C4):**
  - la recuperación encola un correo con el enlace y se envía en el momento;
  - el texto queda completo en la base después de enviado;
  - si vence sin enviarse, queda `fallida` con el texto completo;
  - una cuenta inexistente sigue respondiendo `202` sin encolar nada.
- **Invitación:** `sendEmail: true` encola y `emailQueued: true`; con el correo apagado, `emailQueued: false` y el enlace se devuelve igual.
- **Historial:**
  - los correos del personal no salen en `GET /messaging/messages`, en `summary` ni en las alertas;
  - `GET /api/notifications` ya no existe (`404`);
  - las pruebas actuales del historial pasan a la ruta nueva sin cambiar lo que comprueban.
- **Retry:** fallido → pendiente; `409` en los casos de C12; `403` sin el módulo.
- **Estado y prueba:** `status` sin secretos; `test` con el canal falso → `200`; si falla → `502`; canal apagado → `409`; sin `administracion` → `403`.
- **Configuración:** `smtp` sin `Host` → la API no arranca, con el nombre del dato que falta.
- **Correo:** el mensaje MIME (remitente, asunto, texto y HTML) se arma bien; se prueba la construcción sin un servidor SMTP real.
- **Migración:** en `clinicapp_migcheck`:
  - las filas viejas conservan sus datos y reciben `appointment_start`;
  - un canal que no está en `message_channels` lo rechaza la FK.

## 7. Cambios en el front

- `notifications.http.ts`: el historial y el resumen llaman a `/messaging/messages` y `/messaging/messages/summary`; la plantilla sigue en `/notifications/template` hasta MSG-02.
- `notification.types.ts`: tipo `reprogramacion_cita` ("Cambio de horario").
- `notifications-report-page.tsx`: botón "Reintentar" en los mensajes fallidos (`POST /messaging/messages/{id}/retry`).
- Panel "Estado del servicio" en Mensajería: canal de correo activo o no, remitente, último envío, último error y "Enviar prueba" (solo con `administracion`).
- `users-admin.tsx` y `password-link-dialog.tsx`: casilla "Enviar también por correo" (marcada por defecto si el canal de correo está activo), y el aviso "Se envió por correo a …" o "El correo no está configurado: copia el enlace".
- `users.contract.ts` y `users.http.ts`: `sendEmail` y `emailQueued`.
- `npm run api:types` para regenerar `schema.d.ts`.
- Se documenta en `documentacion/arquitectura-frontend.md`.

## 8. Implementación

**Commit:** el mismo que agrega este plan, "servicio de mensajería: cola única y correo (MSG-01)".

**Cambios respecto de lo aprobado:**
- **Reintentos (C6):** 3 intentos en total, con esperas de 1 y 5 minutos (`Messaging:RetryDelaysMinutes` = `[1, 5]`). El "15" del plan sobraba: con 3 intentos solo hay dos esperas.
- **Cambio de horario (C7), en detalle:**
  - el aviso lleva la hora que el paciente **conocía**: la del último aviso enviado (confirmación o cambio), no la anterior a esta edición. Dos cambios seguidos antes del envío dejan un solo aviso, con la hora conocida y la última;
  - si el paciente nunca recibió la confirmación (seguía pendiente o falló), recibe una **confirmación** nueva con la hora nueva, no un aviso de cambio;
  - si la cita vuelve a la hora que conocía sin cambiar de profesional, no sale nada (solo se descartan los pendientes);
  - un aviso igual (misma cita, tipo y hora) que ya exista, aunque haya fallado, no se repite.
- **Reportes:** `ReportQueries` también leía `notification_logs` (el indicador `notificationsSent`). Ahora lo pide a `IMessagingService.CountSentAsync`, igual que las alertas (C17), y cuenta solo los mensajes a pacientes.
- **Envío inmediato (C5):** además de `SavedChanges`, un interceptor de transacciones (`MessagingCommitInterceptor`) despierta al despachador al confirmarse una transacción con mensajes nuevos (crear una cita o una cuenta). Sin él, el mensaje esperaba la vuelta de 10 s, porque al guardarse otro proceso todavía no lo ve.
- **Recordatorios con dos despachadores:** si otro proceso crea los mismos recordatorios a la vez, el choque con el índice único se ignora (ya existen).
- **Canal sin proveedor:** un pendiente de un canal que no está configurado (por ejemplo, un `sms` viejo) queda `fallida` con "El canal «sms» no está configurado.", en vez de quedarse pendiente para siempre.
- **Migración:** en lugar de renombrar la tabla, crea `outbound_messages`, **copia** las filas de `notification_logs` y la borra (mismo resultado, más simple de revertir). `Down` devuelve a `notification_logs` las filas que caben en ella. Se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después) con filas de cada tipo, incluidas `sms` y sin cita: las 4 se conservaron al aplicar, al revertir y al volver a aplicar.
- **Variables del servidor:** además de `SMTP_USERNAME` y `SMTP_PASSWORD`, van en el `.env` `EMAIL_PROVIDER`, `SMTP_HOST`, `SMTP_PORT`, `EMAIL_FROM_ADDRESS` y `EMAIL_FROM_NAME`, porque cambian por servidor. Solo las recibe el servicio `api` del compose (no el de migraciones).
- **`emailQueued`** va dentro del enlace (`PasswordLinkDto`): en `POST /users` es `passwordLink.emailQueued`.
- **`password-link` con `sendEmail`:** envía la invitación si la persona nunca eligió su contraseña, y el correo de recuperación si ya la tenía.
- **Reenviar (C12):** también responde `409` si la cita cambió de horario después del aviso ("este aviso tiene la hora anterior").
- **Pacientes con solo celular:** desde este plan no reciben nada hasta MSG-03. En desarrollo antes se registraba un `sms` simulado.
- **Front:**
  - la casilla "Enviar también por correo" está en "Gestionar acceso" (`saas/components/account-access-dialog.tsx`), que es la pantalla real de cuentas, al crear y en las acciones de contraseña. `users-admin.tsx` no cambió;
  - el estado del servicio es una pestaña de Mensajería ("Estado del servicio"); "Enviar prueba" solo aparece con el módulo `administracion` y fuera de la demostración;
  - el historial muestra el estado "Descartado" y la explicación debajo de la tabla;
  - E2E: `tests/scale.spec.ts` pasó a las rutas `/api/messaging/messages`.

**Pruebas:** back 473 (`MessagingTests` y `MessagingRulesTests` nuevas; `NotificationsTests` quedó con la plantilla). Front: `tsc`, lint y 57 unitarias. E2E: todas, salvo las 3 fallas conocidas de `administration.spec.ts`.

**Detalle vigente:** [`endpoints-api.md` § 12](../endpoints-api.md) y [`estructura-base.md` § 13](../estructura-base.md).
