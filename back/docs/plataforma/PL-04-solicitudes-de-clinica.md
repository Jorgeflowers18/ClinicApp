# PL-04: las solicitudes de clínica

- **Estado:** ⏸ **En pausa desde el 2027-01-02** (P18): sin correo no se puede verificar a quien envía una solicitud. Mientras tanto, VALO crea las clínicas desde la plataforma (PL-05). Se retoma cuando haya un servicio de correo; lo que sigue queda como estaba aprobado el 2026-12-28 (P1 a P4, P13, P13b y P14).
- **Al retomarla:** sumar antes los correos editables de la plataforma (P12: `platform_emails`, `platform_email_templates` y sus versiones, que salieron de PL-01), y que la aprobación use el mismo servicio de creación de PL-05.
- **Responsable:** Jorge Flores.
- **Depende de:** el correo de la plataforma, PL-01, PL-03 (los textos legales que se aceptan) y PL-05 (la creación de la clínica).

## Objetivo

El formulario público "Registrar mi clínica", la verificación del correo y la revisión de VALO, hasta que la clínica queda creada con su admin invitado.

## 1. Datos

**`clinic_requests`** (no es de una clínica, no pasa por el filtro global):

| Columna | Tipo | Notas |
|---|---|---|
| `id` | `uuid` PK | |
| `status` | `varchar(16)` | `sin_verificar`, `vencida`, `pendiente`, `aprobada`, `rechazada` o `cerrada` (`CHECK`) |
| `closed_reason` | `varchar(30)` | Con `vencida`: `sin_verificar`. Con `cerrada`: `sin_respuesta`, `duplicada` u `otro` (`CHECK`). |
| `review_note` | `varchar(500)` | El motivo del rechazo (va en el correo al cliente) o la nota del cierre |
| `clinic_name` | `varchar(120)` | |
| `requested_slug` | `varchar(40)` | El código que propone el cliente |
| `time_zone` | `varchar(64)` | |
| `city` | `varchar(80)` | |
| `phone` | `varchar(30)` | |
| `ruc` | `varchar(13)` | Vacío si no lo dio |
| `admin_first_name`, `admin_last_name` | `varchar(80)` | |
| `admin_email` | `varchar(254)` | En minúsculas. Índice único parcial entre las abiertas (`sin_verificar` y `pendiente`). |
| `message` | `varchar(1000)` | |
| `verification_token_hash` | `varchar(64)` null | SHA-256. Se borra cuando la solicitud deja de estar `sin_verificar`. |
| `verification_expires_at` | `timestamptz` null | 72 horas desde el último envío |
| `verified_at` | `timestamptz` null | |
| `verification_sends`, `last_verification_sent_at` | `int`, `timestamptz` null | Para el límite por destinatario (§ 3) |
| `request_ip_hash` | `varchar(64)` | El hash de la IP del envío (§ 4) |
| `platform_ip_match_user_id` | `uuid` null | La cuenta de plataforma con la misma IP, si coincide (§ 4) |
| `reviewed_at`, `reviewed_by_user_id` | null | |
| `institution_id` | `uuid` null, FK `institutions` | La clínica creada al aprobar |
| `created_at`, `updated_at` | `timestamptz` | |

**`platform_login_ips`:** `user_id`, `ip_hash` y `last_seen_at` (PK `user_id` + `ip_hash`). Se actualiza en cada login y renovación de una cuenta de plataforma. Las filas de más de 90 días se borran.

**`platform_emails.clinic_request_id`** pasa a ser FK de `clinic_requests`.

## 2. El formulario y la verificación

| Endpoint | Qué hace |
|---|---|
| `POST /api/auth/clinic-requests` | Sin sesión, por la superficie `clinicas`. Valida, guarda y encola `verificar_solicitud`. Responde **siempre `202`**, salvo datos inválidos. |
| `POST /api/auth/clinic-requests/verify` | `{ token }`. Pasa la solicitud a `pendiente`, revisa la IP (§ 4) y encola `aviso_solicitud` a cada cuenta de plataforma activa. `204`, o `400` "El enlace no es válido o ya expiró". |

**El cuerpo de `POST /api/auth/clinic-requests`:**

| Campo | Regla |
|---|---|
| `clinicName` | Obligatorio, hasta 120 caracteres |
| `slug` | Obligatorio. `^[a-z0-9]+(-[a-z0-9]+)*$`, de 3 a 40 caracteres, igual que `institutions.slug`. No puede ser un código reservado (§ 5): si lo es, es un error de formato como cualquier otro, sin decir que está reservado. |
| `timeZone` | Por defecto `America/Guayaquil`. Solo `America/Guayaquil` o `America/Galapagos`. |
| `city`, `phone` | Obligatorios |
| `ruc` | Opcional. Si viene: 13 dígitos. Solo se valida el formato. |
| `adminFirstName`, `adminLastName`, `adminEmail` | Obligatorios. El correo, con el mismo formato que el resto de la app. |
| `message` | Opcional, hasta 1000 caracteres |
| `acceptedDocumentIds` | Los `id` de las versiones que se le mostraron (`GET /api/legal/current`). Tienen que ser las vigentes de los dos tipos; si no, `400` en `acceptedDocumentIds` ("Los términos cambiaron, vuelve a leerlos"). |
| `website` | **El campo trampa** (§ 3). Tiene que venir vacío. |

**Qué pasa al guardar:**
- **Si el correo ya tiene una solicitud `sin_verificar`:** se actualizan sus datos, se genera un token nuevo (el anterior deja de valer) y se reenvía el enlace, dentro del límite de § 3. Las 72 horas cuentan desde ese envío.
- **Si ya tiene una `pendiente`:** se actualizan sus datos y no se envía nada. VALO ve la versión nueva.
- **Si no tiene ninguna abierta:** se crea una nueva, aunque haya tenido otras vencidas, rechazadas o cerradas.
- **En los tres casos,** se guarda la aceptación de los textos en `legal_acceptances` (PL-03).
- **Si el correo es de una cuenta de plataforma:** se responde `202` y no se guarda nada.

**Una tarea programada** (la misma que limpia `platform_login_ips`) pasa a `vencida`, con `closed_reason = sin_verificar`, las solicitudes `sin_verificar` cuyo enlace venció, y borra su token.

## 3. Las barreras del formulario (P13)

| Barrera | Cómo |
|---|---|
| **Límite por IP** | Una política nueva, `RateLimits.ClinicRequest`: 5 envíos por hora por IP para `POST /api/auth/clinic-requests`. La verificación usa `RateLimits.Auth`. |
| **Una solicitud abierta por correo** | El índice único parcial de `admin_email` y la actualización de § 2 |
| **Límite por destinatario** | El enlace se reenvía como máximo una vez cada 10 minutos y 5 veces cada 24 horas al mismo correo. Pasado eso, se actualizan los datos, pero no se envía. |
| **Campo trampa** | `website`, oculto en el formulario. Si viene con algo, se responde `202` y no se guarda nada. |
| **Misma respuesta** | `202` exista o no el correo, el código o la solicitud. La verificación da el mismo `400` para un token que no existe, que venció o que ya se usó. |

## 4. Una cuenta de plataforma no se aprueba su propia clínica (P13b)

**Cómo funciona:**
1. **Las IP no se guardan tal cual,** sino como `HMAC-SHA256(ip, clave)`. La clave se deriva de `SecretProtector` y nunca sale del servidor, así que con la base sola no se pueden recuperar las IP.
2. **Cada login y renovación de una cuenta de plataforma** guarda el hash de su IP en `platform_login_ips`.
3. **Al verificar una solicitud,** su `request_ip_hash` se compara con los de los últimos 90 días. Si coincide con una cuenta de plataforma, se guarda en `platform_ip_match_user_id`.
4. **En la plataforma,** esa solicitud aparece marcada: "Se envió desde una IP usada por una cuenta de plataforma".
5. **Esa cuenta no la puede aprobar:** `403` "Otra cuenta de plataforma tiene que revisar esta solicitud". Sí la puede rechazar o cerrar.
6. **Si no hay otra cuenta de plataforma activa,** la solicitud queda pendiente hasta que la haya.

**Por qué marca y no rechaza:** la IP es una señal, no una prueba.
- **Falsos positivos:** una clínica puede compartir la IP con VALO (el mismo edificio, el mismo wifi o la misma operadora móvil).
- **Falsos negativos:** quien quiera saltarse el control puede usar otra red.

Por eso no se rechaza sola. Se exige que la revise otra persona, y todo queda en el registro de acciones (PL-05).

## 5. La revisión en la plataforma

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/clinic-requests` | Lista paginada. Filtro por estado (por defecto `pendiente`) y búsqueda por clínica o correo. Cada fila muestra si está marcada por IP. |
| `GET /api/platform/clinic-requests/{id}` | El detalle, con las versiones legales que aceptó, la marca de IP y si el correo del admin ya tiene cuenta. |
| `POST /api/platform/clinic-requests/{id}/approve` | `{ name?, slug?, timeZone? }`. Ver abajo. |
| `POST /api/platform/clinic-requests/{id}/reject` | `{ reason }`, obligatorio. Encola `solicitud_rechazada` con el motivo. |
| `POST /api/platform/clinic-requests/{id}/close` | `{ closedReason, note }` (`sin_respuesta`, `duplicada` u `otro`). Sin correo al cliente. |

**La aprobación, en una sola transacción:**
1. **Comprueba:**
   - que la solicitud siga `pendiente` (si no, `409`);
   - que el código no exista ni esté reservado (`409` en `slug`);
   - que la cuenta que aprueba no sea la marcada por IP (`403`);
   - que el correo del admin no sea de una cuenta de plataforma (`409`, PL-01 § 5).
2. **Crea la clínica** con `InstitutionProvisioning.CreateAsync` y le copia el teléfono, la ciudad (en la dirección) y el RUC de la solicitud.
3. **El admin:**
   - **si su correo no tiene cuenta:** la crea sin contraseña, con su ficha de admin, y encola `clinica_aprobada` con el enlace (72 horas, `AccountTokens.CreatePasswordLinkAsync`);
   - **si ya tiene cuenta:** le agrega la ficha de admin y encola `agregado_a_clinica`.
4. **Guarda** la aceptación de los textos del admin con su `user_id` y su `institution_id`, a partir de la de la solicitud.
5. **Marca la solicitud** `aprobada`, con `institution_id`, y deja el registro de acciones.
6. **Responde** `201` `{ institutionId, slug }`.

**Los códigos reservados** (`ReservedSlugs`): `admin`, `api`, `app`, `demo`, `login`, `plataforma`, `prueba`, `soporte`, `valo` y `www`. La clínica `demo` de desarrollo existe porque la crea el seeder de desarrollo, no una solicitud.

## 6. Pruebas

- **El formulario:**
  - responde `202` en todos los casos;
  - guarda la aceptación de los textos;
  - rechaza textos que no son los vigentes.
- **Las barreras:**
  - el límite por IP;
  - el límite por destinatario;
  - el campo trampa;
  - la actualización de una solicitud abierta;
  - una solicitud nueva después de una vencida.
- **La verificación:**
  - un token vale una vez;
  - vence a las 72 horas;
  - un token viejo no sirve después de un reenvío;
  - la tarea pasa a `vencida` las que vencen.
- **El aviso a las cuentas de plataforma.**
- **La IP:**
  - la marca se pone al verificar;
  - la cuenta marcada no puede aprobar y otra sí;
  - la base no guarda la IP en claro.
- **La aprobación:**
  - crea la clínica completa (sede, roles, plantillas, correo);
  - el admin nuevo y el admin con cuenta existente;
  - el código repetido y el reservado;
  - una solicitud que ya no está pendiente;
  - el correo de una cuenta de plataforma;
  - si algo falla, no queda nada a medias.
- **El rechazo y el cierre,** con su correo y sin él.
- **El admin de la clínica nueva** elige su contraseña, entra y ve solo su clínica.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** las solicitudes de clínica y sus estados.
- **`endpoints-api.md`:** los endpoints nuevos.
- **`pruebas.md`:** las pruebas nuevas.
