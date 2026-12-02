# MC-04: mensajería por clínica

- **Responsable:** Jorge Flores
- **Estado:** ✅ aprobado e implementado el 2026-12-01 (back), con los cambios de § 8.
- **Depende de:** [MC-01](./MC-01-clinicas-y-aislamiento.md). Diseño general en [MC-00](./MC-00-indice.md) C16. Cómo funciona hoy el servicio: [`estructura-base.md`](../estructura-base.md) § 13 y [`endpoints-api.md`](../endpoints-api.md) § 12.
- **Front:** la pantalla de Administración para configurar el correo y el WhatsApp de la clínica queda en el plan 15 del front (`front/docs/planes-implementacion/15-mensajeria-por-clinica.md`). Mientras tanto, se configura con la API.
- **Obligatorio antes de que una segunda clínica use la mensajería** (MC-01 D10).

## Objetivo

Que **cada clínica administre, desde la app, sus medios de contacto con los pacientes** (MC-00 C16):
- su número de WhatsApp;
- su remitente de correo.

Así el paciente recibe los avisos con el nombre y el número de **su** clínica.

Hoy la configuración está en el `.env` del servidor: un solo número y un solo remitente para todo. Con este plan, lo de cada clínica pasa a la base, con los secretos cifrados. El servidor solo guarda lo de la plataforma (VALO).

**Fuera de este plan:** VALO como "proveedor de tecnología" de Meta, donde la clínica conecta su WhatsApp con un clic (D2, opción B). Queda a futuro.

## 1. Decisiones

| # | Decisión | Propuesta | Estado |
|---|---|---|---|
| D1 | Dónde se guarda | Dos tablas, una fila por clínica: `institution_email_settings` e `institution_whatsapp_settings` (§ 3). Los secretos (clave SMTP, token de Meta, clave secreta de la app, token del webhook) se cifran con ASP.NET Data Protection; la API nunca los devuelve, solo dice si están cargados y sus últimos 4 caracteres. | 🔍 |
| D2 | Cómo conecta cada clínica su WhatsApp | **Opción A (propuesta):** cada clínica crea su app en Meta, como dice hoy la guía de despliegue (§ 3.3), y carga sus datos en la app. Funciona hoy y no depende de VALO. **Opción B (a futuro):** VALO se registra en Meta como *Tech Provider*, con una sola app y "registro integrado" (*Embedded Signup*): la clínica conecta su número con un clic, sin crear una app. Pide verificar a VALO ante Meta y aprobar la app. | ✅ Aprobada (2026-12-01) |
| D3 | El webhook de cada clínica | Una URL por clínica: `/api/messaging/webhooks/whatsapp/{clave}`, con una clave aleatoria que genera la app (no el código de la clínica, para que no se adivine). Así la firma se valida con la clave secreta de **esa** clínica antes de leer el contenido. La URL de hoy (sin clave) sigue funcionando para la clínica que la usaba (D7). | 🔍 |
| D4 | Los correos al personal | La recuperación de contraseña y la invitación salen **antes** de elegir clínica, así que salen con el **correo de la plataforma** (VALO): el `EMAIL_*` y `SMTP_*` del `.env`, como hoy. | ✅ Aprobada (2026-12-01) |
| D5 | El correo de una clínica sin SMTP propio | La clínica elige entre su propio SMTP o el **correo de la plataforma**. Con el de la plataforma, el correo sale de VALO, con el nombre de la clínica como remitente y su correo como "Responder a". Así una clínica pequeña no necesita contratar un proveedor de correo. | ✅ Aprobada (2026-12-01) |
| D6 | Qué pasa sin configurar | Una clínica sin WhatsApp configurado y activo manda sus avisos por correo (las reglas de contingencia de hoy). Sin ningún canal, no se registran avisos, como hoy con el servidor sin configurar. | 🔍 |
| D7 | Lo que ya está en el `.env` | Al arrancar por primera vez después de la migración, si el servidor tiene `WHATSAPP_*` y la clínica existente no tiene WhatsApp configurado, se copia a esa clínica (con los secretos cifrados) y se registra en el log. Lo mismo con el correo: la clínica existente queda con "correo de la plataforma". Después, `WHATSAPP_*` ya no se usa y se puede borrar del `.env`. | 🔍 |
| D8 | Las llaves del cifrado | Data Protection guarda sus llaves en una carpeta del servidor (`DataProtection:KeysPath`, en producción `/var/lib/clinicapp/keys`), incluida en los respaldos. **Si se pierden, hay que volver a cargar los secretos de todas las clínicas.** | 🔍 |
| D9 | Quién lo configura | El módulo `administracion` de la clínica. Guardar o probar no muestra los secretos ya cargados: para cambiar uno, se escribe de nuevo. | 🔍 |
| D10 | El modo de desarrollo (`log`) | Se mantiene, por servidor: con `Messaging:Email:Provider` y `Messaging:WhatsApp:Provider` en `log`, como hoy en `appsettings.Development.json`, ningún mensaje sale de verdad, para ninguna clínica, aunque tenga datos cargados. | 🔍 |

## 2. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Common/SecretProtector.cs                        ← cifra y descifra los secretos (Data Protection)
back/src/ClinicApp.Api/Modules/Messaging/InstitutionChannelSettings.cs  ← entidades y configuración de las dos tablas (D1)
back/src/ClinicApp.Api/Modules/Messaging/ChannelSettingsProvider.cs     ← la configuración de una clínica, en memoria hasta que se guarda otra
back/src/ClinicApp.Api/Modules/Messaging/ChannelSettingsImport.cs       ← la copia única desde el .env (D7)
back/src/ClinicApp.Api/Modules/Messaging/MessagingSettingsController.cs ← GET y PUT de la configuración de la clínica
back/src/ClinicApp.Api/Data/Migrations/<fecha>_MensajeriaPorClinica.cs (+ .Designer.cs)
back/tests/ClinicApp.Api.Tests/Integration/MessagingSettingsTests.cs      ← configurar, secretos, permisos
back/tests/ClinicApp.Api.Tests/Integration/MultiClinicMessagingTests.cs   ← dos clínicas, cada una con su número, su remitente y su webhook
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Modules/Messaging/MessagingSettings.cs` | Queda lo del servidor: el despachador, el correo de la plataforma (D4, D5), el modo `log` (D10) y la versión de la Graph API por defecto. Lo de WhatsApp solo para la copia de D7. |
| `Modules/Messaging/Channels/IMessageChannel.cs` | `SendAsync` recibe la configuración de la clínica del mensaje |
| `Modules/Messaging/Channels/EmailChannel.cs` | SMTP de la clínica o de la plataforma (D5); `Reply-To` |
| `Modules/Messaging/Channels/WhatsAppChannel.cs`, `WhatsAppClient.cs` | El número, el token y la versión de la clínica. Los datos del número se guardan 10 minutos **por número**. |
| `Modules/Messaging/MessagingService.cs` | Un canal está disponible si **la clínica** lo tiene configurado y activo (D6) |
| `Modules/Messaging/MessageDispatcher.cs` | Envía cada mensaje con la configuración de su clínica; la sincronización diaria de plantillas, clínica por clínica |
| `Modules/Messaging/WhatsAppWebhook.cs`, `WhatsAppWebhookController.cs` | La ruta con la clave de la clínica (D3); el token de verificación y la clave secreta de esa clínica |
| `Modules/Messaging/WhatsAppTemplateSync.cs` | Con la cuenta de WhatsApp (WABA) de la clínica |
| `Modules/Messaging/MessagingStatusController.cs` | El estado y la prueba de la clínica de la sesión |
| `Modules/Auth/AuthController.cs`, `UsersController.cs` | Los correos al personal con el correo de la plataforma (D4) |
| `Modules/Institution/InstitutionProvisioning.cs` | Una clínica nueva empieza con "correo de la plataforma" y sin WhatsApp |
| `Program.cs` | Data Protection con las llaves en `DataProtection:KeysPath` (D8); los canales ya no se eligen al arrancar según el `.env`; `ChannelSettingsProvider`, `ChannelSettingsImport` |
| `appsettings.json`, `appsettings.Development.json` | `DataProtection:KeysPath`. En desarrollo, los proveedores siguen en `log` (D10), y el token y la clave de prueba de WhatsApp pasan a la clínica de desarrollo. |
| `docker-compose.yml`, `.env.example` | Volumen de las llaves; `WHATSAPP_*` solo para la copia de D7, marcado como obsoleto |
| `documentacion/proceso-despliegue-prod.md` § 3.3, `proceso-despliegue-back.md` | El servidor configura solo el correo de la plataforma y las llaves; los pasos de Meta pasan a "lo que hace la clínica" y se cargan en la app |
| `tests/.../Infrastructure/ApiFactory.cs`, `FakeMetaHandler.cs`, `WhatsAppKit.cs`, `FakeMessageChannel.cs` | Configuración por clínica; Meta falso que distingue el número de cada clínica |
| `tests/.../Integration/MessagingTests.cs`, `WhatsAppTests.cs`, `ContingencyTests.cs`, `MessageTemplatesTests.cs` | Configuración desde la base en lugar de `Messaging:*` |
| `docs/pruebas.md` | Las pruebas nuevas |

## 3. Entidades

### `InstitutionEmailSettings` → tabla `institution_email_settings`

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `InstitutionId` | `Guid` | `uuid` PK, FK → `institutions` (cascade) | Una por clínica. `ITenantEntity`. |
| `Mode` | `string` | `varchar(12)` | `plataforma` (por defecto), `smtp` o `apagado` (`CHECK`) |
| `SmtpHost` | `string` | `varchar(200)` | Obligatorio con `smtp` |
| `SmtpPort` | `int` | `integer` | 1 a 65535. `465`: TLS directo; otro: STARTTLS (como hoy). |
| `SmtpUsername` | `string` | `varchar(200)` | |
| `SmtpPasswordProtected` | `string?` | `text` null | Cifrado (D1). Nunca se devuelve. |
| `FromAddress` | `string` | `varchar(254)` | Remitente con `smtp`. Con `plataforma`, sale el de VALO. |
| `FromName` | `string` | `varchar(120)` | Vacío: el nombre de la clínica |
| `ReplyTo` | `string` | `varchar(254)` | "Responder a"; con `plataforma`, por defecto el correo de la clínica |
| `UpdatedAt` | `DateTime` | `timestamptz` | |
| `UpdatedByUserId` | `Guid?` | `uuid` FK → `users` (set null) | |

### `InstitutionWhatsAppSettings` → tabla `institution_whatsapp_settings`

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `InstitutionId` | `Guid` | `uuid` PK, FK → `institutions` (cascade) | `ITenantEntity` |
| `Active` | `bool` | `boolean` | Apagado: los avisos salen por correo (D6) |
| `ApiVersion` | `string` | `varchar(10)` | Por defecto, la del servidor (`v25.0`) |
| `PhoneNumberId` | `string` | `varchar(40)` | Único entre clínicas: un número no se carga en dos clínicas |
| `BusinessAccountId` | `string` | `varchar(40)` | WABA |
| `AccessTokenProtected` | `string?` | `text` null | Cifrado |
| `AppSecretProtected` | `string?` | `text` null | Cifrado. Valida la firma del webhook de esta clínica. |
| `VerifyTokenProtected` | `string?` | `text` null | Cifrado. Lo genera la app al guardar por primera vez. |
| `WebhookKey` | `string` | `varchar(40)` | Único. Aleatorio, lo genera la app (D3). |
| `LastWebhookAt` | `DateTime?` | `timestamptz` null | Último evento de Meta (hoy está en memoria del proceso) |
| `UpdatedAt` | `DateTime` | `timestamptz` | |
| `UpdatedByUserId` | `Guid?` | `uuid` FK → `users` (set null) | |

## 4. Migración `MensajeriaPorClinica`

1. Crea las dos tablas.
2. Cada clínica recibe su fila de correo en `plataforma`.
3. La copia desde el `.env` (D7) **no** va en la migración, porque los secretos se cifran con las llaves del servidor: la hace `ChannelSettingsImport` al arrancar, una sola vez.

## 5. Endpoints

| Endpoint | Permiso | Qué hace |
|---|---|---|
| `GET /messaging/settings` (nuevo) | `administracion` | La configuración de la clínica. Sin secretos: `{ hasPassword, passwordHint: "…a1b2" }` y lo mismo para el token y la clave secreta. Trae la URL del webhook y el token de verificación **una sola vez**, para pegarlos en Meta. |
| `PUT /messaging/settings/email` (nuevo) | `administracion` | Modo y datos del correo. Un secreto vacío conserva el anterior. |
| `PUT /messaging/settings/whatsapp` (nuevo) | `administracion` | Datos de WhatsApp. Antes de guardar, consulta el número en Meta: si el token no sirve, `400` con el error de Meta. |
| `POST /messaging/settings/whatsapp/verify-token` (nuevo) | `administracion` | Genera otro token de verificación (para volver a conectar el webhook) |
| `GET /messaging/status`, `POST /messaging/test` | Como hoy | De la clínica de la sesión |
| `POST /messaging/templates/whatsapp/sync` | Como hoy | Con la WABA de la clínica |
| `GET`, `POST /messaging/webhooks/whatsapp/{clave}` (nuevo) | Sin sesión | El webhook de una clínica (D3). Clave desconocida: `404`. |
| `GET`, `POST /messaging/webhooks/whatsapp` | Sin sesión | Sigue para la clínica copiada del `.env` (D7) |

## 6. Pruebas

- **Dos clínicas con WhatsApp:**
  - cada aviso sale con el número y el token de su clínica;
  - el webhook de A con la firma de B, `401`;
  - el estado de un mensaje de A no cambia nada de B.
- **Correo:**
  - con `smtp`, sale por el SMTP de la clínica;
  - con `plataforma`, sale de VALO con el nombre y el "Responder a" de la clínica;
  - los correos al personal salen siempre con el de la plataforma (D4).
- **Secretos:**
  - la respuesta nunca los trae;
  - en la base están cifrados (la columna no contiene el texto);
  - guardar sin el secreto conserva el anterior.
- **Sin configurar (D6):** sin WhatsApp, el aviso sale por correo; sin ningún canal, no se registra.
- **Copia del `.env` (D7):** con `WHATSAPP_*`, la clínica existente queda configurada; al arrancar otra vez no se repite.
- **Permisos:** sin `administracion`, `403`.
- **Plantillas:** la sincronización de A consulta solo la WABA de A.
- **Regresión:** las pruebas de mensajería de MSG-01 a MSG-03 pasan con la configuración desde la base.

## 7. Al terminar

- Commit "mensajería por clínica (MC-04)", con el plan del front de la pantalla de configuración.
- Actualizar `documentacion/proceso-despliegue-prod.md` § 3.3, que deja de tener los datos de cada clínica.
- Marcar este plan como implementado y, con MC-01 a MC-03 hechos, cerrar la multi-clínica (MC-00 § Planes).

## 8. Implementación

**Commit:** "mensajería por clínica (MC-04)". Migración `MensajeriaPorClinica`.

**Cambios respecto de lo aprobado:**
- **El modo del servidor:** `Messaging:WhatsApp:Provider` ya no enciende ni apaga WhatsApp: `log` es el modo de desarrollo (D10) y cualquier otro valor (`cloud` o vacío) deja que cada clínica envíe con su cuenta. `Messaging:Email:Provider` es el correo de la plataforma (`smtp`, `log` o vacío). Los dos canales se registran siempre; cada mensaje lleva en `SendContext` el correo (`EmailSender`) y la cuenta de Meta (`WhatsAppAccount`) de su clínica, y sin el del canal falla sin reintentos. `ApiVersion` tiene `v25.0` por defecto; el servidor ya no exige los datos de WhatsApp para arrancar.
- **`ChannelSettingsProvider`** lee la configuración de la clínica una vez por scope (una petición, o una vuelta del despachador por clínica), sin caché entre peticiones: es una lectura por clave primaria y así un cambio se aplica en el acto.
- **D7, la copia del `.env`:** se copia a la clínica de `Seed:InstitutionSlug` (o la primera) solo si tienen `PhoneNumberId`, `BusinessAccountId` y `AccessToken`, y queda **activa solo si el servidor tenía WhatsApp encendido** (`cloud`, o `log` en desarrollo): con el proveedor vacío se copia apagada, para no empezar a enviar lo que antes no salía. La URL del webhook sin clave sigue validando con `AppSecret` y `VerifyToken` del `.env`, y registra el último evento en la clínica del número del `.env`.
- **D3, la URL del webhook:** `GET /messaging/settings` la trae siempre (armada con el esquema y el host que llegan por nginx); el **token de verificación** solo en la respuesta del primer guardado y de `POST …/verify-token`.
- **D8, las llaves:** en el contenedor, `/app/data/keys` (volumen `clinicapp-keys`), igual que los adjuntos, en lugar de `/var/lib/clinicapp/keys`. Sin `DataProtection:KeysPath` (desarrollo), la carpeta por defecto del usuario.
- **El correo de la clínica:** "correo de la plataforma" no se puede elegir si el servidor no lo tiene (`400` en `mode`). Con el de la plataforma, el remitente es el del servidor con el nombre que elija la clínica (o su nombre) y "Responder a" el que elija (o el correo de su perfil).
- **Un número en dos clínicas:** `409` en `phoneNumberId` (además del índice único).
- **El estado (`GET /messaging/status`):** el proveedor de cada canal es el de la clínica: `log`, `smtp` o `cloud`, o vacío sin configurar. El "último evento de Meta" se guarda en `institution_whatsapp_settings.last_webhook_at` (ya no en la memoria del proceso).
- **La sincronización de plantillas:** `POST /messaging/templates/whatsapp/sync` responde `409` "WhatsApp no está configurado en esta clínica"; la diaria se salta las clínicas sin WhatsApp.
- **Desarrollo:** `appsettings.Development.json` trae una cuenta de prueba (ids numéricos y token `solo-desarrollo`) que la copia de D7 le da a la clínica de desarrollo; con `log` no sale nada.

**Migración:** las dos tablas; cada clínica recibe su fila de correo en `plataforma`. Se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después): subir, bajar y volver a subir.

**Pruebas:** back 606 (`MessagingSettingsTests` y `MultiClinicMessagingTests` nuevas, con `ClinicMessagingKit`; el canal de correo falso guarda con qué se envió cada mensaje y el Meta falso rechaza tokens a pedido; ajustadas la prueba de contingencia sin WhatsApp, las de la configuración y las del correo).
