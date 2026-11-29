# ADM-02 — Solicitudes de acceso: revisar, aprobar y vincular

- **Responsable:** Jorge Flores
- **Orden:** 2 de [`ADM-00-indice.md`](./ADM-00-indice.md).
- **Estado:** ✅ aprobado e implementado el 2026-11-28 (back y front). Commit `07d5bb3`. Ver § 8.
- **Depende de:** ADM-01, ya hecho: nombre de usuario y sus reglas (`Auth/Usernames.cs`; en `endpoints-api.md`, `PUT /api/auth/me/username`).
- **Sección del front:** Accesos → Solicitudes de acceso (`saas/pages/access-requests-page.tsx`) y la página pública Solicitar acceso (`auth/pages/request-access-page.tsx`).

## 1. Qué se resuelve

Hoy ya existe la tabla `access_requests` y el endpoint público `POST /auth/access-requests`, que guarda correo, nombre completo, institución y mensaje con estado `pendiente`. Pero no hay forma de leerlas.

El front manda la solicitud a la API y **además** guarda una copia en el navegador de quien la pide (`identityService.request`). La pantalla del admin lee solo su propio navegador, así que **nunca ve las solicitudes reales**. La propia pantalla lo advierte: *"Se muestran las solicitudes de esta institución guardadas en este navegador"*.

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| S1 | Estados | Los del front: `pending`, `reviewed`, `approved`, `rejected` y `created` (cuenta vinculada). El valor actual `pendiente` se migra a `pending`. |
| S2 | Cambios permitidos | `pending` → `reviewed`, `approved` o `rejected`. `reviewed` → `approved` o `rejected`. `approved` → `rejected`. `rejected` → `reviewed` ("Volver a revisar"). `created` es final. Pasar a `created` solo ocurre al crear o vincular la cuenta (S4), nunca a mano. Cualquier otro cambio: `409`. |
| S3 | Si alguien vuelve a pedir acceso con el mismo correo | Como hace hoy el front: si hay una solicitud de ese correo que no está en `created`, **se actualiza** (nombres, usuario propuesto, mensaje) y vuelve a `pending`, sin crear otra. Si ya está en `created`, se crea una nueva. La respuesta pública es siempre la misma (`202`), para no revelar nada. |
| S4 | Vincular con una persona | **Crear cuenta desde la solicitud:** `POST /users` con `accessRequestId`. En la misma transacción crea la cuenta y deja la solicitud en `created` con `linked_user_id`. **Cuenta que ya existe:** `POST /access-requests/{id}/link` con `userId`. Las dos opciones piden la solicitud en `approved` (o en `created` con el mismo usuario, sin cambios). |
| S5 | Persona sugerida al aprobar | El front puede mandar `linkedUserId` al aprobar, para dejar anotada la persona elegida. No se fusiona nada solo por coincidir el nombre: el admin elige. |
| S6 | Usuario propuesto | Se valida el formato (`Usernames.Validate`, de ADM-01), pero **no se reserva**: la disponibilidad se comprueba al crear la cuenta. |
| S7 | Datos personales de solicitudes rechazadas | Se conservan. Un borrado automático después de N días queda para una decisión aparte (protección de datos). |
| S8 | Avisar a los admins de una solicitud nueva | Fuera de alcance: depende del proveedor de correo, o de una alerta en el centro de notificaciones más adelante. |

## 3. Modelo de datos

**Tabla `access_requests`, columnas nuevas:**

| Columna | Tipo | Regla |
|---|---|---|
| `first_name` | `varchar(80)` | Opcional. Si viene, `full_name` se arma con nombres y apellidos. |
| `last_name` | `varchar(80)` | Opcional |
| `requested_username` | `varchar(30)` | Opcional, en minúsculas |
| `reviewed_at` | `timestamptz` null | Último cambio de estado |
| `reviewed_by_user_id` | `uuid` null | FK a `users`, `SET NULL` |
| `linked_user_id` | `uuid` null | FK a `users`, `SET NULL` |
| `updated_at` | `timestamptz` | |

**Otros cambios:**
- `status`: check `IN ('pending','reviewed','approved','rejected','created')`.
- Índice por `(email, status)` para la regla S3.
- Migración `SolicitudesAccesoRevision`: `pendiente` → `pending`; `updated_at = created_at`.

## 4. Endpoints

| Método y ruta | Quién | Qué hace |
|---|---|---|
| `POST /api/auth/access-requests` | Público, con límite de intentos | 🔧 + `firstName`, `lastName` y `requestedUsername` (opcionales). Regla S3. |
| `GET /api/access-requests?status=&search=` | admin (en ADM-03, módulo `accesos`) | 🆕 Lista de la más reciente a la más antigua. `search` busca en nombre, correo y usuario propuesto. |
| `PATCH /api/access-requests/{id}/status` | admin | 🆕 `{ status, linkedUserId? }`. Reglas S2 y S5. Responde la solicitud actualizada. |
| `POST /api/access-requests/{id}/link` | admin | 🆕 `{ userId }`. Pasa a `created` (S4). `404` si el usuario no existe. |
| `POST /api/users` | admin | 🔧 + `accessRequestId` opcional (S4). |

**`AccessRequestDto`:** `id`, `firstName`, `lastName`, `fullName`, `email`, `requestedUsername`, `institution`, `message`, `status`, `createdAt`, `updatedAt`, `reviewedAt`, `reviewedByName`, `linkedUserId`, `linkedUserName`.

**Errores:**
- `409`: el cambio de estado no está permitido, la solicitud ya está vinculada a otra cuenta, o se quiere crear la cuenta de una solicitud que no está aprobada.
- `404`: la solicitud no existe.

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Auth/AccessRequestsController.cs   ← /api/access-requests
back/src/ClinicApp.Api/Modules/Auth/AccessRequestDtos.cs
back/src/ClinicApp.Api/Data/Migrations/…_SolicitudesAccesoRevision.cs
back/tests/ClinicApp.Api.Tests/Integration/AccessRequestsTests.cs
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Auth/AuthEntities.cs` | Columnas nuevas; `AccessRequestStatus` con los 5 estados y los cambios permitidos (S2) |
| `Auth/AuthConfiguration.cs` | Check, FKs e índice |
| `Auth/AuthDtos.cs` | `AccessRequestRequest` + campos nuevos |
| `Auth/AuthController.cs` | Regla S3 en el endpoint público |
| `Auth/UserDtos.cs`, `Auth/UsersController.cs` | `accessRequestId` al crear la cuenta |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación |

## 6. Pruebas

- **Público:**
  - crea `pending`;
  - con el mismo correo actualiza y vuelve a `pending` (S3);
  - si la anterior está `created`, crea una nueva;
  - usuario propuesto con formato inválido → `400`;
  - respuesta idéntica exista o no la cuenta;
  - el límite de intentos sigue aplicando.
- **Listado:** orden; filtro por estado; búsqueda sin distinguir acentos ni mayúsculas; `403` sin admin.
- **Estados:** cada cambio permitido de S2 y uno no permitido (`409`); `created` → `rejected` da `409`; queda registrado quién y cuándo revisó.
- **Crear cuenta con `accessRequestId`:**
  - solicitud aprobada → la cuenta se crea y la solicitud queda `created` y vinculada, en la misma transacción;
  - solicitud no aprobada → `409`, y no se crea la cuenta.
- **`link`:** a una cuenta existente; a otra cuenta cuando ya está vinculada → `409`.

## 7. Cambios en el front

- `auth.queries.ts`, `useAccessRequest`: manda `firstName`, `lastName` y `requestedUsername`, y deja de llamar a `identityService.request` en modo real.
- `access-requests-page.tsx`, en modo real:
  - lee de `GET /access-requests`;
  - las acciones usan `PATCH /status` y `/link`, en vez de `catalogService.reviewRequest` y `completeRequest`;
  - se quita el aviso "guardadas en este navegador".
- `account-access-dialog.tsx`, en modo real: con `request`, manda `accessRequestId` en `POST /users`, en vez de llamar después a `catalogService.completeRequest`.
- `saas/types.ts`, `AccessRequest`: agregar `message`, `reviewedAt` y `linkedUserName`.

## 8. Implementación

**Commit:** `07d5bb3` — back, front, pruebas y documentación.

**Cambios respecto de lo aprobado:**
- **S5, persona elegida al aprobar:** el front deja elegir también un profesional **sin cuenta**. Se guarda en dos columnas propias, `suggested_user_id` y `suggested_professional_id`, separadas de `linked_user_id`. Elegirla al aprobar es una anotación; vincular de verdad solo ocurre al crear o vincular la cuenta.
- **S2, de `approved` a `approved`:** permitido, porque el front muestra "Aprobar" en una solicitud ya aprobada, y sirve para cambiar la persona elegida.
- **S3, una sola solicitud abierta por correo:** en vez del índice `(email, status)`, un índice **único** parcial `ix_access_requests_open_email` (`WHERE status <> 'created'`). Lo garantiza la base: diez envíos simultáneos dejan una sola solicitud.
- **Migración:** como el endpoint anterior creaba una fila por envío, la migración deja solo la más reciente de cada correo (lo mismo que hace S3) para poder crear el índice. También separa los nombres viejos (primera palabra como nombres y el resto como apellidos).
- **Validación extra:** nombres y apellidos juntos, hasta 120 caracteres (el largo de `full_name`).
- **Concurrencia:** la solicitud se bloquea (`FOR UPDATE`) al crear o vincular la cuenta: dos admins a la vez no crean dos cuentas para la misma solicitud.
- **E2E:** `access-requests.spec.ts`, el flujo completo desde otro navegador.

**Detalle vigente:** [`endpoints-api.md` § 4](./endpoints-api.md#4-auth), "Revisión de solicitudes", y [`pruebas.md`](./pruebas.md).
