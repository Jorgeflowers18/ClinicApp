# Backlog de la plataforma: registro de clínicas y cuenta de plataforma

- **Estado:** 📝 En revisión. Revisado el 2026-12-28 dos veces: todas las decisiones están aprobadas salvo P10, que cambió a unificar las migraciones y falta confirmarla (§ 5.1).
- **Responsable:** Jorge Flores.
- **Reemplaza:** la decisión provisional **C15** de la multi-clínica ("crear clínicas por configuración al arrancar, sin pantalla"), el ítem 20.1 de [`backlog/backlog.md`](../backlog/backlog.md) y la línea "El rol de plataforma" de [`back/backlog.md`](../back/backlog.md) § Multi-clínica.
- **Al aprobarse:** este documento se divide en los planes de cada carpeta (§ 13) y se borra.

## 1. Objetivo

Que ClinicApp salga a producción con el flujo definitivo para sumar clínicas, sin crearlas a mano en el servidor:

1. Una clínica nueva **solicita** su alta desde un formulario público.
2. VALO, el dueño de la plataforma, **revisa y aprueba** la solicitud desde su propia pantalla.
3. Al aprobarla, la clínica queda lista y su administrador recibe un **enlace por correo** para elegir su contraseña.
4. Desde ahí, el administrador crea a su personal como ya se hace hoy, desde Administración y Accesos.

El servidor de producción ya no lleva variables para crear clínicas ni administradores de clínica (P11). Lleva una sola, para la primera cuenta de plataforma, y se usa una vez (P6).

## 2. Por qué hace falta

Hoy la única forma de crear una clínica son las variables `SEED_INSTITUTION_*` y `SEED_ADMIN_*` del `.env`, que se leen al arrancar la API ([`InstitutionSeeder.cs`](../back/src/ClinicApp.Api/Modules/Institution/InstitutionSeeder.cs) y [`UserSeeder.cs`](../back/src/ClinicApp.Api/Modules/Auth/UserSeeder.cs)). Esto tiene tres problemas:

- **Cada cliente nuevo requiere editar el servidor y reiniciar la API.**
- **La contraseña del administrador queda escrita en el `.env`** hasta que alguien la borra a mano.
- **Nadie puede desactivar una clínica sin entrar a la base de datos**, aunque el sistema ya lo soporta (decisión C13).

## 3. Lo que ya existe y se reutiliza

| Pieza | Dónde | Para qué sirve aquí |
|---|---|---|
| Crear una clínica completa | `InstitutionProvisioning.CreateAsync` | Crea la clínica con su sede principal, los 4 roles de sistema, las plantillas de mensajes y el correo de la plataforma. La aprobación solo tiene que llamarla. |
| Clínica activa o inactiva | `institutions.active`, `SessionInstitutions` | El login ya no deja entrar a una clínica inactiva, y sus datos no se borran (C13). |
| Cuentas globales | `users` y `staff_members` | Una persona puede estar en varias clínicas, y el login le pide elegir (plan 13). Si el admin de la clínica nueva ya tiene cuenta, solo se le agrega la ficha. |
| Enlace para elegir la contraseña | `AccountTokens.CreatePasswordLinkAsync` | La invitación del admin de la clínica nueva y la de la cuenta de plataforma. |
| Correo de la plataforma | MC-04, decisión D4 (`Messaging:Email`) | Los correos que salen antes de que exista una clínica. |
| Plantillas editables y sus variables | `TemplateRenderer` y `message_variables` (MSG-02) | Las reglas para editar los correos de la plataforma (P12): variables permitidas, vista previa y validación. |
| Solicitudes de acceso | `AccessRequestsController` y la pantalla de Solicitudes | El mismo patrón un nivel más arriba: una solicitud pública, la revisión y el enlace. |
| Límite de intentos | `RateLimits.Auth` (20 por minuto por IP) | La primera barrera del formulario público (P13). |

## 4. El flujo completo

```
Cliente                         ClinicApp                              VALO (plataforma)
───────                         ─────────                              ─────────────────
1. Lee y acepta los términos
   y llena "Registrar mi clínica" ─► guarda la solicitud "sin verificar",
                                     la aceptación de los términos (P16)
                                     y envía un enlace de verificación (72 h)
2. Abre el enlace del correo     ─► la solicitud pasa a "pendiente"  ─► 3. Recibe un aviso por correo
                                                                        4. La revisa en /plataforma
                                                                           y la aprueba (puede corregir
                                                                           el nombre o el código)
                                  ◄─ crea la clínica (InstitutionProvisioning)
                                     y la ficha de admin
5. Recibe "Tu clínica está lista"
   con el enlace para elegir
   su contraseña (72 h)
6. Entra y crea a su personal
   (Administración → Usuarios,
   o aprueba sus solicitudes de acceso)
```

- **Si no abre el enlace en 72 horas:** la solicitud pasa sola a "vencida", con el motivo "El cliente no confirmó su correo". Se conserva (P14). Si vuelve a llenar el formulario, se crea una solicitud nueva.
- **Si VALO la rechaza:** el cliente recibe un correo con el motivo.
- **Si VALO la cierra sin decidir** (por ejemplo, le escribió al cliente y no tuvo respuesta): queda "cerrada", con el motivo (P14).
- **Si el admin ya tenía cuenta** (por ejemplo, trabaja en otra clínica): no se crea otra cuenta. Se le agrega la ficha de administrador en la clínica nueva y recibe "Te agregaron a [clínica]", sin enlace de contraseña. La próxima vez que entre, elige la clínica.

## 5. Decisiones

Estados:
- ✅ aprobada;
- 🔄 ajustada con la revisión del 2026-12-28, falta confirmar el ajuste;
- ❓ a elegir;
- ⚖️ necesita asesoría legal.

| # | Decisión | Qué se hace | Estado |
|---|---|---|---|
| P1 | **Quién crea una clínica** | Solicitud pública con aprobación de VALO. | ✅ |
| P2 | **Qué pide el formulario** | **Obligatorios:** nombre de la clínica, código propuesto, ciudad, teléfono, y nombres, apellidos y correo del admin. **Con valor por defecto:** zona horaria (`America/Guayaquil`, o `America/Galapagos`). **Opcionales:** RUC (13 dígitos, solo se valida el formato) y un mensaje. **Además:** la aceptación de los términos y de la política de privacidad vigentes (P16). | ✅ |
| P3 | **Verificar el correo** | La solicitud no le llega a VALO hasta que el solicitante abre el enlace del correo. **El enlace y la solicitud sin verificar duran lo mismo: 72 horas**, el mismo plazo que ya tienen las invitaciones del personal. Al vencer, la solicitud pasa a "vencida" y se conserva (P14). Mientras esté "sin verificar", volver a enviar el formulario con el mismo correo actualiza esa solicitud y reenvía el enlace (con los límites de P13). | 🔄 |
| P4 | **El código de la clínica** (`slug`) | **No es un dominio ni un subdominio, y no toca el DNS.** Es el código corto que la clínica le da a su personal para "Solicitar acceso", y que ya existe y es obligatorio desde MC-01. Lo propone el cliente: minúsculas, números y guiones, de 3 a 40 caracteres. No se revisa en público si está libre, para no revelar qué clínicas usan la app (MC-01 D4). **Es único:** la base no deja dos clínicas con el mismo código (índice único en `institutions.slug`). Como el formulario no revela si ya está tomado, la unicidad se comprueba al aprobar: si está ocupado, VALO elige otro (la API responde `409` si se intenta guardar uno repetido). El correo de bienvenida dice el código final. Quedan reservados: `admin`, `api`, `app`, `demo`, `login`, `plataforma`, `prueba`, `soporte`, `valo` y `www`. | ✅ |
| P5 | **La cuenta de plataforma** | Es una fila en `users`, la misma tabla de todas las cuentas, con el mismo login, la misma contraseña cifrada y la misma recuperación. **No tiene el rol "admin"**: ese rol es de una clínica y vive en su ficha (`staff_members`). El permiso de plataforma vive en una tabla propia, `platform_admins`, que se gestiona desde la plataforma (invitar, desactivar). La cuenta de plataforma no puede ser personal de ninguna clínica. **Para dar soporte dentro de una clínica,** ver § 5.6. | ✅ |
| P6 | **La primera cuenta de plataforma** | Con una sola variable, `SEED_PLATFORM_EMAIL`. Al arrancar, si esa cuenta no existe, la API la crea **sin contraseña** y le envía por correo el enlace para elegirla. Ninguna contraseña se escribe en el `.env`. Si el correo de la plataforma no está configurado, no se crea y queda un error en el log. Las demás cuentas de plataforma las invita una cuenta de plataforma desde la pantalla. | ✅ |
| P7 | **Dónde vive la plataforma** | **Un subdominio propio** (`plataforma.midominio.com`), separado de la app de las clínicas. Detalle en § 5.2. | ✅ Opción B |
| P8 | **Segundo factor para la plataforma** | Obligatorio para las cuentas de plataforma: un código de 6 dígitos con una app de autenticación (TOTP, como Google Authenticator), y 10 códigos de respaldo de un solo uso. Fase PL-02, antes de salir a producción. | ✅ |
| P9 | **Desactivar y reactivar una clínica** | Se pide un motivo. Al desactivar, se cierran las sesiones de todo su personal en esa clínica; sus sesiones en otras clínicas siguen. Los datos no se borran (C13). | ✅ |
| P10 | **Sin clínica fantasma: unificar las migraciones** | Las 32 migraciones se reemplazan por **una sola migración inicial**, generada con el modelo de hoy, que crea la base desde cero ya con `institution_id`. Una base nueva **no tiene ninguna clínica**: la primera la crea la primera aprobación. Se puede hacer solo porque producción todavía no existe. Detalle y consecuencias en § 5.3. | 🔄 Falta confirmar |
| P11 | **Las variables de seed** | **Se eliminan del todo:** `SEED_INSTITUTION_*` y `SEED_ADMIN_*` salen del código, del `docker-compose.yml`, del `.env.example` y de la documentación. Además se elimina la copia única del WhatsApp del `.env` (MC-04 D7, `ChannelSettingsImport`) y sus `WHATSAPP_*`: era para un servidor que ya tuviera WhatsApp antes de MC-04, y producción todavía no existe. Quedan solo `WHATSAPP_API_VERSION` y el modo `log` de desarrollo. **El WhatsApp de cada clínica se configura solo desde la app,** y hoy esa pantalla no existe: el plan 15 es **requisito para salir a producción** (§ 12). **Cómo se prueba en desarrollo** (las cuentas y la "Clínica prueba" que hoy crea la API sola): se revisa aparte, con un script del desarrollador (§ 14). | ✅ |
| P12 | **Los correos de la plataforma** | Van en su propia cola, `platform_emails`, porque la de las clínicas exige una clínica. **Sus textos se editan desde la plataforma:** asunto y cuerpo, con las variables permitidas de cada correo, vista previa y envío de prueba. No se puede guardar un texto sin sus variables obligatorias (por ejemplo, sin `[enlace]`). Cada cambio guarda una versión, y se puede **volver a cualquier versión anterior o al texto original**. Son 6: verificar la solicitud, aviso a VALO, clínica aprobada, "te agregaron a una clínica", solicitud rechazada e invitación a la plataforma. | ✅ |
| P13 | **Abuso del formulario** | Las barreras de § 5.4. | ✅ |
| P14 | **Qué se guarda de cada solicitud** | **Ninguna solicitud se borra.** Cada una termina con su estado y su motivo: "vencida" ("El cliente no confirmó su correo", automático), "rechazada" (con el motivo que se le envía al cliente) o "cerrada" (VALO la cierra sin decidir: "Sin respuesta del cliente", "Duplicada" u "Otro", con una nota). Al terminar, se borra el token de verificación. El plazo de conservación de los datos personales se declara en la política de privacidad (P16), como pide la LOPDP. | ✅ |
| P15 | **Registro de lo que hace la plataforma** | Una tabla `platform_audit` con quién, qué, sobre qué clínica o solicitud, cuándo y el motivo. Incluye aprobar, rechazar, cerrar, desactivar, reactivar, invitar, editar un correo y publicar un texto legal. No se borra. | ✅ |
| P16 | **Términos de uso y política de privacidad** ⚖️ | **Los textos se guardan con su histórico** en `legal_documents`: cada versión es un HTML que se muestra igual en cualquier pantalla. Una versión publicada no se edita; para cambiarla se publica otra. Cada aceptación queda en `legal_acceptances`, con la versión exacta que se aceptó. Detalle en § 5.5. **El contenido** lo da VALO con asesoría legal. En la LOPDP, la clínica es la responsable de los datos de sus pacientes y VALO la encargada, así que hace falta ese acuerdo. **Al publicar una versión nueva, los admins de las clínicas existentes la aceptan al entrar** (§ 5.5). **Bloquea la salida a producción:** sin el texto, no se publica el formulario. | ✅ ⚖️ El contenido |
| P17 | **El cobro a las clínicas** | Fuera de este plan (§ 14). | ✅ Fuera de alcance |

### 5.1 Por confirmar

1. **P10:** unificar las 32 migraciones en una sola (§ 5.3). Implica que cada desarrollador vuelva a crear su base local.

Todo lo demás quedó aprobado en la revisión del 2026-12-28.

### 5.2 P7: la plataforma en su propio subdominio

**Cómo queda:**

| | App de las clínicas | Plataforma |
|---|---|---|
| **Dirección** | `clinica.midominio.com` (como hoy) | `plataforma.midominio.com` |
| **Front** | El build de hoy, **sin** las pantallas de la plataforma | Un segundo punto de entrada del mismo proyecto de Vite (`platform.html`), que reutiliza los componentes y los estilos. Cada build se publica en su propia carpeta. |
| **API** | La misma API y el mismo contenedor | La misma API |
| **nginx** | Bloquea `/api/platform/*` (responde `404`) | Solo deja pasar `/api/auth/*` y `/api/platform/*`. El resto de la API responde `404`. |
| **Sesión** | Su cookie de renovación, solo de ese dominio | Su propia cookie: el navegador no las comparte |

**Cómo sabe la API desde qué dirección llega cada pedido:**
- nginx agrega un encabezado propio, `X-ClinicApp-Surface`, con el valor `clinicas` o `plataforma`, y borra cualquiera que mande el navegador. Así nadie lo puede falsificar.
- **En el login,** una cuenta de plataforma que entra por la app de las clínicas recibe "Esta cuenta se usa en la plataforma", y una cuenta de clínica que entra por la plataforma recibe el mismo error que una contraseña incorrecta.
- **Los endpoints de plataforma** exigen la sesión de plataforma (`[RequirePlatform]`) **y** que el pedido llegue por la plataforma. Son dos barreras independientes.

**Qué hay que configurar una sola vez en el servidor:**
1. **En el DNS,** un registro `A` para `plataforma.midominio.com` que apunta a la misma IP del servidor. No hace falta uno por clínica.
2. **El certificado:** `certbot` emite el del subdominio, igual que el de la app.
3. **nginx:** un bloque `server` nuevo, con las reglas de la tabla.
4. **Opcional:** que nginx deje entrar a la plataforma solo desde ciertas IP, las de VALO. Se activa solo si VALO tiene IP fija, porque con una IP que cambia te quedarías afuera.
5. **CORS:** se agrega el origen de la plataforma como segundo origen permitido (`Cors__AllowedOrigins__1`, con una variable nueva `PLATFORM_URL`). Hoy solo está el de la app (`FRONTEND_URL`).

**En desarrollo:** dos servidores de Vite, la app en `5173` y la plataforma en `5174`, contra la misma API. Sin nginx, la API acepta los dos orígenes y toma el encabezado de la configuración de desarrollo.

**Qué se gana frente a tenerla dentro de la app:**
- Una falla de XSS en una pantalla de clínica no alcanza a la plataforma, porque el navegador separa los dos orígenes.
- El personal de las clínicas no descarga el código de la plataforma.
- Se puede limitar la plataforma por IP sin afectar a las clínicas.

### 5.3 P10: una sola migración inicial, sin clínica fantasma

**Por qué hoy aparece la clínica `demo`:** las migraciones cuentan la historia del proyecto. Primero la app era de una sola clínica. Después la migración `MultiClinica` agregó `institution_id` a **28 tablas** y, para darle una clínica a todo lo que ya existía, creó "ClinicApp Odontología" (`demo`). Como una base nueva aplica la historia completa, también pasa por ese paso y termina con esa clínica.

**La propuesta:** como producción todavía no existe, nadie necesita esa historia. Se borran las 32 migraciones y se genera **una sola**, `Inicial`, con el modelo de hoy:
- **Crea todas las tablas directamente con `institution_id`.**
- **Inserta solo los catálogos globales,** que no son de ninguna clínica: los canales de mensajes, las variables de las plantillas y las reglas de respaldo por correo.
- **No crea ninguna clínica.** Las plantillas, los roles de sistema, la sede principal y el correo de cada clínica los crea solo `InstitutionProvisioning`, al aprobar su solicitud.

**Lo que cambia en el código:**
- **Desaparece `InstitutionProfile.DemoId`,** que hoy se usa en 5 archivos del back:
  - las plantillas de mensajes dejan de sembrarse con esa clínica (`MessageTemplates.cs`);
  - en desarrollo, la clínica de prueba se crea con `InstitutionProvisioning`, como cualquier otra.
- **Las pruebas del back** (16 usos en 7 archivos): `ApiFactory` ya borra la base y la vuelve a crear con las migraciones en cada corrida. Ahora además crea la clínica de las pruebas con `InstitutionProvisioning` y deja su id a mano de las pruebas.
- **La aprobación** siempre crea una clínica nueva. Ya no hace falta "tomar la clínica inicial" ni dejarla en reserva.

**Lo que implica para el equipo:**
- **Cada desarrollador vuelve a crear su base local** (`clinicapp`) desde cero. Los datos de desarrollo son ficticios, así que no se pierde nada real. La base de pruebas y la de E2E ya se crean solas.
- **Nadie debe tener migraciones a medio hacer** en otra rama cuando se haga el cambio. Hoy no hay ninguna.
- **Se hace una sola vez, antes del primer despliegue a producción.** Después, cada cambio vuelve a ser una migración nueva, como hasta ahora.
- **Se pierde la posibilidad de "bajar" a una versión anterior de la base** con las migraciones viejas. Sin producción, no hace falta.

**Cómo se comprueba:**
- la migración nueva sobre una base vacía da el mismo esquema que las 32 de hoy (se comparan los dos esquemas con `pg_dump --schema-only`, en bases temporales que se borran al terminar);
- una base nueva no tiene ninguna fila en `institutions`;
- pasan todas las pruebas del back y del front.

**Es la fase PL-00, la primera,** porque todo lo demás se construye encima.

### 5.4 P13: cómo se protege el formulario público

Un formulario que cualquiera puede enviar sin cuenta tiene tres riesgos:
1. **Que un programa lo llene miles de veces** y llene la base de solicitudes basura.
2. **Que alguien ponga el correo de otra persona** para que le lleguen decenas de correos de ClinicApp. Eso molesta a esa persona y puede hacer que los proveedores de correo marquen como spam a todos los correos de ClinicApp, incluidas las invitaciones y las recuperaciones de contraseña.
3. **Que alguien lo use para averiguar** qué clínicas o qué correos ya están registrados.

**Las barreras:**

| Barrera | Qué hace | Contra qué riesgo |
|---|---|---|
| **Límite por IP** | Además del límite general de 20 intentos por minuto, este formulario acepta como máximo **5 envíos por hora desde la misma IP**. | 1 |
| **Una solicitud abierta por correo** | Si el mismo correo vuelve a enviar mientras su solicitud está "sin verificar" o "pendiente", se actualiza esa solicitud en vez de crear otra, como ya pasa con las solicitudes de acceso. | 1 |
| **Límite de correos por destinatario** | El enlace de verificación se reenvía como máximo **una vez cada 10 minutos y 5 veces al día** al mismo correo. Pasado eso, la API responde igual, pero no envía. | 2 |
| **Campo trampa** (*honeypot*) | Un campo oculto que una persona no ve y no llena, pero un programa sí. Si viene lleno, la solicitud se descarta sin avisar: la respuesta es la misma que la de una solicitud buena, así el programa no aprende nada. | 1 |
| **Misma respuesta siempre** | El formulario y la verificación responden igual exista o no el correo, el código o la solicitud. | 3 |
| **La aprobación de VALO** | Lo que pase todas las barreras queda "pendiente" y nunca se convierte en clínica sin que VALO la apruebe. | 1 |

**Sin captcha al principio.** Un captcha (como reCAPTCHA de Google o Turnstile de Cloudflare) depende de un servicio externo y le envía a ese servicio datos del visitante. Si aparece spam real, se agrega.

### 5.5 P16: el histórico de los textos legales

**`legal_documents`:** una fila por versión.

| Columna | Notas |
|---|---|
| `id`, `kind` | `terminos_uso` o `politica_privacidad`. Más adelante, el acuerdo de encargo de tratamiento. |
| `version` | Por ejemplo `2026-12-01` o `1.2`. Es única por tipo. |
| `title`, `content_html` | El texto en HTML. |
| `status` | `borrador`, `publicada` o `reemplazada`. Una versión publicada ya no se edita. |
| `published_at`, `published_by_user_id`, `created_at`, `updated_at` | |

**`legal_acceptances`:** quién aceptó qué versión y cuándo. Lleva `document_id`, `clinic_request_id` o `user_id`, `institution_id` (null) y `accepted_at`.

**Cómo funciona:**
- **En el formulario,** se muestra la versión publicada de cada texto, y la solicitud guarda la aceptación de esas versiones exactas.
- **En la plataforma,** `/plataforma/legales` permite escribir un borrador, verlo como se verá, publicarlo y consultar todas las versiones anteriores con quién las publicó.
- **El HTML se limpia al guardarse.** Como se muestra en páginas públicas, un HTML con un `<script>` sería una falla de XSS. La API solo deja pasar una lista de etiquetas seguras: títulos, párrafos, listas, negrita, cursiva, enlaces y tablas. Quita todo lo demás, incluidos los atributos `on…` y los enlaces `javascript:`. El front vuelve a limpiarlo antes de mostrarlo.
- **Versión nueva (aprobado):** al publicarla se puede marcar "requiere aceptación". La próxima vez que entre el admin de cada clínica, no puede seguir hasta aceptarla, y su aceptación queda en `legal_acceptances` con su clínica. El resto del personal no la ve.

### 5.6 Soporte dentro de una clínica

Una cuenta de plataforma **no puede** ser personal de una clínica (P5). Para resolver una duda de un usuario dentro de su clínica:

- **Hoy, sin programar nada:** VALO usa **otra cuenta, con otro correo** (por ejemplo `soporte@midominio.com`), y el **admin de la clínica la invita** como cualquier usuario, con el rol que decida. La clínica tiene el control: ve a esa persona en su lista de usuarios y la desactiva cuando termina el soporte. Lo que haga esa cuenta queda registrado como lo de cualquier usuario.
- **A futuro (§ 14), un "acceso de soporte":**
  - el admin de la clínica lo habilita desde Administración por un tiempo (por ejemplo, 24 horas);
  - la plataforma entra a esa clínica con permisos limitados;
  - mientras dure, se ve un aviso en la pantalla y cada acción queda en el registro;
  - al vencer, se cierra solo.

**Por qué siempre con permiso de la clínica:** en la LOPDP, la clínica es la responsable de los datos de sus pacientes y VALO la encargada. VALO solo puede ver esos datos cuando la clínica lo autoriza, y así debe decirlo el acuerdo de P16.

## 6. Datos nuevos

Ninguna de estas tablas es de una clínica: no llevan `institution_id` como dueño ni pasan por el filtro global.

**`platform_admins`** — las cuentas de plataforma (P5).

| Columna | Tipo | Notas |
|---|---|---|
| `user_id` | `uuid` PK, FK `users` | |
| `active` | `bool` | Para quitar el permiso sin borrar la cuenta |
| `created_at` | `timestamptz` | |
| `created_by_user_id` | `uuid` null | Quién la invitó. `null` para la primera (P6). |

**`clinic_requests`** — las solicitudes de clínica.

| Columna | Tipo | Notas |
|---|---|---|
| `id` | `uuid` PK | |
| `status` | `varchar(16)` | `sin_verificar`, `vencida`, `pendiente`, `aprobada`, `rechazada` o `cerrada` (`CHECK`) |
| `closed_reason` | `varchar(30)` | Con `vencida` y `cerrada`: `sin_verificar`, `sin_respuesta`, `duplicada` u `otro` (P14) |
| `review_note` | `varchar(500)` | El motivo del rechazo (se le envía al cliente) o la nota del cierre |
| `clinic_name` | `varchar(120)` | |
| `requested_slug` | `varchar(40)` | El que propone el cliente (P4) |
| `time_zone` | `varchar(64)` | |
| `city`, `phone` | `varchar(80)`, `varchar(30)` | |
| `ruc` | `varchar(13)` | Vacío si no lo dio |
| `admin_first_name`, `admin_last_name` | `varchar(80)` | |
| `admin_email` | `varchar(254)` | En minúsculas. Índice único entre las solicitudes abiertas (`sin_verificar` y `pendiente`). |
| `message` | `varchar(1000)` | |
| `verification_token_hash` | `varchar(64)` null | SHA-256, como los demás tokens. Se borra al terminar la solicitud. |
| `verification_expires_at`, `verified_at` | `timestamptz` null | |
| `verification_sends_today`, `last_verification_sent_at` | | Para el límite de P13 |
| `reviewed_at`, `reviewed_by_user_id` | null | |
| `institution_id` | `uuid` null, FK `institutions` | La clínica que quedó al aprobarla |
| `created_at`, `updated_at` | `timestamptz` | |

La aceptación de los términos no va aquí: va en `legal_acceptances` (P16).

**`platform_emails`** — la cola de los correos de la plataforma (P12): destinatario, tipo, asunto y cuerpo ya armados, estado (`pendiente`, `enviada` o `fallida`), intentos, último error y fechas. Los mismos estados y reintentos que `outbound_messages`.

**`platform_email_templates`** y **`platform_email_template_versions`** (P12): el texto vigente de cada uno de los 6 correos (`type`, `subject`, `body`, `updated_at`, `updated_by_user_id`) y todas sus versiones anteriores. El texto original vive en el código, para "Restaurar el original".

**`legal_documents`** y **`legal_acceptances`** (P16): en § 5.5.

**`platform_audit`** (P15): `id`, `user_id`, `action`, `institution_id` null, `clinic_request_id` null, `reason`, `created_at`.

**Cambios en tablas que ya existen:**
- **`refresh_tokens.institution_id` pasa a ser opcional:** `null` es una sesión de plataforma. Al renovar, sigue siendo de plataforma.
- **`institutions`:** se suman `deactivated_at` y `deactivation_reason`. `active` sigue siendo la fuente de verdad.
- **`users` (P8):** `totp_secret`, cifrado con Data Protection como los secretos de MC-04, y `totp_enabled_at`. Más una tabla `user_recovery_codes`, con los hashes de los códigos de respaldo.

## 7. La sesión de plataforma

- **El login no cambia para el personal.** Si la cuenta está activa en `platform_admins`, el login no busca clínicas.
- **El segundo factor (P8):** después de la contraseña, la API devuelve un pase corto, como el de elegir clínica, y pide el código. Recién con el código abre la sesión. La primera vez, pide configurar el autenticador.
- **El token de la sesión** lleva `user_id`, `email`, `name` y un claim nuevo, `platform`. No lleva `institution_id`, rol, módulos ni sedes.
- **Cualquier endpoint de clínica responde `403`** a una sesión de plataforma: no tiene clínica ni módulos. Se agrega una prueba que lo recorre en todos los controladores.
- **Los endpoints de plataforma** piden `[RequirePlatform]` y responden `403` a cualquier sesión de clínica, aunque sea de un admin.
- **La renovación, el cierre de sesión, "Mi perfil" y el cambio de contraseña** funcionan igual que para el personal.

## 8. API

**Públicos (sin sesión, con los límites de P13):**

| Endpoint | Qué hace |
|---|---|
| `GET /api/legal/current` | Las versiones publicadas de los términos y de la política, con su HTML, para el formulario. |
| `POST /api/auth/clinic-requests` | Guarda la solicitud y la aceptación de las versiones que se mostraron, y envía el correo de verificación. Responde siempre `202`. `400` solo con datos inválidos (por ejemplo, términos sin aceptar, una versión que ya no es la vigente o un código mal escrito). |
| `POST /api/auth/clinic-requests/verify` | `{ token }`. Pasa la solicitud a `pendiente` y avisa a VALO. `204`, o `400` "El enlace no es válido o ya expiró". |

**De plataforma (`[RequirePlatform]`):**

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/clinic-requests` | Lista paginada, con filtro por estado. Por defecto, las `pendiente`. |
| `GET /api/platform/clinic-requests/{id}` | El detalle, con las versiones legales que aceptó. |
| `POST /api/platform/clinic-requests/{id}/approve` | `{ name?, slug?, timeZone? }`. Crea la clínica con `InstitutionProvisioning`, la ficha de admin y la invitación, y deja el registro de auditoría, **todo en una transacción**. `201` `{ institutionId, slug }`. `409` si el código ya existe o está reservado. `409` si la solicitud ya no está `pendiente`. |
| `POST /api/platform/clinic-requests/{id}/reject` | `{ reason }`, obligatorio. Envía el correo con el motivo. |
| `POST /api/platform/clinic-requests/{id}/close` | `{ closedReason, note }`. Sin correo al cliente. |
| `GET /api/platform/institutions` | Lista paginada, con búsqueda y filtro por estado, con los datos de § 9. |
| `GET /api/platform/institutions/{id}` | El resumen de una clínica. |
| `POST /api/platform/institutions/{id}/deactivate` | `{ reason }`. Cierra las sesiones de esa clínica (P9). |
| `POST /api/platform/institutions/{id}/reactivate` | |
| `POST /api/platform/institutions/{id}/admin-invitation` | Vuelve a enviar la invitación al admin, si todavía no eligió su contraseña. |
| `GET`, `POST /api/platform/admins` y `PATCH /api/platform/admins/{userId}` | Las cuentas de plataforma: lista, invitar y activar o desactivar. Una cuenta no se puede desactivar a sí misma, ni se puede desactivar la última activa. |
| `GET`, `PUT /api/platform/email-templates/{type}` | Leer y editar un correo (P12). `400` si faltan sus variables obligatorias. |
| `GET /api/platform/email-templates/{type}/versions`, `POST …/restore` | El histórico, y volver a una versión o al original. |
| `POST /api/platform/email-templates/{type}/test` | Enviar una prueba al correo de la cuenta de plataforma. |
| `GET`, `POST /api/platform/legal-documents`, `PUT …/{id}` y `POST …/{id}/publish` | Los textos legales: lista con su histórico, nuevo borrador, editar un borrador y publicar (P16). |
| `GET /api/platform/audit` | El registro de P15, paginado. |
| `POST /api/auth/platform/totp/setup`, `POST …/totp/confirm`, `POST /api/auth/login/second-factor` y `POST /api/auth/platform/recovery-codes` | El segundo factor (P8). |

## 9. Seguridad y privacidad

- **Qué ve la plataforma:** las solicitudes y, de cada clínica, nombre, código, estado, fecha de alta, cantidad de sedes, cantidad de personal y su administrador. **Nunca ve pacientes, historias, citas, pagos ni inventario**, y no puede entrar a una clínica como si fuera su personal.
- **Aislamiento:** la plataforma lee las clínicas con consultas propias, que solo devuelven esos datos, y nunca usa el `TenantContext` de una clínica. Las pruebas comprueban que ninguna respuesta de plataforma incluye datos de pacientes.
- **Sin enumeración:** el formulario público y la verificación responden igual exista o no el correo, el código o la solicitud (P4 y § 5.4).
- **Tokens:** el de verificación y los enlaces de contraseña se guardan solo como hash y son de un solo uso, como hoy.
- **HTML de los textos legales:** se limpia al guardarse y otra vez antes de mostrarse (§ 5.5).
- **Correos editables:** usan el mismo renderizador que las plantillas de las clínicas. Los valores de las variables (como el nombre de la clínica que escribió el solicitante) se escapan, así que no pueden meter HTML en el correo. El aviso a VALO no copia el mensaje libre del solicitante, solo el nombre de la clínica y el enlace a la pantalla.
- **Registro:** toda acción de plataforma queda en `platform_audit` (P15) y en el log.

## 10. Pantallas del front

Siguen el mismo estilo de la app: las pantallas de autenticación (`modules/auth`) y los componentes de Administración y Accesos.

Hay **dos puntos de entrada** en el mismo proyecto de Vite (§ 5.2): la app de las clínicas (`index.html`, como hoy) y la plataforma (`platform.html`). Comparten componentes, estilos y el cliente HTTP, pero cada build incluye solo su parte.

**Públicas, en la app de las clínicas:**
- **`/registrar-clinica`:** el formulario de P2, con los textos legales vigentes y su casilla de aceptación. Al enviar, muestra "Revisa tu correo para confirmar la solicitud", sin decir nada más.
- **`/verificar-solicitud?token=`:** confirma la solicitud y muestra "Recibimos tu solicitud. Te escribiremos cuando esté revisada".
- **`/terminos` y `/privacidad`:** la versión vigente de cada texto, para enlazarla desde cualquier lugar.
- **En el login:** un enlace nuevo, "¿Tu clínica todavía no usa ClinicApp? Regístrala", junto a "Solicitar acceso". "Solicitar acceso" sigue siendo para el personal de una clínica que ya existe.
- **La nueva aceptación (§ 5.5):** un aviso para que el admin de una clínica acepte la versión nueva de los términos antes de seguir.

**En `plataforma.midominio.com`** (un módulo nuevo, `modules/platform`, con su propio login, su propio menú y sin las opciones de una clínica):
- **`/login`:** el login de la plataforma, con el segundo factor y la configuración del autenticador la primera vez. También "Recuperar contraseña" y "Elegir contraseña" (el enlace de la invitación).
- **`/solicitudes`:** la lista por estado y el detalle, con "Aprobar" (se pueden corregir el nombre, el código y la zona horaria), "Rechazar" (con motivo) y "Cerrar" (con motivo y nota).
- **`/clinicas`:** la lista, el resumen de § 9, "Desactivar" o "Reactivar" con motivo, y "Reenviar invitación al admin".
- **`/correos`:** los 6 correos, con el editor, las variables, la vista previa, la prueba y el histórico.
- **`/legales`:** los textos legales, con sus borradores, sus versiones y "Publicar".
- **`/cuentas`:** las cuentas de plataforma, con "Invitar" y "Desactivar".
- **`/registro`:** el registro de acciones.
- **Las cuentas se separan por dirección:** una cuenta de plataforma que entra por la app de las clínicas ve "Esta cuenta se usa en la plataforma", con el enlace. Una cuenta de clínica no puede entrar a la plataforma (§ 5.2).

## 11. Despliegue

**Cambios en `documentacion/proceso-despliegue-prod.md`, `documentacion/proceso-despliegue-back.md`, `back/docker-compose.yml` y `back/.env.example`:**
- **Se eliminan** `SEED_INSTITUTION_*`, `SEED_ADMIN_*` y los `WHATSAPP_*` de la copia única (P11).
- **Se agrega** `SEED_PLATFORM_EMAIL` (P6).
- **Se agrega** `PLATFORM_URL`, la dirección de la plataforma: es su origen permitido en CORS y la base de los enlaces de sus correos.
- **El correo de la plataforma pasa a ser obligatorio** antes del primer arranque. Sin él no llegan las verificaciones, las invitaciones ni la cuenta de plataforma.
- **El "primer ingreso" (§ 7 de la guía) cambia:**
  1. llega el correo de la cuenta de plataforma;
  2. se elige la contraseña;
  3. se configura el autenticador (P8);
  4. se publican los textos legales (P16);
  5. se revisan los textos de los correos (P12);
  6. se aprueba la primera clínica.

**El subdominio de la plataforma (una sola vez, § 5.2):**
1. el registro `A` de `plataforma.midominio.com` en el DNS;
2. el certificado con `certbot`;
3. el bloque de nginx, con el encabezado `X-ClinicApp-Surface` y las rutas permitidas;
4. el bloqueo de `/api/platform/*` en el bloque de la app de las clínicas;
5. opcional, la lista de IP permitidas.

**Requisito para salir a producción, fuera de este plan:** el plan 15 (la pantalla de mensajería de cada clínica). Sin él, una clínica no puede configurar su WhatsApp ni su correo propio (P11).

**Desarrollo:** la app en `5173` y la plataforma en `5174`. El resto, en § 14.

## 12. Fases

Un commit por fase, cada una con sus pruebas, en este orden.

| Fase | Carpeta | Qué incluye | Necesita |
|---|---|---|---|
| **PL-00** Una sola migración inicial | back | Reemplazar las 32 migraciones por `Inicial` (P10, § 5.3); quitar `DemoId` y la siembra de plantillas con esa clínica; la clínica de desarrollo y la de las pruebas con `InstitutionProvisioning`; comparar los esquemas; avisar al equipo para que vuelva a crear su base local. | — |
| **PL-01** Cuenta y sesión de plataforma | back | `platform_admins`; `refresh_tokens.institution_id` opcional; el claim `platform` y `[RequirePlatform]`; el login de plataforma; `SEED_PLATFORM_EMAIL` (P6); `platform_emails`, sus plantillas editables con su histórico y su envío (P12); invitar y desactivar cuentas de plataforma; el encabezado `X-ClinicApp-Surface` y la separación de las cuentas por dirección (§ 5.2); la prueba de que una sesión de plataforma no entra a ningún endpoint de clínica. | PL-00 |
| **PL-02** Segundo factor | back | TOTP, los códigos de respaldo y el paso del login para las cuentas de plataforma (P8). | PL-01 |
| **PL-03** Textos legales | back | `legal_documents` y `legal_acceptances`; borrador, publicación y versiones; la limpieza del HTML; `GET /api/legal/current`; la nueva aceptación de los admins (P16). | PL-01 |
| **PL-04** Solicitudes de clínica | back | `clinic_requests`; los endpoints públicos con las barreras de § 5.4; la verificación y su vencimiento a las 72 h; el aviso a VALO; aprobar, rechazar y cerrar; los códigos reservados; la aprobación en una transacción, que siempre crea una clínica nueva; el admin con cuenta existente (§ 4). | PL-01, PL-03 |
| **PL-05** Gestión de clínicas y limpieza del seed | back | La lista y el resumen; desactivar y reactivar con el cierre de sesiones (P9); reenviar la invitación; `platform_audit` (P15); quitar `SEED_INSTITUTION_*`, `SEED_ADMIN_*` y `ChannelSettingsImport` (P11). | PL-01 |
| **PL-06** Pantallas | front | `/registrar-clinica`, `/verificar-solicitud`, `/terminos`, `/privacidad` y el enlace en el login; el segundo factor; el segundo punto de entrada (`platform.html`) con su login y sus 6 pantallas; el aviso de la cuenta que entra por la dirección equivocada; los tipos nuevos (`npm run api:types`); las pruebas E2E del flujo completo. | PL-01 a PL-05 |
| **PL-07** Documentación y despliegue | docs | Las guías de despliegue (con el subdominio, el certificado y nginx de § 11), `.env.example`, `back/docs/estructura-base.md`, `back/docs/endpoints-api.md`, `arquitectura-frontend.md`, `back/docs/pruebas.md` y el backlog (se cierra el ítem 20.1). | Todas |

**Pruebas de cada fase:**
- **Back** (xUnit contra `clinicapp_test`): cada endpoint con sus casos de error; el aislamiento (§ 9 y la sesión de plataforma); la transacción de la aprobación; los vencimientos y los límites de § 5.4; la limpieza del HTML con ejemplos de XSS.
- **Migraciones:** PL-00 compara el esquema nuevo con el de hoy (§ 5.3). Las siguientes se prueban subiendo, bajando y volviendo a subir en `clinicapp_migcheck`, que se borra al terminar.
- **Front:** `tsc`, lint y pruebas unitarias.
- **E2E** (con `clinicapp_e2e`, que se crea y se borra en cada corrida): publicar los textos, solicitar, verificar, aprobar, que el admin elija su contraseña y entre, y desactivar y reactivar la clínica.

## 13. Cómo se reparte al aprobarse

| Va a | Qué |
|---|---|
| `back/docs/plataforma/PL-00.md` a `PL-05.md` | El detalle técnico de cada fase del back, a partir de §§ 5 a 9, con las decisiones ya aprobadas. |
| `front/docs/planes-implementacion/16-plataforma.md` | El plan de pantallas (§ 10), con el estándar del plan 0. |
| `backlog/backlog.md` | El ítem 20.1 se reemplaza por un ítem nuevo, "21. Registro de clínicas y plataforma", que apunta a esos planes. |
| `back/backlog.md` § Multi-clínica | La línea del rol de plataforma apunta a `back/docs/plataforma/`. |

Este documento se borra cuando se reparte. Queda en el historial de git.

## 14. Fuera de este plan o para revisar aparte

- **Cómo se prueba en desarrollo sin las variables de seed (P11).** Hoy, en desarrollo, la API crea sola 5 cuentas, la "Clínica prueba", 3 profesionales y 3 consultorios (`UserSeeder`, `InstitutionSeeder` y `CatalogSeeder`, solo con `ASPNETCORE_ENVIRONMENT=Development`). Las pruebas E2E dependen de eso. Queda pendiente decidir si se pasa a un script del desarrollador y cómo lo usan las pruebas. Mientras tanto siguen igual; PL-00 solo los adapta para que creen sus clínicas con `InstitutionProvisioning`. Se suma una cuenta de plataforma de desarrollo para las pruebas E2E.
- **El cobro a las clínicas** y la suspensión por falta de pago (ítem 20.2, P17).
- **Una dirección web propia por clínica** con su logo en el login (ítem 20.5). Eso sí necesitaría DNS: un registro comodín (`*.midominio.com`) y un certificado comodín, configurados una sola vez, no uno por clínica.
- **El "acceso de soporte"** de § 5.6: que la plataforma entre a una clínica por un tiempo, con el permiso de su admin. Mientras tanto, el soporte se da con una cuenta aparte que invita la clínica.
- **Borrar una clínica.** Solo se desactiva (C13).
- **La importación de los 820 pacientes** (ítem 17). Va a la clínica que se cree con este flujo, cuando se respondan sus preguntas.

## 15. Relación con otros documentos

| Documento | Relación |
|---|---|
| [`back/docs/estructura-base.md`](../back/docs/estructura-base.md) § 3.1 | Cómo funcionan las clínicas, las sedes y el aislamiento. Este plan no cambia el aislamiento entre clínicas: suma un nivel por encima. |
| [`back/docs/endpoints-api.md`](../back/docs/endpoints-api.md) § 1, § 4 y § 12 | La clínica y la sede, las solicitudes de acceso y la mensajería: lo que se reutiliza (§ 3). |
| [`documentacion/proceso-despliegue-prod.md`](./proceso-despliegue-prod.md) § 3 y § 7 | Lo que cambia en el `.env` y en el primer ingreso (§ 11). |
| [`backlog/backlog.md`](../backlog/backlog.md) ítems 15, 17 y 20 | El 15: una clínica nueva empieza con el correo de la plataforma y sin WhatsApp, y los configura con la pantalla del plan 15. El 17: la importación va a una clínica creada así. El 20.1 lo reemplaza este plan. |
| [`backlog/backlog_HC.md`](../backlog/backlog_HC.md), pregunta 2 | El consentimiento del paciente es otro texto legal, distinto de los de P16. Conviene pedirlos juntos a la asesoría legal. Más adelante se podría guardar en `legal_documents`. |
