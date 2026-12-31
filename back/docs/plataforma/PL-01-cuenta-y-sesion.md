# PL-01: la cuenta y la sesión de plataforma

- **Estado:** 📝 Sin implementar. Decisiones P5, P6, P7 y P12 aprobadas el 2026-12-28.
- **Responsable:** Jorge Flores.
- **Depende de:** PL-00.

## Objetivo

- Que exista una cuenta de plataforma, separada de las clínicas, que solo entra por `plataforma.midominio.com`.
- Que la plataforma tenga sus propios correos, editables, antes de que exista cualquier clínica.

## 1. Datos

**`platform_admins`** (no es de una clínica, no pasa por el filtro global):

| Columna | Tipo | Notas |
|---|---|---|
| `user_id` | `uuid` PK, FK `users` | |
| `active` | `bool` | Para quitar el permiso sin borrar la cuenta |
| `created_at` | `timestamptz` | |
| `created_by_user_id` | `uuid` null | Quién la invitó. `null` para la primera (§ 4). |

**`refresh_tokens.institution_id`** pasa a ser opcional: `null` es una sesión de plataforma. Al renovar, el token nuevo sigue siendo de plataforma.

**`platform_emails`**, la cola de los correos de la plataforma:

| Columna | Notas |
|---|---|
| `id`, `type` | Uno de los tipos de § 5 |
| `user_id` null, `clinic_request_id` null | El destinatario, si es una cuenta o una solicitud |
| `recipient`, `subject`, `body` | Ya armados con sus valores. Se guardan completos, como en `outbound_messages`. |
| `status`, `attempts`, `last_error`, `next_attempt_at`, `sent_at`, `created_at` | Los mismos estados (`pendiente`, `enviada`, `fallida`) y reintentos que `outbound_messages` |

`clinic_request_id` se agrega como FK en PL-04, cuando exista la tabla.

**`platform_email_templates`:** el texto vigente de cada tipo. Lleva `type` (PK), `subject`, `body`, `updated_at` y `updated_by_user_id`. Se siembra con los textos originales, que viven en el código (`PlatformEmailSeed`).

**`platform_email_template_versions`:** cada versión anterior. Lleva `id`, `type`, `subject`, `body`, `created_at` y `created_by_user_id`.

## 2. La separación por dirección (P7)

nginx agrega a cada pedido el encabezado `X-ClinicApp-Surface`:
- **`clinicas`** en el bloque de la app;
- **`plataforma`** en el de la plataforma.

Como usa `proxy_set_header`, reemplaza cualquier valor que mande el navegador.

- **`SurfaceContext`** (nuevo, en `Common/`) lee el encabezado:
  - sin encabezado, toma `Platform:DefaultSurface`, que en desarrollo es `auto` (§ 7);
  - en producción, un pedido sin encabezado se trata como `clinicas`.
- **Los endpoints de plataforma** exigen las dos cosas:
  - la sesión de plataforma (`[RequirePlatform]`, § 3);
  - que el pedido llegue por la superficie `plataforma`.

  Si falta cualquiera, responden `404`, no `403`, para no revelar que la ruta existe.
- **El interruptor `Platform:Enabled`** (`PLATFORM_ENABLED` en el `.env`, `true` por defecto): con `false`, todo `/api/platform/*` y el login de plataforma responden `404`. Es la segunda capa detrás de apagar el bloque de nginx (`documentacion/proceso-despliegue-back.md` § 10).

## 3. El login y la sesión

**Por la superficie `clinicas`, el login no cambia para el personal.**
- **Una cuenta de plataforma que entra por la app de las clínicas** recibe **el mismo `401` "Correo o contraseña incorrectos"** que una contraseña equivocada, con el mismo tiempo de respuesta. No se dice que es una cuenta de plataforma.

**Por la superficie `plataforma`:**
- **Solo entran las cuentas activas en `platform_admins`.** Cualquier otra recibe el mismo `401` de una contraseña equivocada.
- **Con el segundo factor (PL-02):** después de la contraseña, la API devuelve un pase corto y pide el código. Hasta PL-02, entra con la contraseña. PL-02 tiene que estar antes de salir a producción.
- **El token de acceso** lleva `user_id`, `email`, `name` y el claim nuevo `platform`. No lleva `institution_id`, rol, módulos, alcance ni sedes.
- **La cookie de renovación** es la misma (`clinicapp_refresh`, `httpOnly`, ruta `/api/auth`), pero el navegador la guarda aparte para cada dominio. Una sesión de clínica y una de plataforma nunca comparten cookie.
- **Funcionan igual que para el personal:** `/auth/refresh`, `/auth/logout`, `/auth/me` (devuelve `platform: true` y ninguna clínica), "Mi perfil", recuperar y restablecer la contraseña. Los enlaces de recuperación y de invitación de una cuenta de plataforma apuntan a la plataforma (`Platform:BaseUrl`, `PLATFORM_URL`).

**`[RequirePlatform]`** (nuevo, junto a `ModuleAuthorization`): exige el claim `platform` y la superficie `plataforma`.

**Una sesión de plataforma en un endpoint de clínica** responde `403`: no tiene clínica ni módulos. Hay que revisar que `TenantContext` sin clínica nunca devuelva datos. Hoy `HasInstitution` es `false` y los filtros globales comparan con `Guid.Empty`. Una prueba recorre todos los controladores de clínica con una sesión de plataforma.

## 4. Las cuentas de plataforma

**La primera (P6), con `SEED_PLATFORM_EMAIL`** (`Seed:PlatformEmail`), en cualquier entorno:
- Si la cuenta no existe, la API la crea **sin contraseña** (`PasswordSetAt = null`, como una invitación), la agrega a `platform_admins` y encola la invitación (§ 5) con el enlace de `AccountTokens.CreatePasswordLinkAsync` (72 horas).
- **Si el correo de la plataforma no está configurado** (`Messaging:Email:Provider`), no la crea y deja un error en el log.
- **Si el correo ya es personal de alguna clínica,** no la crea y deja un error en el log.
- **Si ya existe** y no eligió su contraseña, no hace nada: el enlace se vuelve a pedir con "Recuperar contraseña" en la plataforma.
- **La variable se puede borrar** del `.env` después del primer ingreso.

**Las demás:**

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/admins` | Lista: nombre, correo, activa, si eligió su contraseña, si configuró el segundo factor (PL-02) y su último ingreso. |
| `POST /api/platform/admins` | `{ email, name }`. Crea la cuenta sin contraseña y envía la invitación. Si el correo ya tiene una cuenta, la agrega a `platform_admins` y le avisa. |
| `PATCH /api/platform/admins/{userId}` | `{ active }`. Al desactivarla, se cierran sus sesiones. Una cuenta no se puede desactivar a sí misma, ni se puede desactivar la última activa (`409`). |

## 5. Separar la plataforma de las clínicas (P5)

Una cuenta de plataforma no puede tener una ficha en ninguna clínica, ni al revés. La base no lo puede exigir con una restricción (son dos tablas), así que lo controla la API en los cuatro lugares donde se podría crear la mezcla:

| Dónde | Qué pasa |
|---|---|
| El admin de una clínica crea o invita a un usuario (`POST /users`, y la cuenta desde una solicitud de acceso) con el correo de una cuenta de plataforma | `400` en `email`: "No se puede usar este correo. Usa otro." No dice por qué. |
| Una solicitud de acceso con el correo de una cuenta de plataforma | Se responde `202`, como a todas, pero no se guarda. |
| VALO aprueba una solicitud de clínica cuyo admin es una cuenta de plataforma (PL-04) | `409`: "El correo del administrador es de una cuenta de plataforma. Pide otro correo." |
| Se invita una cuenta de plataforma con un correo que ya es personal de una clínica | `409`: "Ese correo ya es personal de una clínica. Usa otro." |

**El soporte dentro de una clínica** se da con otra cuenta, con otro correo, que el admin de la clínica invita como a cualquier usuario.

## 6. Los correos de la plataforma (P12)

**Los tipos:**

| Tipo | Cuándo | Variables obligatorias | Fase |
|---|---|---|---|
| `invitacion_plataforma` | Una cuenta de plataforma nueva | `[enlace]`, `[vigencia]` | PL-01 |
| `recuperacion_plataforma` | Recuperar la contraseña desde la plataforma | `[enlace]`, `[vigencia]` | PL-01 |
| `verificar_solicitud` | Se envía una solicitud de clínica | `[enlace]`, `[vigencia]` | PL-04 |
| `aviso_solicitud` | A las cuentas de plataforma, al verificarse una solicitud | `[enlace]` | PL-04 |
| `clinica_aprobada` | Al admin de la clínica nueva, con la invitación | `[enlace]`, `[vigencia]`, `[código de la clínica]` | PL-04 |
| `agregado_a_clinica` | Al admin que ya tenía cuenta | `[código de la clínica]` | PL-04 |
| `solicitud_rechazada` | Al rechazar | `[motivo]` | PL-04 |
| `textos_actualizados` | A los admins de las clínicas, en cada versión nueva de los textos legales | `[enlace]` | PL-03 |

Todos pueden usar además `[nombre]` y `[nombre de la clínica]`. Cada fase siembra los suyos.

**Las reglas de la edición:**
- Se usa el mismo `TemplateRenderer` de las plantillas de las clínicas. Los valores de las variables se escapan, así que un nombre de clínica escrito por el solicitante no puede meter HTML en el correo.
- **No se puede guardar un texto sin sus variables obligatorias,** ni con una variable que ese tipo no admite (`400`, con la variable).
- **Cada vez que se guarda,** el texto anterior pasa a `platform_email_template_versions`.

**Endpoints (`[RequirePlatform]`):**

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/email-templates` | Los tipos con su texto vigente y sus variables. |
| `PUT /api/platform/email-templates/{type}` | `{ subject, body }` |
| `GET /api/platform/email-templates/{type}/versions` | El histórico, con quién y cuándo. |
| `POST /api/platform/email-templates/{type}/restore` | `{ versionId }`, o `{ original: true }` para el texto del código. Guarda el actual como versión. |
| `POST /api/platform/email-templates/{type}/preview` | `{ subject, body }` → el correo armado con valores de ejemplo, sin guardar. |
| `POST /api/platform/email-templates/{type}/test` | Envía una prueba al correo de la cuenta que la pide. Usa el límite `MessagingTest`. |

**El envío:** `MessageDispatcher` procesa también `platform_emails`, siempre con el SMTP de la plataforma (MC-04 D4), sin fijar ninguna clínica. Si el correo de la plataforma no está configurado, quedan `fallida` con el error.

## 7. Configuración nueva

| Variable del `.env` | Configuración | Para qué |
|---|---|---|
| `PLATFORM_URL` | `Platform:BaseUrl` y `Cors:AllowedOrigins:1` | La dirección de la plataforma: los enlaces de sus correos y su origen en CORS |
| `PLATFORM_ENABLED` | `Platform:Enabled` | El interruptor de § 2 (`true` por defecto) |
| `SEED_PLATFORM_EMAIL` | `Seed:PlatformEmail` | La primera cuenta (§ 4) |
| — | `Platform:DefaultSurface` | La superficie sin encabezado: `clinicas` en producción; en desarrollo, `auto`, que la deduce del `Origin` (`http://localhost:5174` es la plataforma) |

**En desarrollo:** se suma la cuenta `plataforma@clinica.com` / `plataforma123`, creada por `UserSeeder` solo en desarrollo, sin segundo factor obligatorio, para las pruebas E2E.

## 8. Pruebas

- La cuenta de plataforma entra por la plataforma y no por la app, con el mismo `401` y el mismo tiempo que una contraseña equivocada.
- Una cuenta de clínica no entra por la plataforma.
- **Cada endpoint de clínica** responde `403` a una sesión de plataforma.
- **Cada endpoint de plataforma** responde `404`:
  - a una sesión de clínica;
  - sin el encabezado de la plataforma;
  - con `Platform:Enabled=false`.
- El encabezado `X-ClinicApp-Surface` que manda el cliente no sirve en producción sin nginx: se toma `clinicas`.
- La renovación de una sesión de plataforma sigue siendo de plataforma.
- `SEED_PLATFORM_EMAIL`:
  - crea la cuenta sin contraseña y encola la invitación;
  - sin correo de la plataforma, no la crea;
  - con un correo que es personal de una clínica, no la crea.
- Los cuatro controles de § 5.
- Invitar y desactivar cuentas de plataforma, incluida la última activa.
- Los correos:
  - no se guardan sin sus variables obligatorias;
  - el histórico y "restaurar", a una versión anterior y al original;
  - la vista previa;
  - los valores de las variables se escapan.
- `platform_emails` se envía con el SMTP de la plataforma y reintenta como `outbound_messages`.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** la cuenta y la sesión de plataforma, la superficie y los correos de la plataforma.
- **`endpoints-api.md`:** la sección nueva "Plataforma".
- **`pruebas.md`:** las pruebas nuevas.
