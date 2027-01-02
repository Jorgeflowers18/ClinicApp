# Endpoints de la API — ClinicApp

Estado al **2026-12-01**: **136 operaciones** en el documento OpenAPI (todas las de § 2, también el webhook de WhatsApp).

Las tablas que hay detrás están en [`estructura-base.md`](./estructura-base.md). Las etiquetas ADM-01 a ADM-07 son los planes de la administración nueva (2026-11-28 y 29): se borraron al completarse, y lo vigente está en estos dos documentos; el detalle de cada decisión queda en el historial de git (un commit por plan). Las etiquetas MSG-01 a MSG-03 son los planes del servicio de mensajería (2026-11-30 y 2026-12-01), y MC-01 a MC-04 los de varias clínicas con sedes (2026-12-01), borrados igual al completarse. Lo que falta, por módulo, está en [`../backlog.md`](../backlog.md). Para probarlos: `src/ClinicApp.Api/ClinicApp.Api.http`, o Scalar en `http://localhost:5000/scalar` (solo en desarrollo).

**Documento OpenAPI** (`/openapi/v1.json`, solo en desarrollo): de él salen los tipos del frontend (`npm run api:types` en `front/`). Los números se documentan solo como `integer`/`number` (`Common/NumericSchemaTransformer.cs`), aunque la API también acepte un número escrito como texto al leer una petición.

## 1. Reglas comunes

### URL base

- **Desarrollo:** `http://localhost:5000/api`.
- **Producción:** detrás de nginx, que atiende el HTTPS. El frontend la configura con `VITE_API_BASE_URL`.

### Sesión

- **Todos los endpoints piden sesión**, salvo los marcados como **público**. La sesión va en el encabezado `Authorization: Bearer <accessToken>`.
- **Access token:** JWT de 15 minutos, **de una clínica**. Trae los claims `sub` (id del usuario), `email`, `name`, `institution_id` (la clínica de la sesión), `role` (rol base en esa clínica), `modules` (los módulos de sus roles activos, separados por espacios; ver § Roles y módulos), `scope` y `branches` (el alcance de sede, § Clínica y sede) y `professional_id`. Un token sin clínica responde `401`.
- **Varias clínicas:** si la persona trabaja en más de una, el login no da la sesión sino un **pase** para elegir (§ 4, `POST /auth/select-institution`). Cambiar de clínica es elegir otra con la sesión actual.
- **Renovación:** con la cookie `clinicapp_refresh`, que es `httpOnly`, `Secure`, `SameSite=Strict` y con ruta `/api/auth`. Con "Recordarme" dura 7 días (`Auth:RefreshTokenDays`); sin él es una cookie de sesión (el navegador la borra al cerrarse) y el token vence a las 12 horas (`Auth:SessionRefreshHours`). Cada renovación extiende el plazo y conserva el modo. El navegador la manda solo a los endpoints de `/api/auth`.
- **Sin sesión o con el token vencido:** `401` "Inicia sesión para continuar".
- **Sesión de plataforma (PL-01, § 15):** la de una cuenta de VALO, por `plataforma.midominio.com`. Su token lleva `platform = 1` y `modules` vacío, sin clínica, rol, alcance ni sedes. Solo sirve en los endpoints de la plataforma y en `/auth/me`, `me/profile` y `me/username`; en cualquier otro endpoint con sesión responde `403`.

### Clínica y sede

Desde MC-01 a MC-03 (2026-12-01; tablas y reglas en [`estructura-base.md`](./estructura-base.md) § 3.1):

- **Todo es de la clínica de la sesión.** Lo que se crea queda en ella sin enviarla. Un `id` de otra clínica no existe: `404` en la ruta, `400` en el cuerpo.
- **La sede (`branchId`):** lo que es de un local (consultorios, citas, bloqueos de consultorio, atenciones, tratamientos realizados, movimientos, órdenes, ciclos de esterilización y cobros) lleva su sede. En el cuerpo es opcional: sin él, va la sede principal (o la primera del alcance de la sesión); la cita, la de su consultorio; la atención, la de su cita. Una sede inactiva: `409`. Una de otra clínica o fuera del alcance: `400` "La sede no existe". Las listas de lo que tiene sede aceptan `?branchId=` (`400` si no existe).
- **El alcance:** con `scope = sedes`, la sesión ve y crea solo en sus sedes (`branches`): consultorios, citas, bloqueos, stock, lotes, movimientos, órdenes y ciclos; un registro de otra sede responde `404`. Los pacientes, la historia y los cobros no se limitan. `GET /branches/mine` da las sedes de la sesión.
- **La historia del médico:** con `historia_clinica` y sin `historias_todas`, `clinical-history/*` es solo de **sus pacientes** (cita no cancelada, atención o tratamiento realizado con su profesional): otro responde `404` "Paciente no encontrado", también al registrarle una atención o subirle un adjunto.
- **La agenda del médico:** con `mi_agenda` y sin `citas`, `GET /appointments` (sin `patientId`) trae solo sus citas, en todas las sedes; `GET /alerts` y el Inicio cuentan solo las suyas.

### Roles y módulos

Desde ADM-03 (2026-11-28), **lo que una cuenta puede usar lo deciden sus roles de acceso**, y lo aplica el servidor. Los roles son de cada clínica, y se asignan a la ficha de la persona en esa clínica:

- **Módulos:** un catálogo fijo de 14 (`GET /api/access-roles/modules`): `panel`, `pacientes`, `citas`, `historia_clinica`, `mi_agenda`, `historias_todas`, `tratamientos`, `inventario`, `mensajeria`, `finanzas`, `reportes`, `accesos`, `administracion` y `perfil_institucional`. `mi_agenda` da la agenda propia, sin agendar; `historias_todas`, con `historia_clinica`, la historia de cualquier paciente.
- **Roles de acceso:** cada uno da varios módulos. Una ficha tiene uno o más, y puede usar la **unión** de los módulos de sus roles **activos**. Hay cuatro de sistema en cada clínica (Administrador, Recepción, Personal médico y Jefe de inventario; qué tiene cada uno, en [`estructura-base.md`](./estructura-base.md) § 5), y los que cree el admin.
- **Rol base (`role`):** cada ficha tiene uno, `admin`, `recepcion`, `medico` o `inventario`. Se usa para las **restricciones finas** marcadas en la tabla (por ejemplo, dar de baja pacientes) y para lógica propia de cada rol, como el profesional por defecto del médico o lo que ve cada uno en las alertas.
- **Cómo viaja:** los módulos se calculan al iniciar sesión y en cada renovación, y van en el claim `modules`. Un cambio de roles se aplica en la siguiente renovación (15 minutos como máximo). Para cortar el acceso de inmediato está bloquear la cuenta, que cierra sus sesiones. Un token emitido antes de ADM-03, sin el claim, usa los módulos de su rol base hasta que vence.
- **Sin el módulo:** `403` "No tienes permiso para realizar esta acción". "Varios" significa que basta con **uno** de ellos.

| Endpoints | Módulo | Además, rol base |
|---|---|---|
| `GET /professionals`, `GET /rooms`, `GET /treatments`, `GET /treatments/:id`, `GET /institution/profile`, `GET /branches/mine`, `GET /alerts`, `GET /messaging/messages?appointmentId=`, `/auth/me*`, `GET /users/username-availability` | cualquier sesión | |
| `GET /patients`, `GET /patients/:id` | varios: `pacientes`, `citas`, `historia_clinica`, `tratamientos`, `finanzas`, `mensajeria` | |
| `POST /patients` | `pacientes` | |
| `PUT /patients/:id` | varios: `pacientes`, `historia_clinica` (la historia edita los datos del paciente) | |
| `DELETE /patients/:id` | `pacientes` | `admin` o `recepcion` |
| `POST /patients/:id/restore` | `pacientes` | `admin` |
| `GET /appointments`, `GET /appointments/:id` | varios: `citas`, `mi_agenda`, `pacientes`, `historia_clinica`, `mensajeria` | |
| `GET /schedule-blocks` | varios: `citas`, `mi_agenda` | |
| Escrituras de `appointments` y `schedule-blocks` | `citas` | |
| `POST`, `PUT`, `DELETE /treatments`, `GET /treatments/:id/assignments` | `tratamientos` | |
| `GET /treatment-assignments` | varios: `tratamientos`, `historia_clinica`, `finanzas`, `pacientes` | |
| `POST /treatment-assignments` | `historia_clinica` | |
| `clinical-history/*` | `historia_clinica` (sin `historias_todas`, solo sus pacientes) | |
| `GET /inventory/items`, `GET /inventory/items/:id` | `inventario` | |
| `GET /inventory/items/options` | varios: `inventario`, `tratamientos`, `historia_clinica` | |
| Lecturas de movimientos, lotes, proveedores, órdenes de compra y ciclos de esterilización | `inventario` | |
| Escrituras de `inventory/*` | `inventario` | `admin`, `recepcion` o `inventario` |
| El historial de `GET /messaging/messages` (sin `appointmentId`), `messaging/messages/summary`, `messaging/messages/:id/retry`, `messaging/status` y `messaging/templates` | `mensajeria` | |
| `POST /messaging/test`, `POST /messaging/templates/whatsapp/sync` y `messaging/settings` | `administracion` | |
| `finance/*` | `finanzas` | |
| `GET /reports/summary`, `GET /reports/agenda` | varios: `panel`, `reportes` | |
| Los demás `reports` | `reportes` | |
| `PUT /institution/profile` | varios: `perfil_institucional`, `administracion` | |
| `PATCH /institution/branches/:id/status` | `administracion` | |
| `POST`, `PUT /rooms` | `administracion` | |
| `GET /professional-types`, `GET /specialties` | cualquier sesión | |
| `POST`, `PUT /professional-types` y `/specialties` | `administracion` | |
| `staff` (ficha del personal) | `accesos` | |
| `professionals/:id/absences` (vacaciones y permisos) | `accesos` | |
| `GET /absences` | varios: `citas`, `mi_agenda`, `accesos` | |
| `PUT /auth/me/identity` | cualquier sesión | |
| `POST`, `PUT /professionals` | `accesos` | `admin` |
| `users`, `access-requests`, `access-roles` | `accesos` | |

Una prueba (`Unit/EndpointCoverageTests.cs`) falla si algún endpoint no declara su módulo, `[AnyAuthenticated]` o `[AllowAnonymous]`.

### Errores

Todos con formato `ProblemDetails` y título en español. El frontend (`shared/lib/http.ts`) muestra `detail` si existe y, si no, `title`.

- **Validación (`400`):** `ValidationProblemDetails`, con los nombres de campo del JSON. En listas van con índice: `lines[0].itemId`.
  ```json
  {
    "title": "Revisa los datos ingresados",
    "status": 400,
    "errors": { "name": ["Mínimo 2 caracteres"], "lines[0].itemId": ["El insumo no existe"] },
    "traceId": "00-…"
  }
  ```
- **Otros errores** (`401`, `403`, `404`, `405`, `409`, `415`, `429`, `500`):
  ```json
  { "title": "Insumo no encontrado", "status": 404, "traceId": "00-…" }
  ```
- **Conflicto con un campo (`409`):** cuando el choque es de un campo (cédula repetida, horario ocupado), el `409` usa el mismo formato de validación, con `errors.<campo>`, para que el formulario lo marque.
- **Errores inesperados (`500`):** solo traen `detail` en desarrollo. En producción el detalle queda en el log; se encuentra buscando el `traceId`.

### Paginación

Donde el frontend la pide, con los parámetros `?page=1&pageSize=10&search=texto`.
- `page` es como mínimo 1.
- `pageSize` va de 1 a **100**.

La respuesta tiene esta forma:

```json
{ "items": [ … ], "page": 1, "pageSize": 10, "totalItems": 42, "totalPages": 5 }
```

### Formatos

- **Identificadores:** UUID.
- **Fechas con hora:** ISO 8601 en UTC (`"2026-11-15T18:02:28.123Z"`).
- **Fechas sin hora:** `"YYYY-MM-DD"`. En los campos opcionales se acepta `""`, que es lo que manda un `<input type="date">` vacío.
- **Dinero:** número con hasta 2 decimales.
- **Campos opcionales vacíos:** en `treatments` e `inventory` se guardan y se devuelven como `null`; en `patients` como `""`, que es lo que espera su formulario.

### Límite de intentos

`login`, `password-recovery`, `password-reset` y `access-requests` aceptan **20 peticiones por minuto por IP**, contadas por endpoint. `GET /institution/public` acepta 120. Al pasarse, responden `429` "Demasiados intentos. Espera un minuto e inténtalo de nuevo", con el encabezado `Retry-After`. El 20 se puede cambiar con `RateLimits:AuthPerMinute`: solo lo sube la API de las pruebas E2E (`front/scripts/run-api-e2e.mjs`), que inicia sesión desde la pantalla más de 20 veces por minuto.

## 2. Índice

| Método | Ruta | Módulo (§ Roles y módulos) | Respuesta |
|---|---|---|---|
| `GET` | `/api/health` | público | `200` "Healthy" / `503` "Unhealthy" |
| `POST` | `/api/auth/login` | público | `200` sesión + cookie |
| `POST` | `/api/auth/select-institution` | público (pase o cookie) | `200` sesión + cookie |
| `POST` | `/api/auth/login/second-factor` | público, solo por la plataforma (pase) | `200` sesión + cookie |
| `POST` | `/api/auth/platform/totp/setup` | público, solo por la plataforma (pase) | `200` QR y secreto |
| `POST` | `/api/auth/platform/totp/confirm` | público, solo por la plataforma (pase) | `200` sesión + códigos de respaldo |
| `POST` | `/api/auth/platform/recovery-codes` | plataforma | `200` códigos nuevos |
| `POST` | `/api/auth/platform/totp/reset` | plataforma | `204` |
| `POST` | `/api/auth/refresh` | público (cookie) | `200` sesión + cookie nueva |
| `POST` | `/api/auth/logout` | público (cookie) | `204` |
| `GET` | `/api/auth/me` | con sesión | `200` usuario |
| `PUT` | `/api/auth/me/profile` | con sesión | `200` usuario |
| `PUT` | `/api/auth/me/username` | con sesión | `200` usuario |
| `PUT` | `/api/auth/me/identity` | con sesión | `200` usuario |
| `GET` | `/api/auth/options` | público | `200` `{ passwordRecovery }` |
| `POST` | `/api/auth/password-recovery` | público | `202` |
| `POST` | `/api/auth/password-reset` | público | `204` |
| `POST` | `/api/auth/access-requests` | público | `202` |
| `GET` | `/api/platform/admins` | plataforma | `200` lista |
| `POST` | `/api/platform/admins` | plataforma | `201` cuenta + enlace |
| `POST` | `/api/platform/admins/:userId/password-link` | plataforma | `200` enlace |
| `PATCH` | `/api/platform/admins/:userId` | plataforma | `200` cuenta |
| `POST` | `/api/platform/admins/:userId/reset-second-factor` | plataforma | `204` |
| `GET` | `/api/platform/legal-documents` | plataforma | `200` lista |
| `GET` | `/api/platform/legal-documents/:id` | plataforma | `200` versión con su texto |
| `POST` | `/api/platform/legal-documents` | plataforma | `201` borrador |
| `PUT` | `/api/platform/legal-documents/:id` | plataforma | `200` borrador |
| `DELETE` | `/api/platform/legal-documents/:id` | plataforma | `204` |
| `POST` | `/api/platform/legal-documents/preview` | plataforma | `200` HTML limpio |
| `POST` | `/api/platform/legal-documents/:id/publish` | plataforma | `200` versión + avisados |
| `GET` | `/api/legal/current` | público | `200` lista |
| `GET` | `/api/legal/:id` | público | `200` |
| `GET` | `/api/legal/pending` | admin de la clínica | `200` lista |
| `POST` | `/api/legal/:id/seen` | admin de la clínica | `204` |
| `POST` | `/api/legal/:id/accept` | admin de la clínica | `204` |
| `GET` | `/api/access-requests` | `accesos` | `200` lista |
| `PATCH` | `/api/access-requests/:id/status` | `accesos` | `200` |
| `POST` | `/api/access-requests/:id/link` | `accesos` | `200` |
| `GET` | `/api/access-roles/modules` | `accesos` | `200` catálogo de módulos |
| `GET` | `/api/access-roles` | `accesos` | `200` lista |
| `POST` | `/api/access-roles` | `accesos` | `201` |
| `PUT` | `/api/access-roles/:id` | `accesos` | `200` |
| `GET` | `/api/users` | `accesos` | `200` lista |
| `GET` | `/api/users/username-availability` | con sesión | `200` `{ available, message }` |
| `POST` | `/api/users` | `accesos` | `201` usuario + enlace |
| `PUT` | `/api/users/:id` | `accesos` | `200` |
| `POST` | `/api/users/:id/password-link` | `accesos` | `200` enlace |
| `GET` | `/api/treatments` | con sesión | `200` paginado o lista |
| `GET` | `/api/treatments/:id` | con sesión | `200` |
| `POST` | `/api/treatments` | `tratamientos` | `201` |
| `PUT` | `/api/treatments/:id` | `tratamientos` | `200` |
| `DELETE` | `/api/treatments/:id` | `tratamientos` | `204` |
| `GET` | `/api/treatments/:id/assignments` | `tratamientos` | `200` lista |
| `GET` | `/api/treatment-assignments` | `tratamientos`, `historia_clinica`, `finanzas`, `pacientes` | `200` lista |
| `POST` | `/api/treatment-assignments` | `historia_clinica` | `201` (o `200` si ya existía) |
| `GET` | `/api/inventory/items` | `inventario`, `historia_clinica` | `200` paginado |
| `GET` | `/api/inventory/items/options` | `inventario`, `tratamientos`, `historia_clinica` | `200` lista |
| `GET` | `/api/inventory/items/:id` | `inventario`, `historia_clinica` | `200` |
| `POST` | `/api/inventory/items` | `inventario` + rol `admin` o `recepcion` | `201` |
| `PUT` | `/api/inventory/items/:id` | `inventario` + rol `admin` o `recepcion` | `200` |
| `DELETE` | `/api/inventory/items/:id` | `inventario` + rol `admin` o `recepcion` | `204` |
| `PUT` | `/api/inventory/items/:id/branches/:branchId` | `inventario` + rol `admin`, `recepcion` o `inventario` | `200` |
| `GET` | `/api/inventory/items/:id/movements` | `inventario` | `200` lista |
| `POST` | `/api/inventory/items/:id/movements` | `inventario` + rol `admin` o `recepcion` | `201` |
| `GET` | `/api/inventory/items/:id/lots` | `inventario` | `200` lista |
| `GET` | `/api/inventory/suppliers` | `inventario` | `200` lista |
| `POST` | `/api/inventory/suppliers` | `inventario` + rol `admin` o `recepcion` | `201` |
| `PUT` | `/api/inventory/suppliers/:id` | `inventario` + rol `admin` o `recepcion` | `200` |
| `DELETE` | `/api/inventory/suppliers/:id` | `inventario` + rol `admin` o `recepcion` | `204` |
| `GET` | `/api/inventory/purchase-orders` | `inventario` | `200` lista |
| `POST` | `/api/inventory/purchase-orders` | `inventario` + rol `admin` o `recepcion` | `201` |
| `POST` | `/api/inventory/purchase-orders/:id/receive` | `inventario` + rol `admin` o `recepcion` | `200` |
| `POST` | `/api/inventory/purchase-orders/:id/cancel` | `inventario` + rol `admin` o `recepcion` | `200` |
| `GET` | `/api/inventory/sterilization-cycles` | `inventario` | `200` lista |
| `POST` | `/api/inventory/sterilization-cycles` | `inventario` + rol `admin` o `recepcion` | `201` |
| `GET` | `/api/patients` | `pacientes`, `citas`, `historia_clinica`, `tratamientos`, `finanzas`, `mensajeria` | `200` paginado |
| `GET` | `/api/patients/:id` | `pacientes`, `citas`, `historia_clinica`, `tratamientos`, `finanzas`, `mensajeria` | `200` |
| `POST` | `/api/patients` | `pacientes` | `201` |
| `PUT` | `/api/patients/:id` | `pacientes`, `historia_clinica` | `200` |
| `DELETE` | `/api/patients/:id` | `pacientes` + rol `admin` o `recepcion` | `204` (baja lógica) |
| `POST` | `/api/patients/:id/restore` | `pacientes` + rol `admin` | `200` |
| `GET` | `/api/professionals` | con sesión | `200` lista |
| `GET` | `/api/professionals/:id` | con sesión | `200` |
| `POST` | `/api/professionals` | `accesos` + rol `admin` | `201` |
| `PUT` | `/api/professionals/:id` | `accesos` + rol `admin` | `200` |
| `GET` | `/api/rooms` | con sesión | `200` lista |
| `POST` | `/api/rooms` | `administracion` | `201` |
| `PUT` | `/api/rooms/:id` | `administracion` | `200` |
| `GET` | `/api/professional-types` | con sesión | `200` lista |
| `POST` | `/api/professional-types` | `administracion` | `201` |
| `PUT` | `/api/professional-types/:id` | `administracion` | `200` |
| `GET` | `/api/specialties` | con sesión | `200` lista |
| `POST` | `/api/specialties` | `administracion` | `201` |
| `PUT` | `/api/specialties/:id` | `administracion` | `200` |
| `GET` | `/api/staff` | `accesos` | `200` lista |
| `GET` | `/api/staff/:id` | `accesos` | `200` |
| `POST` | `/api/staff` | `accesos` | `201` |
| `PUT` | `/api/staff/:id` | `accesos` | `200` persona + `futureAppointments` |
| `GET` | `/api/professionals/:id/absences` | `accesos` | `200` lista |
| `POST` | `/api/professionals/:id/absences` | `accesos` | `201` periodo + `conflictingAppointments` |
| `PUT` | `/api/professionals/:id/absences/:absenceId` | `accesos` | `200` periodo + `conflictingAppointments` |
| `DELETE` | `/api/professionals/:id/absences/:absenceId` | `accesos` | `204` |
| `GET` | `/api/absences?from&to` | `citas`, `accesos` | `200` lista |
| `GET` | `/api/appointments` | `citas`, `pacientes`, `historia_clinica`, `mensajeria` | `200` lista |
| `GET` | `/api/appointments/:id` | `citas`, `pacientes`, `historia_clinica`, `mensajeria` | `200` |
| `POST` | `/api/appointments` | `citas` | `201` |
| `PUT` | `/api/appointments/:id` | `citas` | `200` |
| `PATCH` | `/api/appointments/:id/status` | `citas` | `200` |
| `GET` | `/api/schedule-blocks` | `citas` | `200` lista |
| `POST` | `/api/schedule-blocks` | `citas` | `201` |
| `DELETE` | `/api/schedule-blocks/:id` | `citas` | `204` |
| `GET` | `/api/clinical-history/encounters` | `historia_clinica` | `200` paginado |
| `GET` | `/api/clinical-history/patients/:patientId` | `historia_clinica` | `200` |
| `PUT` | `/api/clinical-history/patients/:patientId` | `historia_clinica` | `200` |
| `POST` | `/api/clinical-history/patients/:patientId/encounters` | `historia_clinica` | `201` (o `200` si ya existía) |
| `POST` | `/api/clinical-history/patients/:patientId/encounters/register` | `historia_clinica` | `201` (o `200` si ya existía) |
| `POST` | `/api/clinical-history/encounters/:encounterId/notes` | `historia_clinica` | `201` |
| `POST` | `/api/clinical-history/attachments` | `historia_clinica` | `201` |
| `GET` | `/api/clinical-history/attachments/:attachmentId/file` | `historia_clinica` | `200` archivo |
| `GET` | `/api/clinical-history/archive/catalog` | `historia_clinica` | `200` |
| `POST` | `/api/clinical-history/archive/categories` | `historia_clinica` | `200` catálogo |
| `PUT` | `/api/clinical-history/archive/categories/:id` | `historia_clinica` | `200` catálogo |
| `POST` | `/api/clinical-history/archive/tags` | `historia_clinica` | `200` catálogo |
| `PUT` | `/api/clinical-history/archive/tags/:id` | `historia_clinica` | `200` catálogo |
| `POST` | `/api/clinical-history/patients/:patientId/archive/files` | `historia_clinica` | `201` historia |
| `PATCH` | `/api/clinical-history/attachments/:id` | `historia_clinica` | `200` historia |
| `POST` | `/api/clinical-history/attachments/:id/archive` | `historia_clinica` | `200` historia |
| `POST` | `/api/clinical-history/attachments/:id/restore` | `historia_clinica` | `200` historia |
| `GET` | `/api/institution/public` | público | `200` |
| `GET` | `/api/institution/profile` | con sesión | `200` |
| `PUT` | `/api/institution/profile` | `perfil_institucional`, `administracion` | `200` |
| `PATCH` | `/api/institution/branches/:id/status` | `administracion` | `200` sede |
| `GET` | `/api/branches/mine` | con sesión | `200` lista |
| `GET` | `/api/messaging/messages` | con sesión | `200` paginado o lista |
| `GET` | `/api/messaging/messages/summary` | `mensajeria` | `200` |
| `POST` | `/api/messaging/messages/:id/retry` | `mensajeria` | `200` mensaje |
| `GET` | `/api/messaging/status` | `mensajeria` | `200` |
| `POST` | `/api/messaging/test` | `administracion` | `200` |
| `GET` | `/api/messaging/templates` | `mensajeria` | `200` |
| `PUT` | `/api/messaging/templates/:id` | `mensajeria` | `200` plantilla |
| `POST` | `/api/messaging/templates/whatsapp/sync` | `administracion` | `200` plantillas |
| `GET` | `/api/messaging/webhooks/whatsapp` | público (token de verificación) | `200` challenge |
| `POST` | `/api/messaging/webhooks/whatsapp` | público (firma de Meta) | `200` |
| `GET` | `/api/messaging/webhooks/whatsapp/:clave` | público (token de verificación de la clínica) | `200` challenge |
| `POST` | `/api/messaging/webhooks/whatsapp/:clave` | público (firma de la app de la clínica) | `200` |
| `GET` | `/api/messaging/settings` | `administracion` | `200` |
| `PUT` | `/api/messaging/settings/email` | `administracion` | `200` |
| `PUT` | `/api/messaging/settings/whatsapp` | `administracion` | `200` |
| `POST` | `/api/messaging/settings/whatsapp/verify-token` | `administracion` | `200` |
| `GET` | `/api/alerts` | con sesión | `200` |
| `GET` | `/api/finance/portfolio` | `finanzas` | `200` lista |
| `GET` | `/api/finance/treatments/:treatmentId/summary` | `finanzas` | `200` |
| `GET` | `/api/finance/patients/:patientId/summary` | `finanzas` | `200` |
| `POST` | `/api/finance/payments` | `finanzas` | `201` |
| `POST` | `/api/finance/payments/:id/void` | `finanzas` | `200` |
| `GET` | `/api/reports/summary` | `panel`, `reportes` | `200` |
| `GET` | `/api/reports/agenda` | `panel`, `reportes` | `200` |
| `GET` | `/api/reports/productivity` | `reportes` | `200` |
| `GET` | `/api/reports/treatments` | `reportes` | `200` |
| `GET` | `/api/reports/inventory` | `reportes` | `200` |
| `GET` | `/openapi/v1.json`, `/scalar` | público, **solo en desarrollo** | Descripción OpenAPI y página de pruebas |

## 3. Salud

### `GET /api/health`

Público. Responde `Healthy` (`200`) si la API llega a la base de datos, o `Unhealthy` (`503`) si no. Sirve para el monitoreo del servidor.

## 4. `auth`

**Usuario (`AuthUser`)**, que devuelven el login, el refresh, `/me` y `/me/profile`:

```json
{
  "id": "0199…",
  "name": "Ana Morales",
  "email": "admin@clinica.com",
  "username": "admin",
  "role": "admin",
  "professionalId": "0199…",
  "profile": {
    "fullName": "Ana Morales",
    "title": "Directora clínica",
    "specialty": "Ortodoncia",
    "bio": "",
    "avatarColor": "#0f766e",
    "avatarImage": null
  },
  "modules": ["panel", "pacientes", "citas", "historia_clinica", "tratamientos", "inventario", "mensajeria", "finanzas", "reportes", "accesos", "administracion", "perfil_institucional"],
  "firstName": "Ana",
  "lastName": "Morales",
  "phone": ""
}
```

`role`, `professionalId`, `modules`, `firstName`, `lastName` y `phone` son los de su ficha **en la clínica de la sesión** (MC-01). Además: `institution` (`{ id, name, logoText, logoImage }`, la clínica de la sesión), `institutions` (las clínicas activas de la persona, para "Cambiar de clínica": `[{ id, name, logoText, logoImage, role, lastSelected }]`), `scope` (`clinica` o `sedes`) y `branchIds` (sus sedes con alcance `sedes`). `modules` son los módulos que puede usar (unión de sus roles activos, § Roles y módulos): el frontend arma con ellos el menú y las guardas, pero quien decide es el servidor. `username` es el nombre de usuario para iniciar sesión sin el correo, o `null` si la cuenta no tiene. `profile` es `null` hasta que el usuario completa "Mi perfil". `professionalId` es el profesional vinculado al usuario (lo asigna el admin con `PUT /api/users/:id`, campo `professionalId`, o con `PUT /api/professionals/:id`, campo `userId`), o `null`.

### `POST /api/auth/login` — público

**Body:** `{ "identifier": "...", "password": "...", "rememberMe": false }`.
- `identifier`: el correo o el nombre de usuario, hasta 254 caracteres. Si lleva `@` se busca por correo; si no, por usuario. No distingue mayúsculas. Vacío: `400` `errors.identifier` "Ingresa tu usuario o correo electrónico".
- `email`: **compatibilidad**, se acepta en lugar de `identifier` (correo válido). Si llegan los dos, manda `identifier`.
- `password`: obligatoria, hasta 128 caracteres.
- `rememberMe`: opcional, `false` por defecto. Ver "Renovación" en § Sesión.

**Por la plataforma (PL-01):** solo entran las cuentas activas de `platform_admins`, y siempre con una sola sesión de plataforma, sin elegir clínica. La cookie de refresh es la misma, pero el navegador la guarda aparte para cada dominio.

**El segundo factor (PL-02):** por la plataforma, la contraseña correcta no abre la sesión. Responde `200` sin cookie:
- con el segundo factor configurado: `{ "requiresSecondFactor": true, "secondFactorToken": "..." }`, y el código va a `POST /auth/login/second-factor`;
- sin él: `{ "requiresSecondFactorSetup": true, "secondFactorToken": "..." }`, y se configura con `POST /auth/platform/totp/setup` y `confirm`.

El pase dura 5 minutos, solo vale el último que se pidió y no sirve como token de acceso. En desarrollo (`Platform:RequireSecondFactor=false`), una cuenta que no lo configuró entra directo, como antes; fuera de desarrollo es siempre obligatorio.

**`200`:**
- **Con una sola clínica activa:** `{ "accessToken": "...", "expiresIn": 900, "user": AuthUser }`, más la cookie de refresh. `expiresIn` va en segundos.
- **Con varias:** sin cookie, `{ "requiresInstitution": true, "selectionToken": "...", "institutions": [{ id, name, logoText, logoImage, role, lastSelected }] }`, la última que usó primero. El pase dura 5 minutos y solo sirve para `select-institution`.

**Errores:**
- `400`: validación.
- `401` "Correo, usuario o contraseña incorrectos": el mismo mensaje y el mismo tiempo de respuesta exista o no la cuenta, se haya entrado con el correo o con el usuario. **También** para una cuenta de plataforma por la app de las clínicas y para cualquier cuenta que no sea de plataforma activa por la plataforma (P5): nunca se dice que es una cuenta de plataforma.
- `404`: por la plataforma, con `Platform:Enabled=false`.
- `403` "Tu cuenta está desactivada" (dada de baja en todas sus clínicas) o "Tu cuenta está bloqueada", con el detalle "Comunícate con el administrador de la clínica.", o "No tienes una clínica activa": solo si la contraseña era correcta.
- `429`: demasiados intentos.

### `POST /api/auth/login/second-factor` — público, solo por la plataforma

**Body:** `{ "secondFactorToken": "...", "code": "123456" }` (el código de la app autenticadora; se aceptan espacios) o `{ "secondFactorToken": "...", "recoveryCode": "abcd-efgh" }` (un código de respaldo; sin importar el guion ni las mayúsculas). Uno de los dos: si no, `400` `errors.code`.

**`200`:** la sesión de plataforma y la cookie, como el login. `user.recoveryCodesLeft` dice cuántos códigos de respaldo quedan: con 2 o menos, la plataforma avisa.

**Reglas:** vale el código del paso actual, del anterior y del siguiente (30 segundos cada uno); un código no sirve dos veces, ni uno anterior al último usado; cada código de respaldo sirve una vez.

**Errores:**
- `401` "El código no es válido". Al quinto seguido, `401` "Demasiados códigos equivocados. Inicia sesión de nuevo", y el pase deja de valer.
- `401` "El tiempo para ingresar el código venció. Inicia sesión de nuevo": el pase venció, no es el último, se anuló o la cuenta ya no es de plataforma activa.
- `409` "Primero configura el segundo factor": la cuenta no lo tiene.
- `404`: por la app de las clínicas, o con la plataforma apagada. Lo mismo en `setup` y `confirm`.

### `POST /api/auth/platform/totp/setup` — público, solo por la plataforma

**Body:** `{ "secondFactorToken": "..." }`. **`200`:** `{ "otpAuthUri": "otpauth://totp/ClinicApp%20%28VALO%29:correo?secret=…&issuer=…&algorithm=SHA1&digits=6&period=30", "secret": "BASE32…" }`. El front muestra el QR del `otpAuthUri` (generado en el navegador) y el secreto para escribirlo a mano. El secreto queda pendiente hasta `confirm`; pedirlo otra vez lo reemplaza. `409` "El segundo factor ya está configurado".

### `POST /api/auth/platform/totp/confirm` — público, solo por la plataforma

**Body:** `{ "secondFactorToken": "...", "code": "123456" }`. **`200`:** `{ accessToken, expiresIn, user, recoveryCodes }`: la sesión, la cookie y los **10 códigos de respaldo, que no se vuelven a mostrar** (formato `abcd-efgh`). Los mismos `401` que el segundo paso; `409` si ya está configurado o si no se pidió el QR.

### `POST /api/auth/platform/recovery-codes` — plataforma

**Body:** `{ "code": "123456" }`, un código de la app. **`200`:** `{ recoveryCodes }`, 10 nuevos; los anteriores dejan de valer. `400` `errors.code` "El código no es válido".

### `POST /api/auth/platform/totp/reset` — plataforma

"Cambiar de teléfono". **Body:** `{ "code": "123456" }`. **`204`:** borra el secreto y los códigos de respaldo; en el próximo ingreso se configura de nuevo. Cierra las demás sesiones de la cuenta; la actual sigue. `400` `errors.code` si el código no vale.

### `POST /api/auth/select-institution` — público, con el pase o la cookie

**Body:** `{ "institutionId": "...", "selectionToken": "..." }`.
- **Con `selectionToken`:** después del login con varias clínicas.
- **Sin él:** cambiar de clínica con la sesión actual (la cookie de renovación), que se cierra.

**`200`:** lo mismo que el login con una clínica, con la cookie nueva. **Errores:** `401` si el pase no vale o venció (o no hay cookie); `403` si no tiene una ficha activa en esa clínica o la clínica está desactivada; `429`, el mismo límite del login.

### `POST /api/auth/refresh` — público, usa la cookie

Renueva la sesión y **rota la cookie**: el token anterior deja de servir. Devuelve `200` con lo mismo que el login, **en la misma clínica**: `401` si la clínica o la ficha se desactivaron. Un cambio de rol, de roles, de alcance o de sedes se aplica aquí.

**Casos especiales:**
- **Dos renovaciones con el mismo token en menos de 30 s** (por ejemplo, dos pestañas): ambas funcionan.
- **Reuso de un token ya reemplazado, pasados esos 30 s:** se trata como robo. Se cierran todas las sesiones del usuario y queda un aviso en el log.

**Error:** `401` "Tu sesión expiró. Inicia sesión de nuevo", con la cookie borrada, si no hay cookie o el token es inválido, está vencido o fue revocado.

### `POST /api/auth/logout` — público, usa la cookie

Invalida el token de refresh y borra la cookie. Responde `204` aunque no haya sesión.

### `GET /api/auth/me`

Devuelve `200` con el `AuthUser` de la sesión. Si el usuario ya no existe o fue desactivado: `401`.

### `PUT /api/auth/me/profile`

Guarda "Mi perfil" y devuelve `200` con el `AuthUser` actualizado.

**Body:** `{ fullName, title, specialty, bio, avatarColor, avatarImage }`.
- `fullName`: obligatorio, hasta 120.
- `title` y `specialty`: hasta 80.
- `bio`: hasta 1000.
- `avatarColor`: `#RRGGBB`.
- `avatarImage`: `null`, o una data URL PNG, JPG, WebP o GIF de hasta 400 000 caracteres (~300 KB).

### `PUT /api/auth/me/username`

Cambia el propio nombre de usuario desde "Mi perfil" y devuelve `200` con el `AuthUser` actualizado. El correo, en cambio, solo lo cambia el admin.

**Body:** `{ "username": "crios" }`. Vacío o `null` lo quita.

**Reglas del nombre de usuario** (las mismas de `usernameSchema` del frontend), en este endpoint y en `/api/users`:
- de 3 a 30 caracteres, empieza con una letra y solo lleva letras sin tilde, números, `.`, `_` y `-` (nunca `@`);
- no puede ser `root`, `system`, `support`, `api`, `null`, `undefined` ni `clinicapp`;
- se guarda en minúsculas: `CRios` y `crios` son el mismo;
- **es único**. Lo garantiza la base con un índice único (`ix_users_username`) y una restricción que exige minúsculas (`ck_users_username_lowercase`), aunque se escriba en la tabla sin pasar por la API. Si dos peticiones guardan el mismo usuario a la vez, una gana y la otra recibe el mismo `409` en `errors.username`. Lo mismo vale para el correo y el profesional vinculado. Como el usuario nunca lleva `@` y el correo siempre, el identificador del login no puede confundir uno con otro.

**Errores:** `400` `errors.username` con el mensaje del formato; `409` `errors.username` "Este nombre de usuario ya está en uso".

### `PUT /api/auth/me/identity`

"Mi perfil" (ADM-05): nombres, apellidos y teléfono de la propia ficha del personal. Devuelve `200` con el `AuthUser` actualizado.

**Body:** `{ firstName, lastName, phone }`. Nombres y apellidos: obligatorios, hasta 80. Teléfono: opcional, con el formato `^+?[d ()-]{7,20}$` (`400` `errors.phone` "Ingresa un teléfono válido"). Con otros nombres, la cuenta y su profesional pasan a mostrarse como "Nombres Apellidos". El documento y las sedes solo los cambia quien tiene el módulo `accesos`, en `PUT /api/staff/:id`.

### `GET /api/auth/options` — público

`{ "passwordRecovery": true }`: si "Recuperar contraseña" puede enviar el correo, es decir, si el correo de la plataforma está configurado (`Messaging:Email:Provider`). Sin correo (P18) es `false`, y los dos logins ocultan "¿Olvidaste tu contraseña?": el personal pide un enlace a su admin ("Restablecer acceso") y las cuentas de plataforma, a otra cuenta de plataforma o al comando del servidor. Usa el límite `Public`.

### `POST /api/auth/password-recovery` — público

**Body:** `{ "identifier": "..." }`, el correo o el nombre de usuario (o `{ "email": "..." }`, por compatibilidad). Responde **siempre `202`**, exista o no la cuenta, para no revelar qué cuentas están registradas.

**Sin correo de la plataforma** (`Messaging:Email:Provider` vacío, P18): responde `202` igual, pero no crea el enlace ni encola nada.

Si la cuenta existe y está activa (ni desactivada ni bloqueada):
- Se genera un enlace de un solo uso, válido 60 minutos: `{Auth:FrontendBaseUrl}/restablecer-contrasena?token=...`.
- Pedir uno nuevo invalida los anteriores.
- **Envío:** por el servicio de mensajería (§ 12): el correo `recuperacion_contrasena` entra a la cola y sale en el momento. Si el correo no está configurado (`Messaging:Email:Provider` vacío), no se envía y queda un aviso en el log; con `log` (desarrollo) el correo completo se escribe en el log.

### `POST /api/auth/password-reset` — público

**Body:** `{ "token": "...", "password": "..." }`.
- `token`: hasta 100 caracteres.
- `password`: de 8 a 128 caracteres.

**`204`:** fija la contraseña, guarda cuándo (`passwordSetAt`: la cuenta deja de estar `pending`) y cierra todas las sesiones del usuario.

Sirve para el personal de una clínica activa y para las cuentas de plataforma activas (PL-01).

**Error:** `400` "El enlace no es válido o ya expiró", con el detalle "Solicita uno nuevo desde «Recuperar contraseña»." o, sin correo, "Pide un enlace nuevo a quien te lo envió."

### `POST /api/auth/access-requests` — público

**Body:** `{ email, fullName, firstName, lastName, requestedUsername, institution, message }`.
- `email`: obligatorio, válido, hasta 254. Se guarda en minúsculas.
- `fullName`: obligatorio, hasta 120. Si llega `firstName`, el nombre completo se arma con `firstName` y `lastName` (los dos juntos, hasta 120: si no, `400` `errors.lastName`).
- `firstName` y `lastName`: opcionales, hasta 80. Sin ellos, se toman de `fullName` (primera palabra como nombres y el resto como apellidos).
- `requestedUsername`: opcional, con las reglas del nombre de usuario (`400` `errors.requestedUsername`). Se guarda en minúsculas, pero **no se reserva**: la disponibilidad se comprueba al crear la cuenta.
- `institution`: hasta 160.
- `message`: hasta 1000.

**`202`, siempre, sin cuerpo:** exista o no una solicitud o una cuenta con ese correo. Con el correo de una cuenta de plataforma (P5) no se guarda nada.
- **Una sola solicitud abierta por correo** (índice único `ix_access_requests_open_email`). Si el correo ya tiene una que no está en `created`, se actualiza (nombres, usuario propuesto, institución y mensaje) y vuelve a `pending`, sin crear otra. Si la anterior ya tiene cuenta (`created`), se crea una nueva.
- Dos envíos simultáneos del mismo correo dejan una sola solicitud.

### Revisión de solicitudes (`access-requests`) — módulo `accesos`

Sin el módulo `accesos`, `403`.

**Solicitud:** `{ id, firstName, lastName, fullName, email, requestedUsername, institution, message, status, createdAt, updatedAt, reviewedAt, reviewedByName, suggestedUserId, suggestedProfessionalId, linkedUserId, linkedUserName }`.
- `reviewedAt` y `reviewedByName`: el último cambio de estado hecho por un admin, y quién.
- `suggestedUserId` o `suggestedProfessionalId`: la persona que el admin eligió al aprobar (una cuenta, o un profesional que todavía no tiene cuenta). Es una anotación: no vincula.
- `linkedUserId` y `linkedUserName`: la cuenta creada o vinculada (solo con `created`).

**Estados (`status`) y cambios permitidos con `PATCH …/status`:**

| Desde | Hacia |
|---|---|
| `pending` | `reviewed`, `approved` o `rejected` |
| `reviewed` | `approved` o `rejected` |
| `approved` | `approved` (para cambiar la persona elegida) o `rejected` |
| `rejected` | `reviewed` ("Volver a revisar") |
| `created` | ninguno: es final |

Cualquier otro cambio: `409` `errors.status`. A `created` solo se llega creando o vinculando la cuenta, siempre con la solicitud en `approved`.

| Endpoint | Respuesta |
|---|---|
| `GET /api/access-requests?status=&search=` | `200` lista, de la última actualizada a la más antigua, sin paginar. `search` busca en el nombre (sin distinguir tildes ni mayúsculas), el correo y el usuario propuesto. Un `status` desconocido: `400` `errors.status`. |
| `PATCH /api/access-requests/:id/status` | `200` solicitud. Body `{ status, suggestedUserId?, suggestedProfessionalId? }`. |
| `POST /api/access-requests/:id/link` | `200` solicitud, en `created` y vinculada. Body `{ userId }`. |

**Reglas del `PATCH`:**
- `status`: `reviewed`, `approved` o `rejected` (otro, también `pending` o `created`: `400` `errors.status`).
- `suggestedUserId` y `suggestedProfessionalId`: solo al aprobar, y uno solo de los dos (si no, `400` `errors.suggestedUserId`). Inexistente: `400` en su campo. Al aprobar sin ninguno, se borra la persona anotada.
- `404` si la solicitud no existe.

**Reglas del `link`:**
- La solicitud tiene que estar `approved`: si no, `409` `errors.status` "Aprueba la solicitud antes de crear o vincular la cuenta".
- Repetirlo con la misma cuenta no cambia nada (`200`). Con otra cuenta: `409` "La solicitud ya está vinculada a otra cuenta".
- `404` si la solicitud o la cuenta no existen; sin `userId`, `400` `errors.userId`.

**Crear la cuenta desde la solicitud:** `POST /api/users` con `accessRequestId`. Ver la gestión de usuarios.

### Roles de acceso (`access-roles`) — módulo `accesos`

**Rol:** `{ id, name, description, active, builtin, modules, userCount }`. `builtin` es `admin`, `recepcion` o `medico` en los tres roles de sistema, o `null`. `userCount`: cuentas que lo tienen (activas o no). Los roles no se borran: se desactivan, y una cuenta con un rol inactivo deja de tener sus módulos.

| Endpoint | Respuesta |
|---|---|
| `GET /api/access-roles/modules` | `200` `[{ id, label, group }]`, los 12 módulos en orden |
| `GET /api/access-roles` | `200` lista: primero Administrador, Recepción y Personal médico; luego por nombre |
| `POST /api/access-roles` | `201` rol |
| `PUT /api/access-roles/:id` | `200` rol. Activar o desactivar es este mismo `PUT` con `active`. `404` si no existe. |

**Body:** `{ name, description, active, modules }`.
- `name`: obligatorio, hasta 80. Repetido sin distinguir mayúsculas ni tildes ("recepcion" = "Recepción"): `409` `errors.name` "Ya existe un rol con ese nombre".
- `description`: hasta 300.
- `modules`: al menos uno, del catálogo (si no, `400` `errors.modules`). Solo se agregan módulos que tiene quien guarda: `409` `errors.modules` "Solo puedes dar acceso a módulos que tú tienes" (quitarlos sí se puede).

**Rol Administrador protegido:** no se renombra (`409` `errors.name`), no se desactiva (`409` `errors.active`) y conserva `accesos` y `administracion` (`409` `errors.modules`). Su descripción y los demás módulos sí se pueden cambiar.

**Al editar un rol:** nadie se quita a sí mismo `accesos`, y siempre queda al menos una cuenta activa con `accesos` y `administracion` (`409` en `modules`, o en `active` si se desactiva). Los cambios de roles y de cuentas que pueden afectar esto se atienden de a uno (candado de la base).

### Gestión de usuarios (`users`) — módulo `accesos`

Módulo `accesos`; sin él, `403` (salvo la disponibilidad del nombre de usuario, que es para cualquier sesión). Las cuentas no se borran: se desactivan.

**Usuario:** `{ id, name, email, username, role, professionalId, professionalName, active, status, passwordSetAt, createdAt, lastLoginAt, accessRoleIds }`. Nunca trae la contraseña ni su hash. `professionalName` es el nombre del profesional vinculado, o `null`.

**Estado (`status`):**

| Valor | Qué es | ¿Inicia sesión? |
|---|---|---|
| `pending` | Activa, pero todavía no eligió su contraseña con el enlace (`passwordSetAt` es `null`). No se guarda: se calcula. | No tiene contraseña |
| `active` | Activa y con contraseña | Sí |
| `inactive` | Desactivada: la persona ya no trabaja en la clínica | No: `403` "Tu cuenta está desactivada" |
| `blocked` | Bloqueada por seguridad, de forma temporal | No: `403` "Tu cuenta está bloqueada" |

`active` sigue llegando por compatibilidad: es `true` con `pending` y `active`.

| Endpoint | Respuesta |
|---|---|
| `GET /api/users` | `200` todas las cuentas, también las inactivas, sin paginar, por nombre |
| `GET /api/users/username-availability?username=…&excludeUserId=…` | `200` `{ available, message }` |
| `POST /api/users` | `201` `{ user, passwordLink: { url, expiresAt, emailQueued } }` |
| `PUT /api/users/:id` | `200` usuario |
| `POST /api/users/:id/password-link` | `200` `{ url, expiresAt, emailQueued }` |

**Disponibilidad del nombre de usuario:** para cualquier sesión (la usan "Gestionar acceso" y "Mi perfil"). `available: false` con `message` si el formato no es válido (el mensaje del formato), si está vacío o si otra cuenta lo usa ("Este nombre de usuario ya está en uso"); `available: true` con `message: null` si está libre. `excludeUserId` es la cuenta que se está editando (su propio usuario no cuenta como ocupado). Para quien no es admin, la cuenta excluida es siempre la suya.

**Body de `POST` y `PUT`:** `{ name, email, username, role, professionalId }`, y en `PUT` además `status` (o `active`).
- `name`: obligatorio, de 3 a 120.
- `email`: obligatorio, válido, hasta 254. Se guarda en minúsculas. Repetido (sin distinguir mayúsculas): `409` `errors.email` "Ya existe una cuenta con ese correo".
- `username`: opcional, con las reglas de `PUT /api/auth/me/username`. Formato inválido: `400` `errors.username`. Repetido (sin distinguir mayúsculas): `409` `errors.username` "Este nombre de usuario ya está en uso". **En el `PUT`, `null` o no enviarlo lo deja como está, y `""` lo quita**, para que quien solo cambia el nombre no lo borre sin querer.
- `role`: `admin`, `recepcion` o `medico`. Otro: `400` `errors.role` "Elige un rol válido".
- `professionalId`: opcional. Inexistente: `400` `errors.professionalId`. Ya vinculado a otra cuenta: `409` `errors.professionalId` "Ese profesional ya tiene una cuenta". `null` desvincula.
- `firstName` y `lastName` (solo `POST`, ADM-05): nombres y apellidos de la persona de la cuenta, hasta 80. Si la cuenta se vincula con un profesional, se usa la persona del profesional y estos se ignoran. Sin ellos, se separa `name` (primera palabra como nombres).
- `accessRequestId` (solo `POST`): la solicitud de acceso de la que sale la cuenta. Tiene que estar `approved`: si no, o si ya tiene cuenta, `409` `errors.accessRequestId`, y no se crea la cuenta. Inexistente: `404`. En la misma transacción la cuenta se crea y la solicitud queda en `created`, vinculada. Si la cuenta falla (por ejemplo, correo repetido), la solicitud no cambia. Dos altas simultáneas para la misma solicitud crean una sola cuenta.
- `sendEmail` (solo `POST`, MSG-01): además de devolver el enlace, lo envía por correo (la invitación). `passwordLink.emailQueued` dice si quedó en la cola: `false` si no se pidió, si el correo no está configurado o si la cuenta no tiene correo.
- `accessRoleIds`: los roles de acceso, al menos uno (`[]`: `400`). Sin enviarlos: al crear, el rol de sistema de su rol base; al editar, se conservan. Inexistente: `400`. Un rol nuevo para la cuenta tiene que estar activo (`409`); los que ya tenía se conservan aunque se hayan desactivado.
- `status` (solo `PUT`): `active`, `inactive` o `blocked`. Otro (también `pending`): `400` `errors.status`. Si no llega, se usa `active` (`true` → `active`, `false` → `inactive`), como antes.

**Contraseña:** una cuenta nueva no tiene contraseña usable y queda `pending`. El `url` (`<FrontendBaseUrl>/restablecer-contrasena?token=…`) es de un solo uso, vale `Auth:InvitationHours` (72 horas) y se usa con `POST /api/auth/password-reset`. Con `sendEmail` también le llega por correo; si no, el admin se lo pasa a la persona. Generar un enlace nuevo invalida el anterior. Una cuenta desactivada o bloqueada: `409` `errors.active`, y tampoco puede usar un enlace que ya tenía.

**Body opcional de `password-link`:** `{ "revokeSessions": true }` además cierra las sesiones abiertas de la cuenta. Es "Restablecer acceso" en el frontend; "Reenviar invitación" y "Solicitar cambio de contraseña" lo mandan sin body (o con `false`). `{ "sendEmail": true }` (MSG-01) además lo envía por correo: la invitación si la persona nunca eligió su contraseña, o el correo de recuperación si ya la tenía; `emailQueued` dice si quedó en la cola.

**Escalada de privilegios (ADM-03), en `POST` y `PUT`:**
- Solo se asignan roles cuyos módulos tiene quien hace el cambio: `409` `errors.accessRoleIds` "Solo puedes dar acceso a módulos que tú tienes".
- Solo una cuenta con rol base `admin` da el rol de sistema Administrador (`409` `errors.accessRoleIds`) o el rol base `admin` (`409` `errors.role`).
- **El correo de una cuenta de plataforma** (PL-01, P5) no se puede usar al crear ni al editar: `400` `errors.email` "No se puede usar este correo. Usa otro.", sin decir por qué.
- Quien no tiene rol base `admin` no puede editar ni pedir un enlace de contraseña para una cuenta con rol base `admin` o con módulos que no tiene: `403` "No puedes gestionar una cuenta con más permisos que los tuyos". Con el enlace se elige la contraseña de esa cuenta: sin esta regla se podría tomar una cuenta con más permisos.

**Reglas del `PUT`:**
- El admin no puede desactivarse, bloquearse ni quitarse el rol a sí mismo: `409` "No puedes desactivar tu propia cuenta", "No puedes bloquear tu propia cuenta" (en `errors.status`, o en `errors.active` si se mandó `active`) o `errors.role` "No puedes quitarte el rol de administrador".
- Nadie se quita a sí mismo `accesos`: `409` `errors.accessRoleIds` "No puedes quitarte el acceso a Personal y accesos".
- Siempre queda al menos una cuenta activa con `accesos` y `administracion`: `409` "Debe quedar al menos una cuenta activa con acceso a Personal y accesos y a Administración".
- Siempre queda al menos un admin activo: `409` "Debe quedar al menos un administrador activo". Bloquear cuenta igual que desactivar. Con la regla anterior solo se alcanza si quien llama ya perdió el rol y su access token aún no vence.
- Desactivar, bloquear o cambiar el rol cierra las sesiones de esa cuenta (revoca sus tokens de refresh). El access token que ya tenga sigue valiendo hasta 15 minutos (decisión aceptada).

## 5. `treatments`

**Tratamiento (`Treatment`):**

```json
{
  "id": "0199…",
  "name": "Endodoncia unirradicular",
  "category": "Endodoncia",
  "description": "Tratamiento de conducto de una raíz.",
  "durationMinutes": 60,
  "price": 120.00,
  "active": true,
  "consumption": [ { "itemId": "0199…", "quantity": 2 } ],
  "createdAt": "2026-11-15T18:10:00Z"
}
```

**Body de `POST` y `PUT`:** todos los campos menos `id` y `createdAt`.
- `name`: 2 a 120.
- `category`: 2 a 80.
- `description`: hasta 1000.
- `durationMinutes`: 5 a 1440.
- `price`: 0 a 99 999 999,99.
- `consumption`: hasta 50 líneas; si no viene, se toma como `[]`. En cada línea, `itemId` es obligatorio y `quantity` va de 1 a 10 000.
  - Insumo inexistente: `400` "El insumo no existe", en `errors["consumption[1].itemId"]`.
  - Insumo repetido: `400` "Insumo repetido: suma las cantidades en una sola línea", en el mismo campo.

| Endpoint | Detalle |
|---|---|
| `GET /api/treatments?page&pageSize&search` | `200` paginado, ordenado por nombre. `search` busca en nombre y categoría. |
| `GET /api/treatments?active=true` | `200` con la lista de **todos** los activos, sin paginar (selectores de la historia clínica) |
| `GET /api/treatments/:id` | `200`, o `404` "Tratamiento no encontrado" |
| `POST /api/treatments` | `201` con el tratamiento y el encabezado `Location`; `400` |
| `PUT /api/treatments/:id` | `200`; `400`, `404`. Los insumos se reemplazan por los del body. |
| `DELETE /api/treatments/:id` | `204` (también borra sus insumos); `404`; `409` "Este tratamiento ya se usó. Desactívalo en su lugar." si aparece en una cita, un tratamiento realizado, o en el plan o una atención de una historia clínica. |


### Tratamientos realizados (`treatment-assignments`)

**Tratamiento realizado (`TreatmentAssignment`):**

```json
{
  "id": "0199…", "treatmentId": "0199…", "treatmentName": "Endodoncia",
  "patientId": "0199…", "patientName": "María Pérez",
  "totalSessions": 1, "completedSessions": 1, "status": "completado",
  "startDate": "2026-11-17", "tooth": "26",
  "sourceEncounterId": "8f1c…", "price": 35.00, "sourceKey": "8f1c…:4b2a…"
}
```

| Endpoint | Módulo | Detalle |
|---|---|---|
| `GET /api/treatments/:id/assignments` | `tratamientos` | `200` lista, del más reciente al más antiguo; `404` |
| `GET /api/treatment-assignments?patientId=` | varios: `tratamientos`, `historia_clinica`, `finanzas`, `pacientes` | `200` lista, del más reciente al más antiguo; `400` sin `patientId` |
| `POST /api/treatment-assignments` | `historia_clinica` | Ver abajo |

**Registrar (`POST /api/treatment-assignments`):** body `{ treatmentId, patientId, date, tooth, sourceEncounterId, sourceKey, price }` (`CreateAssignmentInput`).
- Crea el tratamiento realizado ya `completado`, 1 de 1 sesión. `price` de 0 a 99 999 999,99; si no viene, el precio del catálogo.
- **Descuenta los insumos** del tratamiento (`consumption`) por FEFO, con movimientos de salida que llevan `treatmentAssignmentId`, `patientId` y el motivo "Tratamiento realizado: <nombre>". **Si el stock no alcanza, se registra igual**: descuenta lo que hay y deja un aviso en el log.
- **Idempotente por `sourceKey`:** si ya existe, `200` con el existente y sin volver a descontar. Diez reintentos simultáneos registran y descuentan una sola vez. El mismo `sourceKey` con otro paciente o tratamiento: `409` (`errors.sourceKey`).
- `201`; `404` "Tratamiento no encontrado"; `400` tratamiento inactivo, paciente inexistente o dado de baja, fecha futura, precio fuera de rango o `sourceEncounterId` que no es UUID.

## 6. `inventory`

### Insumos

**Insumo (`InventoryItem`):**

```json
{
  "id": "0199…",
  "name": "Guantes de nitrilo",
  "category": "Protección",
  "unit": "caja",
  "kind": "consumible",
  "minStock": 5,
  "unitCost": 8.50,
  "supplier": "Dental Sur",
  "stock": 13,
  "createdAt": "2026-11-15T18:10:00Z"
}
```

**Body de `POST` y `PUT`:** `{ name, category, unit, kind, minStock, unitCost, supplier }`.
- `name`: 2 a 120.
- `category`: 2 a 80.
- `unit`: obligatoria, hasta 30.
- `kind`: `consumible` o `instrumental`.
- `minStock`: 0 a 1 000 000.
- `unitCost`: 0 a 99 999 999,99.
- `supplier`: texto libre opcional, hasta 120.

El stock **no** se envía: nace en 0 y solo cambia con movimientos.

| Endpoint | Detalle |
|---|---|
| `GET /api/inventory/items?page&pageSize&search` | `200` paginado, ordenado por nombre. `search` busca en nombre, categoría y proveedor. |
| `GET /api/inventory/items/options` | `200` con **todos** los insumos, sin paginar y por nombre, solo `{ id, name, unit, kind }`: para los selectores (tratamientos, órdenes de compra, esterilización) en una sola petición. Los tres roles. |
| `GET /api/inventory/items/:id` | `200`, o `404` "Insumo no encontrado" |
| `POST /api/inventory/items` | `201` con `stock: 0` y `Location`; `400` |
| `PUT /api/inventory/items/:id` | `200`; `400`, `404`. No cambia el stock. |
| `DELETE /api/inventory/items/:id` | `204`; `404`. `409` "No se puede eliminar: el insumo tiene movimientos o está en uso" si tiene movimientos o lotes, o aparece en una orden de compra, un ciclo de esterilización o un tratamiento. |

### Movimientos y lotes

**Movimiento (`StockMovement`):**

```json
{
  "id": "0199…",
  "itemId": "0199…",
  "type": "salida",
  "quantity": 3,
  "reason": "Uso en consultorio 1",
  "lotId": "0199…",
  "treatmentAssignmentId": null,
  "patientId": null,
  "purchaseOrderId": null,
  "createdAt": "2026-11-15T18:12:00Z"
}
```

**Lote (`StockLot`):**

```json
{
  "id": "0199…",
  "itemId": "0199…",
  "quantity": 7,
  "expirationDate": "2027-01-31",
  "purchaseOrderId": null,
  "receivedAt": "2026-11-15T18:11:00Z"
}
```

`quantity` es la cantidad que queda en el lote. `expirationDate` es `null` si el lote no vence.

**`GET /api/inventory/items/:id/movements`:** `200` con la lista, del más reciente al más antiguo; `404` si el insumo no existe.

**`POST /api/inventory/items/:id/movements`:** registra un movimiento manual.

Body: `{ type, quantity, reason, expirationDate }`.
- `type`: `entrada` o `salida`.
- `quantity`: 1 a 1 000 000.
- `reason`: 3 a 300 caracteres.
- `expirationDate`: `"YYYY-MM-DD"`, `""` o `null`. Solo se usa en las entradas.

Qué hace según el tipo:
- **Entrada:** crea un lote nuevo con esa cantidad y ese vencimiento.
- **Salida:** descuenta por FEFO. Si abarca varios lotes, crea un movimiento por lote y la respuesta es el primero.

Responde `201` con el movimiento.

Errores:
- `400`: validación.
- `400` "Stock insuficiente. Disponible: N", con `errors.quantity`: la salida supera el stock. No cambia nada.
- `404`: el insumo no existe.

**`GET /api/inventory/items/:id/lots`:** `200` con los lotes, incluidos los vacíos, en orden FEFO; `404` si el insumo no existe.

### Proveedores

**Proveedor (`Supplier`):** `{ id, name, contactName, phone, email, address, notes, createdAt }`. Todos son opcionales (`null`) salvo `name`.

**Body de `POST` y `PUT`:** los mismos campos, sin `id` ni `createdAt`.
- `name`: 2 a 120.
- `contactName`: hasta 120.
- `phone`: hasta 30.
- `email`: correo válido o vacío, hasta 254; se guarda en minúsculas.
- `address`: hasta 250.
- `notes`: hasta 1000.
- Los campos que llegan como `""` se guardan como `null`.

| Endpoint | Detalle |
|---|---|
| `GET /api/inventory/suppliers` | `200` con la lista completa, sin paginar, ordenada por nombre |
| `POST /api/inventory/suppliers` | `201`; `400` |
| `PUT /api/inventory/suppliers/:id` | `200`; `400`, `404` "Proveedor no encontrado" |
| `DELETE /api/inventory/suppliers/:id` | `204`; `404`. `409` "No se puede eliminar: el proveedor tiene órdenes de compra asociadas". |

### Órdenes de compra

**Orden (`PurchaseOrder`):**

```json
{
  "id": "0199…",
  "supplierId": "0199…",
  "status": "pendiente",
  "notes": "Pedido mensual",
  "lines": [
    { "itemId": "0199…", "quantity": 20, "unitCost": 8.75, "expirationDate": "2027-06-30" },
    { "itemId": "0199…", "quantity": 4, "unitCost": 12.00, "expirationDate": null }
  ],
  "createdAt": "2026-11-15T18:20:00Z",
  "receivedAt": null
}
```

| Endpoint | Detalle |
|---|---|
| `GET /api/inventory/purchase-orders` | `200` con la lista completa, sin paginar, de la más reciente a la más antigua, con sus líneas en el orden en que se crearon |
| `POST /api/inventory/purchase-orders` | Ver abajo |
| `POST /api/inventory/purchase-orders/:id/receive` | Ver abajo |
| `POST /api/inventory/purchase-orders/:id/cancel` | `200` con la orden `cancelada`; no mueve stock. `404`, y `409` "Solo se pueden cancelar órdenes pendientes". |

**Crear (`POST /api/inventory/purchase-orders`):** `201` con la orden en estado `pendiente`. No mueve stock.

Body: `{ supplierId, lines, notes }`.
- `supplierId`: obligatorio.
- `lines`: de 1 a 100. En cada línea:
  - `itemId`: obligatorio.
  - `quantity`: ≥ 1.
  - `unitCost`: ≥ 0.
  - `expirationDate`: `"YYYY-MM-DD"` o `""`.
- `notes`: hasta 1000.

Errores `400`: validación, `errors.supplierId` "El proveedor no existe" o `errors["lines[0].itemId"]` "El insumo no existe".

**Recibir (`POST /api/inventory/purchase-orders/:id/receive`):** `200` con la orden `recibida` y su `receivedAt`.
- Por cada línea crea un lote y un movimiento de entrada, con el motivo "Recepción de orden de compra #&lt;id&gt;".
- Todo ocurre en una transacción: si algo falla, no se recibe nada.
- La orden queda bloqueada mientras se recibe: dos recepciones simultáneas no duplican el stock.

Errores: `404` "Orden de compra no encontrada", y `409` "Solo se pueden recibir órdenes pendientes".

### Ciclos de esterilización

**Ciclo (`SterilizationCycle`):**

```json
{
  "id": "0199…",
  "itemIds": ["0199…"],
  "performedAt": "2026-11-14",
  "result": "aprobado",
  "responsibleProfessionalId": "0199…",
  "notes": "Autoclave 1",
  "createdAt": "2026-11-15T18:30:00Z"
}
```

| Endpoint | Detalle |
|---|---|
| `GET /api/inventory/sterilization-cycles` | `200` con la lista completa, sin paginar, por fecha del ciclo de la más reciente a la más antigua |
| `POST /api/inventory/sterilization-cycles` | Ver abajo |

**Crear (`POST /api/inventory/sterilization-cycles`):** `201`. Body: `{ itemIds, performedAt, result, responsibleProfessionalId, notes }`.
- `itemIds`: de 1 a 200; los repetidos se unen.
- `performedAt`: `"YYYY-MM-DD"`, obligatoria y no futura según el día de hoy en la zona horaria de la clínica (`Clinic:TimeZone`).
- `result`: `aprobado` o `fallido`.
- `responsibleProfessionalId`: obligatorio; debe ser un profesional existente y activo (`400` en `errors.responsibleProfessionalId`).
- `notes`: hasta 1000.

Errores `400`: validación, `errors.itemIds` "Alguno de los instrumentos seleccionados no existe", o "«nombre» no es instrumental esterilizable".

**Pendientes de `inventory`:**
- Las llaves foráneas de los movimientos ya están (pacientes, profesionales y tratamientos realizados).
- Desactivar insumos en lugar de borrarlos.
- Más de 100 insumos en los selectores y en "Stock crítico" (el frontend pide `pageSize: 100`).

## 7. `patients`

**Paciente (`Patient`)**, con la forma de `patient.types.ts`:

```json
{
  "id": "0199…",
  "clinicalRecordNumber": "HC-000123",
  "firstName": "María",
  "lastName": "Pérez",
  "documentId": "1710034065",
  "documentType": "cedula",
  "birthDate": "1990-05-12",
  "gender": "femenino",
  "maritalStatus": "",
  "occupation": "", "company": "", "nationality": "Ecuatoriana",
  "phone": "0991234567", "email": "", "address": "", "city": "Quito",
  "notes": "",
  "notificationsEnabled": true,
  "notificationsConsentAt": "2026-11-17T15:00:00Z",
  "emergencyContactName": "", "emergencyContactRelationship": "", "emergencyContactPhone": "",
  "insuranceProvider": "", "insurancePolicy": "",
  "consentSigned": false,
  "treatmentStatus": "activo",
  "lastVisitAt": "",
  "createdAt": "2026-11-17T15:00:00Z",
  "deletedAt": null
}
```

- **`clinicalRecordNumber`:** lo asigna el servidor con una secuencia de PostgreSQL y nunca cambia; `PUT` lo ignora.
- **Textos opcionales:** van como `""`, no `null`. Las fechas vacías también van como `""`.
- **`deletedAt`:** `null` si el paciente está activo (baja lógica).
- **`notificationsConsentAt`** (MSG-03): cuándo se marcó `notificationsEnabled` (el consentimiento para recibir avisos de citas por WhatsApp o correo). Lo pone el servidor: al crear o al pasar de `false` a `true`, la fecha de ese momento; al pasar a `false`, `null`; si ya estaba marcado, no cambia. Los pacientes anteriores a MSG-03 lo tienen en `null` y reciben avisos igual. No va en el body.

**Body de `POST` y `PUT`:** los campos de `patientSchema`, sin `id`, `clinicalRecordNumber`, `createdAt` ni `deletedAt`.
- **Obligatorios:**
  - `firstName` y `lastName`: 2 a 80;
  - `documentId`: 5 a 20;
  - `birthDate`: no futura y desde 1900;
  - `gender`: `femenino`, `masculino` u `otro`.
- **Opcionales:**
  - `documentType`: `cedula`, `pasaporte`, `otro`, `""` o `null` (sin indicar: la respuesta trae `null`). Con `cedula`, `documentId` debe ser una cédula ecuatoriana válida (10 dígitos, provincia, tercer dígito y verificador), igual que `isEcuadorianId` del frontend;
  - `phone` y `emergencyContactPhone`: vacíos, o con al menos 7 dígitos (hasta 30 caracteres; se aceptan `+`, espacios, guiones, paréntesis y `ext.`);
  - `maritalStatus`: `""` o una de 5 opciones;
  - `email`: correo válido o `""`;
  - `treatmentStatus`: una de 4 opciones, `activo` por defecto;
  - `lastVisitAt`: no futura;
  - `notificationsEnabled`: `true` si no viene;
  - máximos de largo de `patientSchema`; `notes` hasta 2000.

| Endpoint | Módulo | Detalle |
|---|---|---|
| `GET /api/patients?page&pageSize&search&status&gender&registeredFrom&registeredTo` | varios: `pacientes`, `citas`, `historia_clinica`, `tratamientos`, `finanzas`, `mensajeria` | `200` paginado, sin los dados de baja, del más reciente al más antiguo. `search` no distingue mayúsculas ni tildes y busca en nombres y apellidos (en cualquier orden), cédula, teléfono y N.° de historia (`HC-000123`). Filtros: `status` (estado del tratamiento), `gender`, y `registeredFrom`/`registeredTo` (días de la clínica, inclusivos, sobre la fecha de registro). `400` con un valor o una fecha inválidos, o `registeredFrom > registeredTo`. |
| `GET /api/patients?deleted=true` | los mismos + rol `admin` | `200` paginado de los **dados de baja**, del más reciente en darse de baja al más antiguo (para reactivarlos). Acepta los mismos filtros. `403` para los demás roles. |
| `GET /api/patients/:id` | los mismos que la lista | `200` (también si está dado de baja, con `deletedAt`); `404` "Paciente no encontrado" |
| `POST /api/patients` | `pacientes` | `201` con `Location`; `400`; `409` "Ya existe un paciente con esta cédula" con `errors.documentId` |
| `PUT /api/patients/:id` | varios: `pacientes`, `historia_clinica` | `200`; `400`; `404`. `409` si la cédula **cambió** a una que ya usa otro paciente activo, o si el paciente está dado de baja ("Reactiva al paciente antes de editarlo"). |
| `DELETE /api/patients/:id` | `pacientes` + rol `admin` o `recepcion` | `204`. **Baja lógica:** el paciente deja de aparecer en la lista y en la búsqueda, pero se conserva. Repetirla responde `204`. |
| `POST /api/patients/:id/restore` | `pacientes` + rol `admin` | `200` con el paciente reactivado; `404`; `409` si otro paciente activo ya usa su cédula |

**Cédulas repetidas:** la base no exige cédula única, porque los datos de la clínica que se importarán tienen repetidas. La regla la aplica la API, con un candado por cédula para que dos altas simultáneas no pasen las dos.
## 8. `professionals` y `rooms`

Catálogos de la agenda. **No se borran:** se desactivan (`active: false`), porque tienen citas, atenciones y ciclos que deben seguir mostrando su nombre. Las listas devuelven también los inactivos; el frontend debe ofrecer solo los activos en los selectores.

**Profesional (`Professional`):**

```json
{ "id": "0199…", "name": "Dra. Carla Ríos", "specialty": "Odontología general", "registrationNumber": "MSP-17-04581", "active": true, "userId": "0199…", "professionalTypeId": null, "specialtyIds": ["0199…"],
  "status": "ACTIVE", "effectiveStatus": "VACATION", "currentAbsence": { "id": "0199…", "type": "VACATION", "from": "2026-12-01", "to": "2026-12-05" } }
```

- `userId`: el usuario de la app vinculado (o `null`). Es el `professionalId` que devuelve `/auth/me`.
- `status` (ADM-06): `ACTIVE`, `INACTIVE` o `RETIRED` (retirado es inactivo para todo, con otra etiqueta). `active` es `status = ACTIVE`: en la base es una columna generada. En `POST`/`PUT` se manda `status`; sin él, `active` (`true` → `ACTIVE`, `false` → `INACTIVE`).
- `effectiveStatus`: el estado **de hoy** (hora de la clínica). `INACTIVE` y `RETIRED` mandan; si no, `VACATION` o `LEAVE` cuando hoy está dentro de un periodo (§ Vacaciones y permisos); si no, `ACTIVE`. `currentAbsence`: ese periodo, `{ id, type, from, to }`, o `null`.
- `specialtyIds` y `professionalTypeId` (ADM-04): sus especialidades y su tipo, del catálogo (§ Catálogos de profesionales). `specialty` es el **texto calculado** de sus especialidades: los nombres en orden alfabético, unidos con " · " (hasta 250). Se recalcula al guardar el profesional y al renombrar una especialidad.

**Consultorio (`Room`):** `{ "id": "0199…", "name": "Consultorio 1", "active": true }`.

| Endpoint | Módulo | Detalle |
|---|---|---|
| `GET /api/professionals` | con sesión | `200` lista completa, sin paginar, por nombre |
| `GET /api/professionals/:id` | con sesión | `200`; `404` "Profesional no encontrado" |
| `POST /api/professionals` | `accesos` + rol `admin` | `201`. Body: `{ name (3-120), specialtyIds?, professionalTypeId?, specialty?, registrationNumber? (≤40), active? (true), userId? }` (ver abajo) |
| `PUT /api/professionals/:id` | `accesos` + rol `admin` | `200` con `futureAppointments`: cuántas citas no canceladas tiene desde ahora, para avisar al desactivarlo. `400` (`errors.userId` "El usuario no existe"); `404`; `409` "Ese usuario ya está vinculado a otro profesional". `userId: null` desvincula. |
| `GET /api/rooms` | con sesión | `200` lista completa, por nombre |
| `POST /api/rooms` | `administracion` | `201`. Body: `{ name (2-60), active? }`. `409` "Ya existe un consultorio activo con ese nombre" (`errors.name`, sin distinguir mayúsculas). |
| `PUT /api/rooms/:id` | `administracion` | `200`; `400`, `404`, `409` |

**Especialidades y tipo al crear o editar (ADM-04), de dos formas:**
- **Con `specialtyIds`** (perfil profesional): ids del catálogo, al menos uno. Se guarda también `professionalTypeId` (`null` = sin tipo). El texto `specialty` se ignora. Reglas, las mismas del frontend (`specialtySelectionError`):
  - ids que no existen: `400` `errors.specialtyIds` o `errors.professionalTypeId`; lista vacía: `400` `errors.specialtyIds`;
  - una especialidad nueva para el profesional tiene que estar activa (`409` `errors.specialtyIds`), y un tipo nuevo también (`409` `errors.professionalTypeId`);
  - una especialidad con tipos compatibles solo se asigna a un profesional de uno de esos tipos (`409` `errors.specialtyIds`);
  - lo que el profesional ya tenía se conserva aunque se haya desactivado (o, con el mismo tipo, aunque deje de ser compatible);
  - el texto calculado no puede pasar de 250 caracteres (`400`).
- **Solo con `specialty`** (compatibilidad): el texto se separa por "·"; cada nombre se vincula con la especialidad del mismo nombre (sin distinguir mayúsculas ni tildes) o se crea sin clasificar. El tipo se conserva. Obligatorio, de 2 a 250.

**En desarrollo,** si las tablas están vacías, se crean los 3 profesionales y los 3 consultorios del modo mock, con sus especialidades en el catálogo, y `medico@clinica.com` queda vinculado a la Dra. Carla Ríos.

### Catálogos de profesionales (`professional-types` y `specialties`, ADM-04)

Leer: cualquier sesión. Crear y editar: módulo `administracion`. **No se borran: se desactivan**; un elemento inactivo no se ofrece para asignaciones nuevas, pero quien ya lo tiene lo conserva.

**Tipo (`ProfessionalType`):** `{ id, name, description, active, professionalCount }`.
**Especialidad (`Specialty`):** `{ id, name, description, active, professionalTypeIds, professionalCount }`. `professionalTypeIds`: los tipos que la usan; vacío, sirve para cualquiera. `professionalCount`: profesionales que la tienen, activos o no.

| Endpoint | Respuesta |
|---|---|
| `GET /api/professional-types` | `200` todos, por nombre |
| `POST /api/professional-types` | `201`. Body `{ name, description, active }` |
| `PUT /api/professional-types/:id` | `200`; `404`. Activar o desactivar es este `PUT`. |
| `GET /api/specialties` | `200` todas, por nombre |
| `POST /api/specialties` | `201`. Body `{ name, description, active, professionalTypeIds }` |
| `PUT /api/specialties/:id` | `200`; `404`. Al renombrarla se recalcula el texto de sus profesionales. |

**Reglas:**
- `name`: obligatorio, hasta 80. Repetido sin distinguir mayúsculas ni tildes: `409` `errors.name` "Ya existe un tipo profesional con ese nombre" o "Ya existe esta especialidad".
- `description`: hasta 300.
- `professionalTypeIds`: un tipo que no existe, `400`; un tipo inactivo nuevo, `409` (los que ya tenía se conservan).

**Migración `CatalogosProfesionales`:** los textos de especialidad que ya existían se separaron por "·": cada nombre distinto quedó como especialidad sin clasificar, vinculada a sus profesionales.

### Ficha del personal (`staff`, ADM-05) — módulo `accesos`

Cada **persona** del personal tiene su ficha: nombres, apellidos, documento, teléfono y sedes asignadas. Se vincula con su **cuenta** (0 o 1) y con su **profesional** (0 o 1), y tiene al menos uno de los dos. Una cuenta y el profesional vinculado a ella (`professionalId`) son la misma persona, y la API lo mantiene al vincular y desvincular, desde `/users` o desde `/professionals`:
- **al vincular** una cuenta con un profesional que tenía su propia ficha, queda la de la cuenta, con lo que le faltaba (documento, teléfono) y las sedes de las dos;
- **al desvincular**, la cuenta conserva su ficha y el profesional recibe una nueva con los mismos nombres (el documento no se copia: es único).

**Persona (`StaffMember`):** `{ id, firstName, lastName, displayName, documentType, documentNumber, phone, branchIds, scope, user, professional }`. `user` tiene la forma de `GET /api/users` y `professional` la de `GET /api/professionals` (o `null`). `displayName`: el nombre del profesional o, si no tiene, el de la cuenta.

| Endpoint | Respuesta |
|---|---|
| `GET /api/staff` | `200` todo el personal, por nombre, sin paginar |
| `GET /api/staff/:id` | `200`; `404` "Persona no encontrada" |
| `POST /api/staff` | `201` persona. "Registrar profesional": crea la persona y su profesional; `professional` es obligatorio (`400`). |
| `PUT /api/staff/:id` | `200` `{ person, futureAppointments }`. La ficha completa, **en una transacción**: si falla una regla, no cambia nada. `futureAppointments`: citas futuras del profesional si se desactivó. |

**Body:** `{ firstName, lastName, documentType, documentNumber, phone, branchIds, scope, professional }`.
- `firstName` y `lastName`: obligatorios, hasta 80. Si cambian, la cuenta y el profesional pasan a mostrarse como "Nombres Apellidos".
- `documentType`: `cedula`, `pasaporte`, `extranjero`, `ruc` u `otro` (por defecto). `documentNumber`: hasta 20, opcional.
  - La **cédula se valida** con el mismo algoritmo y los mismos mensajes del frontend (provincia, tercer dígito, código consular 30, secuencias y dígito verificador): `400` `errors.documentNumber`. Solo si el documento cambió: un dato viejo no bloquea la ficha.
  - Único por tipo cuando no está vacío: `409` `errors.documentNumber` "Ya existe una persona con ese documento".
- `phone`: opcional, `^+?[d ()-]{7,20}$` (`400` `errors.phone`).
- `branchIds`: sedes asignadas. Sin enviarlas, se conservan. Una que no existe: `409` `errors.branchIds`. Una inactiva que la persona no tenía, también (ADM-07); la que ya tenía se conserva.
- `scope` (MC-03): `clinica` (toda la clínica) o `sedes` (solo sus sedes). Sin enviarlo, se conserva. `400` `errors.scope` "El administrador siempre ve toda la clínica" o "Asigna al menos una sede". Con otro alcance, o con otras sedes cuando el alcance es `sedes`, se cierran las sesiones de la persona **en esta clínica**; guardar sin cambiarlos no cierra nada.
- `professional`: `{ registrationNumber (≤40), professionalTypeId, specialtyIds, status }` (`status`: `ACTIVE`, `INACTIVE` o `RETIRED`; se sigue aceptando `active`), con las reglas de especialidades y tipo de `/professionals`. Sin él, el profesional (si tiene) no cambia; con él, se actualiza o, si la persona no tenía, se crea y se vincula con su cuenta.

**Migración `FichaPersonal`:** una persona por cada cuenta (junto con su profesional, si estaba vinculado) y una por cada profesional sin cuenta. Nombres: primera palabra como nombres y el resto como apellidos. Documento `otro`, vacío.

### Vacaciones y permisos (`absences`, ADM-06)

No son un estado guardado: son **periodos** con tipo y fechas. El estado "de vacaciones hoy" se calcula (`effectiveStatus`), así que no hace falta una tarea que cambie estados al terminar el periodo.

**Periodo (`Absence`):** `{ id, professionalId, professionalName, type, from, to, note, createdAt }`. `type`: `VACATION` o `LEAVE`. `from` y `to`: `"YYYY-MM-DD"`, inclusivas, en hora de la clínica.

| Endpoint | Módulo | Respuesta |
|---|---|---|
| `GET /api/professionals/:id/absences` | `accesos` | `200` sus periodos, del más reciente al más antiguo; `404` "Profesional no encontrado" |
| `POST /api/professionals/:id/absences` | `accesos` | `201` `{ absence, conflictingAppointments }` |
| `PUT /api/professionals/:id/absences/:absenceId` | `accesos` | `200` `{ absence, conflictingAppointments }`; `404` "Ausencia no encontrada" |
| `DELETE /api/professionals/:id/absences/:absenceId` | `accesos` | `204`; `404`. Volver a "Activo" en el perfil borra el periodo actual. |
| `GET /api/absences?from=YYYY-MM-DD&to=YYYY-MM-DD` | `citas` o `accesos` | `200` los periodos que tocan el rango, con el nombre del profesional, por fecha de inicio. Para el calendario de Citas. |

**Body de `POST` y `PUT`:** `{ type, from, to, note? }`.
- `type`: obligatorio, `VACATION` o `LEAVE` (`400` "Elige vacaciones o permiso").
- `from`, `to`: obligatorias, `YYYY-MM-DD`. `to < from` → `400` `errors.to`. `note`: hasta 300.
- Dos periodos del mismo profesional **no se cruzan**: `409` `errors.from` "El periodo se cruza con otra ausencia del profesional". Los bordes son inclusivos: uno que termina el 5 y otro que empieza el 6 son válidos. Un candado de PostgreSQL por profesional evita que dos altas a la vez se crucen.
- `conflictingAppointments`: citas **no canceladas** del profesional que caen dentro del periodo. **No se cancelan solas**: el frontend avisa para revisarlas en Citas.

**`GET /api/absences`:** `from` y `to` obligatorias (`400`); `to < from` o más de 366 días → `400` `errors.to`.

**Migración `AusenciasProfesionales`:** `professionals.status` se llenó desde `active`, que pasó a ser `GENERATED ALWAYS AS (status = 'ACTIVE') STORED`. Tabla `professional_absences`, con índice por `(professional_id, start_date)`.

## 9. `appointments` y `schedule-blocks`

**Hora de la clínica:** el frontend envía `date` (`"YYYY-MM-DD"`) y `startTime`/`endTime` (`"HH:mm"`) tal como los escribe el usuario. La API los convierte a UTC con la zona de la clínica (`Clinic:TimeZone`) y devuelve `start`/`end` en ISO UTC. Ejemplo: 09:00 en Ecuador → `"…T14:00:00Z"`.

**Cita (`Appointment`):**

```json
{
  "id": "0199…", "patientId": "0199…", "patientName": "María Pérez", "professionalId": "0199…",
  "treatmentId": null, "roomId": "0199…",
  "start": "2026-12-01T14:00:00Z", "end": "2026-12-01T14:30:00Z",
  "status": "programada", "notes": "Control", "createdAt": "2026-11-17T20:00:00Z"
}
```

`patientName` ("Nombres Apellidos", también si el paciente está dado de baja) viene en la lista, el detalle y las respuestas de crear, editar y cambiar estado: la agenda muestra los nombres sin cargar a todos los pacientes. Se pide con una sola consulta por respuesta.

**Body de `POST` y `PUT`** (`appointmentSchema`): `{ patientId, professionalId, treatmentId?, roomId?, date, startTime, endTime, notes? }`.
- `treatmentId` y `roomId` aceptan `""` o `null` cuando no se eligen.
- El paciente debe existir y estar activo; el profesional, el consultorio y el tratamiento deben existir y estar activos. Al editar, solo se revisa lo que cambió.
- La hora de fin debe ser posterior a la de inicio, con una duración de 5 minutos a 12 horas. Se permiten citas en el pasado, para registrar tarde.
- `notes`: hasta 1000.

**Choques (`409` con `errors.startTime`).** Se revisan en este orden, con los mensajes del mock:
1. "El profesional ya tiene una cita agendada en ese horario"
2. "El consultorio ya está ocupado en ese horario"
3. "El profesional tiene un bloqueo de horario en ese rango"
4. "El consultorio tiene un bloqueo de horario en ese rango"

Cuenta como ocupado toda cita **no cancelada** y todo bloqueo. Dos citas pegadas (una termina a las 10:00 y otra empieza a las 10:00) no chocan. Si dos personas agendan a la vez el mismo horario, un candado de PostgreSQL por profesional y por consultorio hace que una reciba `201` y la otra `409`.

**Vacaciones y permisos (ADM-06, `409` con `errors.professionalId`).** Después de los choques: no se crea una cita, ni se mueve a otro profesional u otro día, si el profesional está ausente esa fecha: "El profesional estará de vacaciones en la fecha seleccionada." o "El profesional tendrá un permiso en la fecha seleccionada.". Editar, cancelar o completar una cita que ya estaba dentro de un periodo sí se permite. Un profesional `RETIRED` es inactivo: "El profesional está inactivo".

| Endpoint | Detalle |
|---|---|
| `GET /api/appointments?from&to&patientId&professionalId` | `200` lista sin paginar, por inicio. `from`/`to` son fechas de la clínica, inclusivas (las dos o ninguna); **sin rango devuelve todas**. Con `patientId`, de la más reciente a la más antigua. `400` si `from > to`. |
| `GET /api/appointments/:id` | `200`; `404` "Cita no encontrada" |
| `POST /api/appointments` | `201` (`programada`); `400`; `409` choque |
| `PUT /api/appointments/:id` | `200`; `400`; `404`; `409` choque (sin contar la propia cita) o "Solo se pueden editar citas programadas o confirmadas". Si cambia la fecha, la hora o el profesional, el paciente recibe un aviso de cambio de horario (§ 12). |
| `PATCH /api/appointments/:id/status` | Body `{ status }`. `200`; `400` estado desconocido; `404`; `409` cambio no permitido. Repetir el mismo estado responde `200` sin cambios. |

**Cambios de estado permitidos** (los botones del detalle de la cita): `programada → confirmada`; `programada` o `confirmada` → `completada`, `no_asistio` o `cancelada`. `cancelada`, `completada` y `no_asistio` son finales.

**Bloqueo (`ScheduleBlock`):** `{ id, professionalId, roomId, start, end, reason, createdAt }`. Body de `POST` (`scheduleBlockSchema`): `{ professionalId?, roomId?, date, startTime, endTime, reason (3-300) }`, con al menos un profesional o un consultorio (`errors.roomId`).

| Endpoint | Detalle |
|---|---|
| `GET /api/schedule-blocks?from&to` | `200` lista por inicio. Con rango, los que se cruzan con esos días; sin rango, todos. |
| `POST /api/schedule-blocks` | `201`; `400`; `409` si cae sobre una cita no cancelada ("El profesional tiene una cita agendada en ese horario" / "El consultorio tiene una cita agendada en ese horario"). Los bloqueos sí pueden superponerse entre sí. |
| `DELETE /api/schedule-blocks/:id` | `204`; `404` "Bloqueo no encontrado" |

## 10. `clinical-history`

Solo `admin` y `medico` (`403` para `recepcion`). Contrato: `front/src/modules/clinical-history/types/` (`clinical-history.types.ts`, `background.types.ts`, `encounter-assessment.types.ts`).

| Endpoint | Detalle |
|---|---|
| `GET /api/clinical-history/encounters?page&pageSize&search&patientId&professionalId` | `200` paginado de `EncounterListItem` (`id, patientId, patientName, date, professionalId, legacyProfessionalName, reason, diagnoses, nextVisit`; `patientName` es "Nombres Apellidos"), de la más reciente a la más antigua. `search` busca sin tildes en el motivo, los diagnósticos y el nombre o la cédula del paciente. |
| `GET /api/clinical-history/patients/:patientId` | `200` `{ record, encounters, references }` (ver abajo); `404` "Paciente no encontrado" |
| `PUT /api/clinical-history/patients/:patientId` | `200` con la historia guardada y `revision + 1`; `400` por campo; `404`; `409` (revisión vieja, o paciente dado de baja) |
| `POST /api/clinical-history/patients/:patientId/encounters` | `201` con la atención, o `200` si el `id` ya existía para ese paciente; `400`; `404`; `409` (mismo `id` en otro paciente, cita ya vinculada, paciente dado de baja) |
| `POST /api/clinical-history/patients/:patientId/encounters/register` | **Registro completo en una transacción** (recomendado para el frontend; ver abajo). `201` `{ encounter, record, appointmentCompleted, warnings }`, o `200` si el `id` ya existía; mismos errores que el anterior, más `400` en `performedTreatments[i].treatmentId` (tratamiento inactivo) o `performedTreatments[i].assignmentId` (no es de este paciente). |
| `POST /api/clinical-history/encounters/:encounterId/notes` | Body `{ text }` (10 a 4000). `201` `{ id, text, authorName, createdAt }`; el autor sale de la sesión. `400`; `404` "Atención no encontrada". |
| `POST /api/clinical-history/attachments` | Multipart: `file`, `kind`, `patientId`. `201` `{ id, name, kind, mime, size, createdAt }`. `400` con `errors.file` y el título "<nombre>: utiliza JPG, PNG, WebP o PDF de hasta 20 MB". |
| `GET /api/clinical-history/attachments/:attachmentId/file` | `200` con el archivo, su tipo y `Content-Disposition` con el alias; `404`; `410` si el protocolo de conservación lo borró |

**`GET` de la historia:**
- `record` (`ClinicalRecord`): `{ patientId, revision, chart, medicalBackground, allergiesAndMedication, habits, dentalBackground, periodontalBackground, plan, dataConsent, truthDeclaration, attachments, examRequests, createdAt, updatedAt }`. Sin historia: una vacía con `revision: 0`, que no se guarda.
- `encounters`: de la más antigua a la más reciente, cada una con sus notas en `addenda`.
- `references`: los nombres de lo que la historia nombra por id, calculados al leer. **Es lo que debe usar la impresión** (incluye inactivos y tratamientos fuera de los primeros 100 del catálogo):
  ```json
  "references": {
    "treatments": { "<id>": { "name": "Endodoncia unirradicular", "category": "Endodoncia", "active": false } },
    "professionals": { "<id>": { "name": "Dra. Carla Ríos", "specialty": "Odontología general", "registrationNumber": "MSP-17-04581", "active": true } }
  }
  ```

**`PUT` de la historia** (body = el `ClinicalRecord` completo, con la `revision` que se leyó):
- **Concurrencia:** si la `revision` no es la guardada, `409` "Otra pestaña o usuario modificó esta historia. Recarga la historia antes de continuar." Dos guardados simultáneos con la misma revisión: uno `200`, el otro `409`.
- **Versiones:** antes de sobrescribir, la versión anterior se copia completa en `clinical_record_versions`, con quién la guardó y cuándo.
- **Validación** con las reglas de los esquemas Zod. Los errores llevan la ruta del campo: `medicalBackground.conditions.otro.detail`, `dataConsent.signerName`, `allergiesAndMedication.allergies[0].reaction`, `plan[0].treatmentId`. Las fechas firmadas no pueden ser futuras (según el día de la clínica).
- **Referencias:** cada `plan[i].treatmentId` debe existir en el catálogo; `truthDeclaration.professionalId`, ser un profesional existente; `examRequests[i].encounterId`, una atención del paciente; los `attachmentId` del consentimiento y de los exámenes, estar en `attachments`.
- **Adjuntos:** la lista `attachments` (se usa solo el `id`) decide cuáles quedan. Deben ser del paciente (`400` en `attachments[i].id`). Los que salen se marcan como quitados, pero el archivo no se borra.
- **Solo referencias:** en el plan, `description` se descarta si hay `treatmentId`; el nombre sale de `references`.

**`POST` de la atención** (body = `CreateEncounterInput`: `encounterFormSchema` + `id`, `chartSnapshot`, `clinicalSnapshot`):
- Obligatorios: `id` (UUID que genera el frontend), `date` (no futura), `professionalId` (existente y activo), `reason` (≥ 3) y al menos un diagnóstico.
- Reglas de `encounterFormSchema`: signos vitales en rango y PA `NNN/NN`; hallazgo obligatorio si una estructura está `alterado` (`extraoralExam.atm.finding`); interconsulta con detalle; intervalo `otro` con texto; `nextVisit` igual o posterior a la fecha.
- `appointmentId` opcional: cita existente del mismo paciente, y sin otra atención (`409`).
- Las estructuras del examen extraoral (6) e intraoral (8) que no vienen se guardan `no_evaluado`.
- No cambia la cita ni la historia: para eso está `…/encounters/register`.

**Registrar la atención en una transacción (`POST …/encounters/register`):** mismo body que `POST …/encounters`. Hace en una sola transacción lo que hoy coordina `registerEncounterSequence` del frontend; si algo falla, no queda nada a medias:
1. **Tratamientos realizados:** cada ítem de `performedTreatments` con `treatmentId` y sin `assignmentId` se registra como tratamiento realizado:
   - completado, con la fecha de la atención y el `cost` como precio cobrado;
   - con el profesional de la atención (`treatment_assignments.professional_id`);
   - descontando sus insumos por FEFO;
   - idempotente por `sourceKey` = `"{id de la atención}:{id del ítem}"`, así que reutiliza lo que haya registrado un intento anterior por pasos.

   Un `assignmentId` que ya venga debe ser de este paciente.
2. **Atención:** se crea, con los `assignmentId`.
3. **Historia:** se quitan los propuestos con el mismo `id` que un tratamiento realizado y se agregan los `requestedExams` como exámenes `pendiente`. Si cambió, guarda la versión anterior y sube la revisión; si no tenía historia, la crea. `record` en la respuesta es la historia guardada, o `null` si no cambió.
4. **Cita:** pasa a `completada` si estaba programada o confirmada. Si estaba cancelada o no asistió, no cambia y queda un aviso en `warnings`.

Dos registros simultáneos con la misma cita: uno `201` y el otro `409`, sin descontar insumos dos veces.

**Adjuntos:** se reconocen por los primeros bytes (no por la extensión). Se guardan en `{Attachments:RootPath}/{patientId}/{id}.{ext}`; lo guardado en una historia se conserva siempre, y los subidos que nunca se guardaron se borran a las 24 h.

### Archivo clínico digital

Metadatos de los archivos de la historia, su archivado y auditoría, y el catálogo de categorías y etiquetas. Contrato: `front/src/modules/clinical-history/archive/types.ts`. Las operaciones sobre archivos devuelven la **historia completa** actualizada (`{ record, encounters, references }`), igual que el `GET`.

**`archive` en cada adjunto** (`record.attachments[i].archive`, `ClinicalFileMetadata`): `null` si el archivo nunca se clasificó (adjuntos anteriores o subidos con `POST /attachments`).

```json
{
  "version": 2, "displayName": "Panorámica inicial", "clinicalType": "panoramica", "studyDate": "2026-11-10",
  "categoryId": "0199…", "tagIds": ["0199…"], "professionalId": "0199…", "encounterId": "0199…",
  "treatmentId": "0199…", "examRequestId": "4b2a…", "zone": "Arcada superior", "notes": "",
  "digest": "9f86d0…", "uploadedBy": { "id": "0199…", "name": "Dra. Carla Ríos" },
  "updatedAt": "2026-11-20T18:00:00Z", "archivedAt": null,
  "audit": [ { "action": "adjuntar", "at": "2026-11-20T17:00:00Z", "actor": { "id": "0199…", "name": "Dra. Carla Ríos" }, "fields": ["displayName", "…"] } ]
}
```

- `treatmentId` es un **tratamiento realizado** del paciente (`treatment_assignments`), no del catálogo.
- `version` sube con cada cambio de metadatos o de archivado: es la concurrencia optimista de cada archivo.
- `digest`: SHA-256 del archivo, calculado por el servidor (también en `POST /attachments`).

**Catálogo** (`ArchiveCatalog`): `{ id: "local-institution", revision, categories: [{ id, name, description, color, archivedAt, version }], tags: [{ id, name, version }] }`. `revision` sube con cada cambio.

| Endpoint | Detalle |
|---|---|
| `GET /api/clinical-history/archive/catalog` | `200` el catálogo |
| `POST /api/clinical-history/archive/categories` | Body `{ name (≤ 60), description (≤ 300), color, archivedAt }`. `color`: `neutral`, `cyan`, `violet`, `amber` o `green`. `200` con el catálogo; `409` en `errors.name` si ya existe el nombre (sin tildes, mayúsculas ni espacios repetidos). |
| `PUT /api/clinical-history/archive/categories/:id` | El mismo body más `version` (la que se leyó). `archivedAt` con valor archiva (la fecha la pone el servidor); `null` la reactiva. `409` "La categoría cambió. Recarga el catálogo." o nombre repetido; `404`. |
| `POST /api/clinical-history/archive/tags` | Body `{ name (≤ 40) }`. Si ya existe una con ese nombre, `200` sin crear otra. |
| `PUT /api/clinical-history/archive/tags/:id` | `{ name, version }`. `409` versión vieja o nombre repetido; `404`. |
| `POST /api/clinical-history/patients/:patientId/archive/files` | Ver abajo |
| `PATCH /api/clinical-history/attachments/:id` | Ver abajo |
| `POST /api/clinical-history/attachments/:id/archive` | Body `{ version }`. Archiva: el archivo **sigue en la historia**, la vista lo oculta por defecto. `409` versión vieja; `404` si no está en una historia. |
| `POST /api/clinical-history/attachments/:id/restore` | Body `{ version }`. Lo restaura. |

**Adjuntar con metadatos (`POST …/patients/:patientId/archive/files`):** multipart con `file` y los campos del borrador:
- `displayName` (1 a 200), `clinicalType`;
- `studyDate`, `categoryId`, `tagIds` (un campo por etiqueta), `professionalId`, `encounterId`, `treatmentId`, `examRequestId`, `zone` (≤ 150) y `notes` (≤ 3000), opcionales.

Qué hace:
- El archivo queda **en la historia en el acto** (no espera al `PUT`), con `kind` = `clinicalType` si es un tipo de la historia, u `otro`. La historia sube de revisión y guarda la versión anterior.
- Con `examRequestId`, el examen pasa a `recibido`, con este archivo y la fecha de hoy.
- Responde `201` con la historia.

Errores:
- `400` por campo:
  - `clinicalType` fuera de la lista;
  - `encounterId` que no es del paciente;
  - `examRequestId` que no está en la historia;
  - `treatmentId` que no es un tratamiento realizado del paciente;
  - `professionalId`, `categoryId` o `tagIds` inexistentes;
  - `errors.file` con formato o tamaño no permitidos (las mismas reglas de `POST /attachments`).
- `409` en `errors.file` "Este original ya está registrado para el paciente, incluso si está archivado". Se compara el SHA-256; a los adjuntos anteriores sin huella y del mismo tamaño se les calcula en el momento.
- `409` "Este examen ya tiene un resultado" si el examen ya apunta a otro archivo.
- `409` si el paciente está dado de baja.

**Editar metadatos (`PATCH /attachments/:id`):** JSON con `version` y los mismos campos (`tagIds` como lista).
- Los adjuntos anteriores usan `version: 0` y sus metadatos parten de su nombre y su tipo.
- La auditoría guarda los campos que cambiaron.
- Si el archivo ya es el resultado de un examen, `examRequestId` no se puede cambiar ni quitar (`400`). Si no tenía, vincularlo marca el examen como recibido.
- `409` "El archivo cambió en otra pantalla. Recarga antes de editar." con una versión vieja.

**Con el `PUT` de la historia:** la lista `attachments` sigue mandando solo los `id`. Los metadatos no se tocan, y quitar un archivo de la lista lo saca de la historia aunque tenga metadatos.

## 11. `institution`

Perfil de la clínica de la sesión (una por clínica, MC-01). La respuesta trae además `slug` (el código de la clínica, no se cambia desde la app) y `timeZone` (se puede cambiar: `400` si no es una zona IANA). Con varias clínicas activas, `GET /institution/public` (el login) devuelve el nombre y el logo vacíos. **`GET /api/branches/mine`** (cualquier sesión): las sedes activas de la sesión, `[{ id, name, isMain }]`: todas con alcance `clinica`, las suyas con `sedes`. Contrato: `front/src/modules/institution/types/institution.types.ts` (`InstitutionProfile`).

```json
{
  "name": "Clínica Sonrisas", "subtitle": "Odontología integral", "legalName": "Sonrisas S.A.", "ruc": "1798765432001",
  "phone": "+593 98 123 4567", "email": "contacto@sonrisas.ec", "address": "Av. Amazonas N45-120, Quito",
  "website": "https://sonrisas.ec", "logoText": "CS", "logoImage": "data:image/png;base64,…",
  "notes": "", "hours": "Lunes a viernes: 08:00 - 18:00",
  "branches": [
    { "id": "019a8f3c-5e21-7b4a-9c3d-2f8e1a6b4c7d", "name": "Matriz", "label": "Matriz", "address": "", "phone": "", "hours": "", "isMain": true, "active": true },
    { "id": "019a8f3c-6a10-7c2e-8b1f-4d3c2b1a0f9e", "name": "", "label": "Sede 2", "address": "", "phone": "", "hours": "", "isMain": false, "active": false }
  ],
  "updatedAt": "2026-11-17T20:00:00Z"
}
```

| Endpoint | Módulo | Detalle |
|---|---|---|
| `GET /api/institution/public` | **público** | `200` `{ name, subtitle, logoText, logoImage }` para la pantalla de inicio de sesión. Límite: 120 por minuto por IP. |
| `GET /api/institution/profile` | con sesión | `200` el perfil completo, con las sedes en orden |
| `PUT /api/institution/profile` | varios: `perfil_institucional`, `administracion` | `200`. Reemplaza el perfil completo: las sedes con `id` se actualizan, las que vienen sin `id` (o `""`) se crean y las que no vienen se borran. El servidor da el `id` (UUID v7) y lo devuelve en la respuesta. El `active` de cada sede no cambia aquí; las nuevas quedan activas. |
| `PATCH /api/institution/branches/:id/status` | `administracion` | `200` la sede, con `active`. Body `{ active }` (obligatorio, `400`). `404` "Sede no encontrada". Repetir el mismo estado responde `200` sin cambios. |

**Sedes activas e inactivas (ADM-07):**
- Una sede **inactiva** conserva su personal, sus citas y su historial, pero no se asigna a personas nuevas: en `/staff`, una sede inactiva que la persona no tenía responde `409` `errors.branchIds` "La sede «…» está inactiva. Elige una sede activa." (la que ya tenía se conserva).
- **La principal no se desactiva:** `409` `errors.active` "Establece otra sede como principal antes de desactivarla.". Tampoco se marca como principal una sede inactiva: el `PUT` responde `409` en `errors["branches[i].isMain"]` "Activa la sede antes de establecerla como principal.". La base lo asegura con el check `ck_institution_branches_main_active`.
- `GET /institution/public` no devuelve sedes, así que no cambia.

**Sedes con personal (ADM-05 y ADM-07):** si el `PUT` quita una sede que tiene personas asignadas, responde `409` `errors.branches` "La sede «…» tiene personal asignado. Desactívala para conservar su historial." y no cambia nada.

**Migración `SedesActivas`:** columna `active` (las sedes que ya existían quedan activas) y el check de la principal.

**Validación del `PUT`:**
- `name`: 2 a 160; `subtitle`: hasta 120, opcional (texto debajo del nombre en el login y la barra lateral).
- `ruc`: 13 dígitos o vacío (no se verifica el dígito del SRI).
- `email`: correo válido o vacío.
- `website`: `http(s)://…` o vacío.
- `logoText`: hasta 10.
- `logoImage`: data URL PNG, JPG o WebP de hasta ~500 KB, o `null`. SVG no se acepta.
- `notes`: hasta 1000; `hours`: hasta 500.
- Hasta 20 sedes y como máximo una principal (`errors.branches`).
- `branches[i].id`: vacío para una sede nueva, o el UUID de una sede de la clínica. Un texto que no es UUID, un id repetido o uno que no es de la clínica dan `400` en `errors["branches[i].id"]`, sin cambiar nada.
- `branches[i].name`: opcional, hasta 120.

**`label` de la sede:** es lo que se muestra. Es el nombre, o "Sede N" si la sede no tiene nombre, donde N es su lugar en la lista (1, 2, 3…). No se guarda: se calcula al leer, así que cambia si se reordenan o se borran sedes.

El perfil existe desde el primer arranque: `InstitutionSeeder` lo crea con los valores iniciales del frontend (nombre configurable con `Seed__InstitutionName`).

## 12. `messaging` (servicio de mensajería) y `notifications`

Un solo servicio envía **todos** los mensajes de la aplicación (módulo `Modules/Messaging`; cómo está armado, en [`estructura-base.md`](./estructura-base.md) § 13). **Cada clínica tiene su WhatsApp y su correo** (MC-04), que configura con `/messaging/settings`; los correos al personal salen con el de la plataforma. El estado, la prueba y la sincronización de plantillas son de la clínica de la sesión. Todo lo del servicio está bajo `/api/messaging/`, para poder separarlo en otro contenedor sin cambiar las rutas. El resto de la app solo lo usa por `IMessagingService`: nadie más lee sus tablas (las alertas y los reportes le piden los datos).

**Mensaje (`MessageDto`):** `{ id, patientId, patientName, appointmentId, type, channel, status, sentAt, message, deliveredAt, readAt, fallbackOfId, contingency }`. Es la forma de `NotificationLog` del frontend.
- `patientName`: nombre del paciente, para el historial sin pedir cada paciente. `message`: el texto completo que se le envió. El destinatario (teléfono o correo) no se expone.
- `type`: `confirmacion_cita`, `recordatorio_cita`, `reprogramacion_cita` (cambio de horario) o `cancelacion_cita`.
- `channel`: `whatsapp` (MSG-03), `email` o `sms` (solo en el historial viejo).
- `status`: `enviada`, `entregada` y `leida` (solo WhatsApp, por el webhook), `fallida` o `descartada` (no salió porque la cita se canceló o se reprogramó antes). `sentAt`: cuándo terminó. `deliveredAt` y `readAt`: cuándo Meta lo entregó y el paciente lo leyó.
- `contingency`: por qué salió por correo en vez de WhatsApp (`fallo_envio`, `sin_destinatario`, `plantilla_no_disponible`), o `null`. `fallbackOfId`: en la copia por correo, el WhatsApp que falló.
- **Solo mensajes a pacientes.** Los correos del personal (recuperación de contraseña, invitación) se guardan completos en la base, pero ningún endpoint los muestra: llevan el enlace para elegir la contraseña.

| Endpoint | Módulo | Detalle |
|---|---|---|
| `GET /api/messaging/messages?appointmentId=` | con sesión | `200` lista sin paginar de los mensajes enviados o fallidos de una cita ("cliente notificado" en el detalle de la cita, que ven todos los roles). Antes `GET /api/notifications`. |
| `GET /api/messaging/messages?page&pageSize&search&dateFrom&dateTo&channel&status&type&id` | `mensajeria` | `200` paginado, del más reciente al más antiguo. `search`: nombre o cédula del paciente, sin tildes. Fechas `YYYY-MM-DD` inclusivas, en hora de la clínica. `channel` (`email`, `sms`, `whatsapp`), `status` (`enviada`, `fallida`, `descartada`; sin él, solo enviados y fallidos), `type` (los cuatro de citas). `id`: solo ese mensaje (el enlace de una alerta de envío fallido). `400` en su campo con una fecha, canal, estado o tipo inválido (también `pendiente` o un tipo del personal). |
| `GET /api/messaging/messages/summary?dateFrom&dateTo` | `mensajeria` | `200` `{ total, sent, delivered, read, failed, byChannel: [{ channel, sent, failed }], byContingency: [{ trigger, count }] }` de los mensajes a pacientes, sin pendientes ni descartados. `sent`: aceptados por el proveedor (también entregados y leídos); `delivered` incluye los leídos. Fechas opcionales, inclusivas en hora de la clínica (por `sentAt`), para comparar con la factura de Meta; `400` en su campo si no son válidas. Antes `GET /api/notifications/summary`. |
| `POST /api/messaging/messages/:id/retry` | `mensajeria` | `200` el mensaje, otra vez `pendiente` con los intentos en cero (sale en la siguiente vuelta). `404` si no existe o es del personal. `409` "Solo se puede reenviar un mensaje fallido."; "Este aviso ya salió por correo." (un WhatsApp con su copia); "La cita se canceló: este aviso ya no corresponde."; "La cita cambió de horario: este aviso tiene la hora anterior."; "La cita ya empezó: el recordatorio ya no corresponde." |
| `GET /api/messaging/status` | `mensajeria` | `200` `{ email, whatsApp }`. `email`: `{ enabled, provider, from, lastSentAt, lastError, lastErrorAt, pending }`. `whatsApp`: `{ enabled, provider, displayPhoneNumber, verifiedName, qualityRating, lastSentAt, lastError, lastErrorAt, lastWebhookAt, pending }` (los datos del número los pide a Meta y los guarda 10 minutos; `lastWebhookAt` es el último evento de Meta de la clínica). `provider`: `log`, `smtp` o `cloud` si la clínica tiene el canal, o vacío. Si el canal está configurado, el último envío, el último error y cuántos esperan. Sin datos secretos. |
| `POST /api/messaging/test` | `administracion` | Body `{ channel, to }`. Envía **en ese momento**, sin pasar por la cola ni quedar en el historial: con `email`, "Prueba de ClinicApp" al correo `to`; con `whatsapp`, la plantilla de recordatorio **aprobada**, con los valores de ejemplo del catálogo, al celular `to`. `200` `{ providerMessageId }`; `502` "El proveedor de correo rechazó el envío" o "Meta rechazó el envío por WhatsApp", con el error en `detail`; `409` `errors.channel` "… no está configurado en esta clínica" o (WhatsApp) si la plantilla de recordatorio no está aprobada; `400` `errors.to` si no es un correo o un celular. 5 por minuto por cuenta (`RateLimits:MessagingTestPerMinute`). |
| `GET /api/messaging/templates` | `mensajeria` | `200` `{ channels, variables, templates }` (MSG-02): **todas** las plantillas, activas o no y editables o no, para que se vea cómo se arma cada mensaje. `channels`: `[{ code, name, inUse }]`. `variables`: el catálogo, `[{ token, label, source, example, fallback, scope }]` en el orden del editor. `templates`: `[{ id, type, channel, name, subject, body, editable, active, variables: [{ position, token }], updatedAt, provider }]`, por tipo y canal: las 6 de correo y las 4 de WhatsApp (MSG-03). `provider` solo en WhatsApp: `{ templateName, language, status, statusReason, syncedAt }`, con `status` `sin_configurar`, `pendiente`, `aprobada`, `rechazada`, `pausada`, `desactivada` o `no_coincide`; en WhatsApp `body` es el texto de Meta con `{{n}}` y la `position` de cada variable es su `n`. Antes `GET /api/notifications/template` (una sola plantilla). |
| `PUT /api/messaging/templates/:id` | `mensajeria` | Body `{ subject, body, active }` (`subject` solo en correo). `200` la plantilla guardada, con las variantes con llaves (`{nombre_paciente}`…) convertidas a corchetes y sus `variables` recalculadas en el orden en que aparecen. `400` en `subject` (correo: 3 a 150) o `body` (10 a 2000), o por una variable: "La variable [sede] no existe. Usa las variables del editor." o "La variable [enlace] no se puede usar en esta plantilla." `404` si no existe. `409` "Esta plantilla es de solo lectura." (las del personal). Antes `PUT /api/notifications/template`. **WhatsApp** (MSG-03): body `{ templateName, language, variables: ["[nombre del cliente]", …], active }` (el texto lo fija Meta). `400` en `templateName` (minúsculas, números y `_`, hasta 100), `language` (`es`, `es_EC`…) o `variables` (no existe o no se puede usar en el tipo). Cambiar el nombre o el idioma la deja `sin_configurar` hasta sincronizar; si solo cambian las variables, se vuelve a comparar con el texto de Meta (`aprobada` ↔ `no_coincide`). `409` "Solo se puede activar una plantilla aprobada por Meta." |
| `POST /api/messaging/templates/whatsapp/sync` | `administracion` | Consulta a Meta las plantillas de WhatsApp (por nombre e idioma) y devuelve la lista como `GET`. Trae el estado (`APPROVED` → `aprobada`, `PENDING` → `pendiente`, `REJECTED` → `rechazada` con el motivo, `PAUSED` → `pausada`, el resto → `desactivada`) y el texto aprobado; si su cantidad de `{{n}}` no es la de las variables guardadas, `no_coincide`. Una que no existe en Meta queda `sin_configurar`. Lo que no queda aprobado se desactiva. Consulta la cuenta de WhatsApp (WABA) de la clínica. `409` "WhatsApp no está configurado en esta clínica."; `502` si Meta no responde. Con el proveedor `log` (desarrollo) no consulta a Meta: da por aprobadas las que tienen nombre. También corre sola una vez al día. |
| `GET /api/messaging/settings` | `administracion` | `200` `{ email, whatsApp }`. `email`: `{ mode, smtpHost, smtpPort, smtpUsername, smtpPassword, fromAddress, fromName, replyTo, platformAvailable, platformFromAddress, ready }`. `whatsApp`: `{ configured, active, apiVersion, phoneNumberId, businessAccountId, accessToken, appSecret, hasVerifyToken, webhookUrl, lastWebhookAt, ready }`. Los secretos llegan como `{ saved, hint }` (`hint`: los últimos 4 caracteres, `…a1b2`), **nunca el valor**. `ready`: el canal se puede usar. `webhookUrl`: la URL del webhook de la clínica. |
| `PUT /api/messaging/settings/email` | `administracion` | Body `{ mode, smtpHost, smtpPort, smtpUsername, smtpPassword, fromAddress, fromName, replyTo }`. `mode`: `plataforma` (sale de VALO con el nombre de la clínica y "Responder a" su correo), `smtp` o `apagado`. Con `smtp`: `400` en `smtpHost`, `smtpUsername`, `fromAddress` y `smtpPassword` si faltan; una clave vacía conserva la guardada. `400` en `mode` con `plataforma` si el servidor no tiene correo de la plataforma. `200` como `email` del `GET`. |
| `PUT /api/messaging/settings/whatsapp` | `administracion` | Body `{ active, apiVersion, phoneNumberId, businessAccountId, accessToken, appSecret }`. Activo: `400` en cada dato que falte; antes de guardar consulta el número en Meta, y si no acepta, `400` en `accessToken` con el error de Meta (en el modo `log` no consulta). Token y clave vacíos conservan los guardados. `409` en `phoneNumberId` si el número está en otra clínica. `200` `{ whatsApp, verifyToken }`: el token de verificación solo la primera vez (se genera con la clave del webhook); después, `null`. |
| `POST /api/messaging/settings/whatsapp/verify-token` | `administracion` | Otro token de verificación (el anterior deja de servir). `200` `{ verifyToken, webhookUrl }`. `409` si todavía no hay WhatsApp guardado. |
| `GET /api/messaging/webhooks/whatsapp/:clave?hub.mode=subscribe&hub.verify_token&hub.challenge` | público | Verificación del webhook **de una clínica**: `200` con el `challenge` si el token es el de esa clínica; si no, `403`. Clave desconocida: `404`. |
| `POST /api/messaging/webhooks/whatsapp/:clave` | público, con firma | Eventos de Meta para **una clínica**: la firma se valida con la clave secreta de su app (`401` si no), y solo cambian sus mensajes. Lo demás, como el webhook sin clave. Clave desconocida: `404`. |
| `GET /api/messaging/webhooks/whatsapp?hub.mode=subscribe&hub.verify_token&hub.challenge` | público | La URL de antes de MC-04, mientras el servidor tenga `Messaging:WhatsApp:VerifyToken`: `200` con el `challenge` en texto si el token coincide; si no, `403`. |
| `POST /api/messaging/webhooks/whatsapp` | público, con firma | Eventos de Meta (la URL de antes de MC-04, para la clínica que tenía el número del servidor). `401` si `X-Hub-Signature-256` no es el HMAC-SHA256 del cuerpo con `Messaging:WhatsApp:AppSecret` (comparación en tiempo constante); `413` si pasa de 1 MB; si no, `200` aunque no aplique nada, para que Meta no reintente. Aplica los `statuses` por `provider_message_id`: `delivered` → `entregada` y `read` → `leida` (solo avanzan), `failed` → `fallida` (aunque estuviera enviado) con el código y el error de Meta, y la copia por correo si hay regla. Ignora los ids desconocidos; los mensajes del paciente solo se cuentan en el log. El cuerpo no se guarda. Sin límite por IP (Meta envía en ráfagas). |

**Envío automático** (no hay endpoint para dispararlo):
- **Avisos de citas**, en la misma transacción de la cita (la cita nunca espera al proveedor):
  - al **crearla**, `confirmacion_cita`;
  - al **cambiar la fecha, la hora o el profesional** (`PUT /appointments/:id`; el consultorio, el tratamiento y las notas no avisan), los avisos que no salieron quedan `descartada` y el paciente recibe **uno solo**: una confirmación nueva si nunca recibió la anterior, o un `reprogramacion_cita` con la hora que conocía (la del último aviso enviado) y la nueva. Nada, si la cita volvió a la hora y al profesional que ya conocía;
  - al **cancelarla**, los avisos que no salieron quedan `descartada` (no se borran) y sale `cancelacion_cita`.
- **Recordatorio:** la tarea en segundo plano crea un `recordatorio_cita` para cada cita programada o confirmada que empieza dentro de 24 h (`Messaging:ReminderHoursBefore`), uno solo por cita y hora. **No** se crea si la cita se agendó o se reprogramó cuando ya faltaban menos de 24 h: basta con la confirmación o el aviso de cambio.
- **Solo si** el paciente tiene `notificationsEnabled`. **Canal (MSG-03):** con WhatsApp configurado, sale por WhatsApp si el paciente tiene un celular válido (`09…`, `+593 9…` o un `+<país>` de 8 a 15 dígitos; los fijos no) y la plantilla de WhatsApp del tipo está **aprobada y activa**. Si no, se aplica la regla de contingencia (`message_contingency_rules`, sin endpoints) y sale por **correo**, con el caso anotado: `sin_destinatario` (sin celular válido) o `plantilla_no_disponible`. Si WhatsApp falla del todo (error definitivo, tres intentos o `failed` del webhook), `fallo_envio`: el WhatsApp queda `fallida` y se crea una **copia por correo** con `fallbackOfId` (no se crea si la cita se canceló, cambió de horario o el recordatorio ya no corresponde). El correo sale solo si el paciente tiene correo y la plantilla de correo está activa; si no, no hay aviso (o el WhatsApp queda fallido). Sin WhatsApp configurado, el correo es el canal principal y no se aplica ninguna regla. El SMS ya no se usa.
- **WhatsApp:** se envía la plantilla de Meta (`template` con `name`, `language` y los parámetros del cuerpo en el orden de sus variables). Los parámetros no llevan saltos de línea y uno vacío va como "-". El mensaje guarda los parámetros, el nombre de la plantilla en Meta y el texto completo. Se reintentan sin conexión, tiempo agotado, `5xx`, `429`, los límites de envío de Meta y el token inválido o vencido (`190`), para que alcance a corregirse; el resto de los `4xx` es definitivo. `errorCode` guarda el código de Meta.
- **Envío:** la tarea envía las pendientes cada 10 s (`Messaging:DispatchIntervalSeconds`), y **en el momento** en que se guarda un mensaje nuevo. Las toma de a una con `FOR UPDATE SKIP LOCKED`, así dos procesos nunca envían el mismo (`Messaging:RunDispatcher` = `false` la apaga en un proceso). Un error que puede pasar (servidor caído, `4xx` de SMTP) se reintenta a 1 y 5 minutos (`Messaging:RetryDelaysMinutes`); al tercer intento, o con un error definitivo (`5xx` de SMTP, dirección inválida), queda `fallida`, con el error y el código del proveedor guardados en la base. Un correo con enlace que vence sin enviarse queda `fallida` ("El enlace venció antes de enviarse").
- **Contenido:** el texto completo se guarda **siempre**, también el de los correos con enlace, y ninguna fila se borra.
- **Plantillas (MSG-02):** cada tipo de mensaje tiene su plantilla por canal (`message_templates`: las 6 de correo, con asunto y cuerpo, y las 4 de WhatsApp de los avisos de citas). El mensaje guarda con qué plantilla se armó. Una plantilla **inactiva** no se envía (si es la del recordatorio, ni se buscan las citas). Las del personal (recuperación de contraseña e invitación) son de solo lectura y siempre activas: su texto cambia con una migración.
- **Variables:** las del catálogo `message_variables`, reemplazadas en una sola pasada en el asunto y el cuerpo: `[nombre de la clínica]` (todas; si falta, "la clínica"); en los avisos de citas, `[nombre del cliente]`, `[fecha de la cita]` ("12 de septiembre"), `[hora de la cita]` ("10:00 am"), `[profesional]`, `[especialidad]` (vacía si falta), `[consultorio]` y `[tratamiento]` ("por confirmar" si la cita no tiene); en el aviso de cambio, `[fecha anterior]` y `[hora anterior]`; en los correos del personal, `[nombre del usuario]`, `[enlace]` y `[vigencia]` ("60 minutos", "72 horas"). Las variantes con llaves de antes (`{nombre_paciente}`, `{fecha_cita}`…) se reemplazan igual al enviar. `[sede]` no existe todavía: las citas no tienen sede. El correo sale en texto y en HTML simple, con el nombre de la clínica arriba y el pie "Este es un mensaje automático; no respondas a este correo".
- **Configuración (`Messaging:Email:*`):** `Provider` vacío (apagado: **no se registran avisos a pacientes**, para no mostrar "cliente notificado" cuando nadie le envió nada, y los correos del personal no salen), `log` (desarrollo: el correo se escribe en el log) o `smtp` (MailKit; puerto 465 con TLS, cualquier otro con STARTTLS). Con `smtp`, la API no arranca si falta `Host`, `FromAddress`, `Username` o `Password`, y dice cuál. **`Messaging:WhatsApp:*`** (MSG-03): `Provider` vacío (apagado), `log` (desarrollo) o `cloud`; con `cloud`, la API no arranca si falta `ApiVersion`, `PhoneNumberId`, `BusinessAccountId`, `AccessToken`, `AppSecret` o `VerifyToken`. Variables del servidor y pasos en Meta en [`proceso-despliegue-prod.md`](../../documentacion/proceso-despliegue-prod.md) § 3.3.

**Servicios externos que usa:**

| Servicio | Endpoint | Para qué |
|---|---|---|
| Proveedor de correo | SMTP `host:587` con STARTTLS (o `465` con TLS), usuario y contraseña | Enviar los correos |
| Meta (API Cloud de WhatsApp) | `POST https://graph.facebook.com/{versión}/{phone-number-id}/messages` | Enviar una plantilla; responde el `wamid` |
| Meta | `GET https://graph.facebook.com/{versión}/{waba-id}/message_templates?name=…` | Estado y texto de las plantillas (sincronización) |
| Meta | `GET https://graph.facebook.com/{versión}/{phone-number-id}?fields=display_phone_number,verified_name,quality_rating` | El número y su calidad, para `GET /api/messaging/status` (se guarda 10 minutos) |
| Meta → ClinicApp | `POST https://<dominio>/api/messaging/webhooks/whatsapp/<clave de la clínica>`, campo `messages` | Estados de los mensajes (cada clínica lo suscribe una vez en su app de Meta) |

La versión de la Graph API va en `Messaging:WhatsApp:ApiVersion`, no en el código.

**Alertas del día (`GET /api/alerts`)**, para el centro de alertas del encabezado (reemplaza leer todos los pacientes, citas, insumos y notificaciones cada 5 minutos). "Hoy" es el día de la clínica.

```json
{
  "date": "2026-11-20",
  "appointmentsToday": [ { "id": "0199…", "start": "2026-11-20T14:00:00Z", "end": "2026-11-20T14:30:00Z", "status": "programada", "patientId": "0199…", "patientName": "María Pérez", "professionalId": "0199…", "professionalName": "Dra. Carla Ríos" } ],
  "birthdaysToday": [ { "patientId": "0199…", "patientName": "Luis Vera", "birthDate": "1990-11-20" } ],
  "criticalItems": [ { "itemId": "0199…", "name": "Guantes de nitrilo", "stock": 2, "minStock": 5, "unit": "caja" } ],
  "failedDeliveries": [ { "id": "0199…", "patientId": "0199…", "patientName": "María Pérez", "appointmentId": "0199…", "channel": "email", "type": "recordatorio_cita", "sentAt": "2026-11-19T15:00:00Z" } ],
  "templateProblems": [ { "id": "0000…00f2", "name": "Recordatorio de cita · WhatsApp", "type": "recordatorio_cita", "status": "rechazada", "reason": "INVALID_FORMAT", "syncedAt": "2026-11-20T05:00:00Z" } ]
}
```

- `appointmentsToday`: citas programadas o confirmadas que empiezan hoy, por hora.
- `birthdaysToday`: pacientes activos que cumplen años hoy (los del 29 de febrero, el 28 en los años no bisiestos).
- `criticalItems` (stock ≤ mínimo): solo con el módulo `inventario`; `failedDeliveries` (envíos `fallida` a pacientes de los últimos 7 días, que da el servicio de mensajería; sin los WhatsApp que ya salieron por correo) y `templateProblems` (plantillas de WhatsApp rechazadas o pausadas en Meta, MSG-03): solo con `mensajeria`. Sin el módulo van vacíos.

## 13. `finance`

Módulo `finanzas` (con los roles de sistema, admin y recepción): **el médico no ve montos** (`403`). Contrato: `front/src/modules/finance/types/finance.types.ts`. Son los pagos de los **pacientes a la clínica**; el cobro a las clínicas por usar ClinicApp no existe todavía.

**Cálculo**, por paciente + tratamiento, agrupado en PostgreSQL:
- `total` = Σ costo cobrado (`price`) de **todos** sus tratamientos realizados; el precio del catálogo si falta.
- `paid` = Σ pagos `registrado` (los anulados no cuentan).
- `pending` = máx(total − paid, 0).
- `overdue` = 0, `nextDueDate` = `null` y `daysLate` = 0 hasta que existan las cuotas (etapa B).
- `status`: `al_dia` sin saldo; `vencida` con saldo vencido; `parcial` en los demás casos.

| Endpoint | Detalle |
|---|---|
| `GET /api/finance/portfolio` | `200` `FinancialPortfolioRow[]`: una fila por paciente + tratamiento, también las que están al día, de la mayor deuda a la menor |
| `GET /api/finance/treatments/:treatmentId/summary?patientId=` | `200` `FinancialSummary` con los pagos; `installments: []`, `insurance: null`, `invoice: null` hasta la etapa B. Sin `patientId`: si lo recibió un solo paciente se usa ese; si fueron varios, `400` (`errors.patientId`). `404` tratamiento o paciente. |
| `GET /api/finance/patients/:patientId/summary` | `200` `PatientFinancialSummary` (`totalTreatments` = tratamientos realizados, `totalPaid`, `totalPending`, `totalOverdue`, `nextDueDate`, `paymentCount`); `404` |
| `POST /api/finance/payments` | Ver abajo |
| `POST /api/finance/payments/:id/void` | Body `{ reason }` (3 a 300). `200` con el pago `anulado`; `400`; `404`; `409` "El pago ya está anulado". Un pago nunca se borra. |

**Registrar un pago (`POST /api/finance/payments`):** body `{ patientId, treatmentId, date, amount, method, reference, observations }`.
- `date` no futura; `amount` de 0,01 a 99 999 999,99; `method`: `efectivo`, `transferencia`, `tarjeta_debito`, `tarjeta_credito`, `deposito`, `cheque` u `otros`; `reference` hasta 100 y `observations` hasta 500.
- El paciente debe tener ese tratamiento realizado (`400` en `errors.treatmentId`).
- No puede superar el saldo pendiente: `409` "El pago supera el saldo pendiente (N)" con `errors.amount`. Dos pagos simultáneos no pasan los dos el control (candado por paciente + tratamiento).
- Respuesta `201` `FinancialPayment`: `{ id, patientId, treatmentId, date, amount, method, reference, registeredBy, observations, status, voidReason }`. `registeredBy` es el nombre del usuario.

## 14. `reports`

Todos con `?from=YYYY-MM-DD&to=YYYY-MM-DD`, **obligatorios e inclusivos**, en hora de la clínica (de `from` 00:00 a `to` 23:59:59). Máximo 366 días. `400` si falta una fecha, si `from > to` o si el periodo es más largo. Formas de respuesta: `front/src/modules/reports/types/report.types.ts`. Todo se cuenta y se suma en PostgreSQL.

| Endpoint | Roles | Respuesta |
|---|---|---|
| `GET /api/reports/summary` | los tres (lo usa el Inicio) | `ReportsSummary` |
| `GET /api/reports/agenda` | los tres (lo usa el Inicio) | `AgendaReport` |
| `GET /api/reports/productivity` | admin | `ProductivityReport` |
| `GET /api/reports/treatments` | admin | `TreatmentsReport` |
| `GET /api/reports/inventory` | admin | `InventoryReport` |

**Resumen y agenda abiertos a los tres roles:** la página de Inicio la ven todos y no muestran dinero. Así el frontend no cambia.

| Reporte | Indicador | Cálculo |
|---|---|---|
| Resumen | `patientsTotal` | Pacientes activos, sin importar el periodo |
| | `patientsNewInPeriod` | Pacientes creados en el periodo |
| | `appointmentsInPeriod`, `appointmentsCompleted`, `appointmentsNoShow` | Citas que empiezan en el periodo: todas, completadas y no asistió |
| | `noShowRate` | `noShow / (completadas + noShow)`; 0 si no hay |
| | `treatmentsPerformed` | Tratamientos realizados `completado` con fecha en el periodo (como "Realizados" del reporte de tratamientos). Reemplazó a `activeTreatments` el 2026-11-23 |
| | `criticalStockItems` | Insumos con `stock <= minStock` |
| | `notificationsSent` | Mensajes a pacientes `enviada` en el periodo (los correos del personal no cuentan). Lo da el servicio de mensajería |
| Agenda | `byDay` | Todos los días del periodo, también los vacíos, con `label` como el mock ("lun 12"). Agrupa por el **día de la clínica**: una cita a las 23:30 en Ecuador cuenta en ese día, aunque en UTC ya sea el siguiente. |
| | `byStatus` | Los 5 estados, también los que están en cero |
| | `occupancyByRoom` | Por consultorio activo (o con datos en el periodo): citas no canceladas, minutos reservados y minutos bloqueados recortados al periodo. Una fila "Sin consultorio" (`roomId: ""`) si hay citas sin consultorio. |
| Productividad | por profesional | Agendadas, completadas, no asistió, canceladas y `completionRate = completadas / max(1, agendadas − canceladas)`, de más a menos completadas |
| Tratamientos | por tratamiento | Citas del periodo con ese tratamiento; tratamientos realizados (por su fecha) activos y completados; sesiones hechas y planificadas; `estimatedRevenue` = Σ costo cobrado de los completados (**provisional** hasta que exista facturación) |
| Inventario | `criticalItems` | Insumos en stock crítico, sin importar el periodo |
| | `purchasesInPeriod` | Órdenes creadas en el periodo, con proveedor, estado y `total = Σ cantidad × costo` |
| | `purchasesTotal` | Suma de las anteriores sin las canceladas |
| | `consumptionInPeriod` | Salidas de stock del periodo, por insumo, de mayor a menor |

## 15. `platform` (PL-01)

La plataforma de VALO: la misma API, por `plataforma.midominio.com`. Todos estos endpoints piden **una sesión de plataforma que llegue por la superficie de la plataforma** (`[RequirePlatform]`, ver `estructura-base.md` § 5, `platform_admins`), con `Platform:Enabled` y la cuenta todavía activa. Si falta cualquiera responden **`404`**, también sin sesión (no `401`): no revelan que la ruta existe.

**Sin correo (P18):** cada invitación y cada enlace se devuelven para copiarlos; no se envía nada. Los enlaces apuntan a la plataforma (`{Platform:BaseUrl}/restablecer-contrasena?token=…`), valen 72 horas (`Auth:InvitationHours`) y son de un solo uso.

**Cuenta:** `{ id, name, email, active, passwordSet, secondFactorEnabled, createdAt, lastLoginAt }`. `active` es `false` si está desactivada en la plataforma o la cuenta está desactivada.

| Endpoint | Body | Respuesta |
|---|---|---|
| `GET /api/platform/admins` | | `200` las cuentas, por nombre |
| `POST /api/platform/admins` | `{ email, name }` | `201` `{ admin, passwordLink: { url, expiresAt } \| null }`. Crea la cuenta sin contraseña. Si el correo ya tiene una cuenta que no es personal de ninguna clínica, la agrega, y `passwordLink` es `null` si ya tenía contraseña. `409` en `email`: "Ese correo ya es personal de una clínica. Usa otro." o "Ese correo ya es de una cuenta de plataforma." |
| `POST /api/platform/admins/:userId/password-link` | | `200` `{ url, expiresAt }`. Para otra cuenta: anula sus enlaces anteriores y cierra sus sesiones. `409` para la propia cuenta; `404` si no es de plataforma. |
| `POST /api/platform/admins/:userId/reset-second-factor` | | `204`. PL-02: para otra cuenta que perdió el teléfono y los códigos: borra su segundo factor (lo configura de nuevo al entrar) y cierra sus sesiones. `409` para la propia ("Cambiar de teléfono"); `404` si no es de plataforma. |
| `PATCH /api/platform/admins/:userId` | `{ active }` | `200` la cuenta. Al desactivarla se cierran sus sesiones. `409` en `active`: "No puedes desactivar tu propia cuenta" o "Tiene que quedar al menos una cuenta de plataforma activa". |

**La primera cuenta** no sale de la API: la crea el comando del servidor `platform-admin create` (`documentacion/proceso-despliegue-back.md` § 11).

### Textos legales (`legal-documents`, PL-03)

⚖️ El contenido lo escribe VALO con su asesoría legal. Las reglas (qué rige, qué se acepta, el HTML permitido) están en `estructura-base.md` § 12.1.

**Versión:** `{ id, kind, version, title, changeSummary, effectiveFrom, noticeMode, status, inForce, createdAt, updatedAt, publishedAt, publishedByName, notified, seen, accepted }`. `inForce`: es la que rige hoy. `notified` y `seen`: a cuántos admins se les avisó y cuántos cerraron el aviso; `accepted`: cuántas clínicas la aceptaron.

**Body de un borrador:** `{ kind, version, title, contentHtml, changeSummary?, effectiveFrom: "YYYY-MM-DD", noticeMode?: "solo_aviso" | "requiere_aceptacion" | null }`. El HTML se guarda limpio.

| Endpoint | Body | Respuesta |
|---|---|---|
| `GET /api/platform/legal-documents` | | `200` todas las versiones (sin el texto), por tipo y la más nueva primero |
| `GET /api/platform/legal-documents/:id` | | `200` `{ document, contentHtml }` |
| `POST /api/platform/legal-documents` | borrador | `201` `{ document, contentHtml }`. `400` en `contentHtml` si no queda texto después de limpiarlo; `409` en `version` si ya existe en ese tipo. |
| `PUT /api/platform/legal-documents/:id` | borrador | `200`. `409` si ya está publicada: "Esta versión ya está publicada y no se cambia". |
| `DELETE /api/platform/legal-documents/:id` | | `204`. Solo un borrador (`409` si está publicada). |
| `POST /api/platform/legal-documents/preview` | `{ contentHtml }` | `200` `{ contentHtml, changed }`: el HTML limpio, sin guardarlo. `changed`: la limpieza quitó algo. |
| `POST /api/platform/legal-documents/:id/publish` | | `200` `{ document, notified }`. La anterior del tipo pasa a `reemplazada`; si había una, avisa a cada admin activo de cada clínica activa. `400` "No se puede publicar todavía" en `effectiveFrom` (antes de hoy, o antes que la última publicada), y en las versiones que no son la primera, en `noticeMode` y `changeSummary` si faltan. `409` si ya está publicada. La primera de un tipo se publica sin modo. |

## 16. `legal` (PL-03)

**Versión para leer:** `{ id, kind, version, title, contentHtml, changeSummary, effectiveFrom }`.

| Endpoint | Quién | Respuesta |
|---|---|---|
| `GET /api/legal/current` | público | `200` la versión que rige hoy de cada tipo (`/terminos` y `/privacidad`). Vacía si no hay ninguna publicada. |
| `GET /api/legal/:id` | público | `200` una versión publicada (la que rige, una anunciada o una anterior), para el enlace de un aviso. `404` si no existe o es un borrador. |
| `GET /api/legal/pending` | admin de la clínica (`403` para el resto del personal) | `200` lo que tiene pendiente en la clínica de la sesión: `[{ ...versión para leer, requiresAcceptance, blocking, notice }]`. `requiresAcceptance`: la tiene que aceptar; `blocking`: ya rige y no está aceptada, así que el front no lo deja seguir; `notice`: tiene el aviso sin cerrar. |
| `POST /api/legal/:id/seen` | admin de la clínica | `204`: cierra su aviso (si ya estaba cerrado, no cambia nada). `404` si no tiene un aviso de esa versión. |
| `POST /api/legal/:id/accept` | admin de la clínica | `204`: la clínica la acepta y se cierra su aviso. Si ya la aceptó, no cambia nada. `409` "Esta versión no se tiene que aceptar" si no está entre lo que tiene que aceptar; `404` si no existe. |

## Estado de los módulos

| Módulo | Responsable | Estado |
|---|---|---|
| Base (errores, paginación, salud, CORS, configuración, logs) | Jorge Flores | ✅ Hecho |
| `auth` | Jorge Flores | ✅ Endpoints hechos. Gestión de usuarios hecha (`api/users`), con nombre de usuario y estados de cuenta (ADM-01). Revisión de solicitudes de acceso hecha (ADM-02). Roles con módulos aplicados por el servidor en todos los endpoints (ADM-03). Faltan el proveedor de correo y la limpieza de tokens viejos. |
| `treatments` | Jorge Flores | ✅ Catálogo, insumos y tratamientos realizados |
| `inventory` | Jorge Flores | ✅ Los 18 endpoints |
| `clinical-history` | Jorge Flores | ✅ Los 7 endpoints de la historia, con versiones, adjuntos y referencias, , el registro de la atención en una transacción y los 9 del archivo clínico. |
| `patients` | Jorge Flores | ✅ Los 6 endpoints, con baja lógica y N.° de historia |
| `appointments`: profesionales y consultorios | Jorge Flores | ✅ Los 7 endpoints. Estado del profesional, vacaciones y permisos (ADM-06), con 5 endpoints más. |
| `appointments`: citas y bloqueos | Jorge Flores | ✅ Los 8 endpoints, con choques, candados y hora de la clínica |
| `institution` | Jorge Flores | ✅ Los 4 endpoints, con sedes activas e inactivas (ADM-07) |
| `messaging` y `notifications` | Jorge Flores | ✅ Servicio de mensajería (MSG-01): cola única, correo por SMTP, cambio de horario, correos del personal, historial, estado y prueba. Plantillas por tipo y canal con su catálogo de variables (MSG-02). WhatsApp por la API Cloud de Meta, webhook de estados y contingencia por correo (MSG-03). `GET /alerts`. |
| `finance` | Jorge Flores | ✅ Etapa A: cartera, resúmenes y pagos. ⏳ Etapa B (cuotas, seguros y factura) espera el ítem 8. |
| `reports` | Jorge Flores | ✅ Los 5 reportes, agregados en la base |
| `platform` | Jorge Flores | ✅ PL-01: la cuenta y la sesión de plataforma, la superficie, el comando del servidor y las cuentas (4 endpoints). ✅ PL-02: el segundo factor (6 endpoints). ✅ PL-03: los textos legales (7 de plataforma y 5 de `legal`); ⚖️ su contenido, pendiente de la asesoría legal. ⏳ PL-05 (clínicas) |

**Frontend:** conectado a todos estos endpoints (planes 0 a 11 del front, 2026-11-22), con la sesión por `POST /auth/refresh` y renovación ante el `401`. Lo que falta está en [`backlog-desgloce.md` § Pendientes al cerrar los planes](../backlog-desgloce.md#pendientes-al-cerrar-los-planes-2026-11-17).
