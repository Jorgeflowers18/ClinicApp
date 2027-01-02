# PL-01: la cuenta y la sesión de plataforma

- **Estado:** ✅ Hecha el 2027-01-02 (migración `CuentasDePlataforma`). Lo vigente ya está en `estructura-base.md` § 5 (`platform_admins`), `endpoints-api.md` § 15, `pruebas.md`, `back/README.md` y las guías de despliegue (`proceso-despliegue-back.md` § 11 y `proceso-despliegue-prod.md` § 7.1); este archivo queda como registro hasta cerrar la carpeta. Decisiones P5, P6 y P7 aprobadas el 2026-12-28; P6 y P18 (salir sin correo) ajustadas el 2027-01-02.
- **Distinto de lo escrito abajo:**
  - **La superficie en producción** exige el encabezado `plataforma` **y** el host de `PLATFORM_URL`: si el bloque de nginx de las clínicas no reemplazara el encabezado, uno puesto por el navegador no alcanza (§ 2 decía solo el encabezado).
  - **Los endpoints de plataforma comprueban en la base** que la cuenta siga activa: el token de una cuenta recién desactivada no sirve ni los 15 minutos que le quedan.
  - **CORS:** el origen de `PLATFORM_URL` se suma solo; no hace falta `Cors__AllowedOrigins__1`.
  - **`platform-admin reset-second-factor`** se suma en PL-02, con el segundo factor.
  - **El registro de acciones** del comando (`comando_servidor`) se conecta en PL-05, cuando exista `platform_audit`.
  - **La prueba "no arranca el servidor web"** se comprobó a mano en desarrollo (el comando termina en unos segundos y no abre el puerto); las pruebas llaman al comando directamente.
- **Responsable:** Jorge Flores.
- **Depende de:** PL-00.

## Objetivo

- Que exista una cuenta de plataforma, separada de las clínicas, que solo entra por `plataforma.midominio.com`.
- Que todo funcione **sin correo** (P18): la primera cuenta sale de un comando en el servidor, y las invitaciones y los restablecimientos son enlaces que se copian.

## 1. Datos

**`platform_admins`** (no es de una clínica, no pasa por el filtro global):

| Columna | Tipo | Notas |
|---|---|---|
| `user_id` | `uuid` PK, FK `users` | |
| `active` | `bool` | Para quitar el permiso sin borrar la cuenta |
| `created_at` | `timestamptz` | |
| `created_by_user_id` | `uuid` null | Quién la invitó. `null` para la que crea el comando del servidor (§ 4). |

**`refresh_tokens.institution_id`** pasa a ser opcional: `null` es una sesión de plataforma. Al renovar, el token nuevo sigue siendo de plataforma.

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
- **Funcionan igual que para el personal:** `/auth/refresh`, `/auth/logout`, `/auth/me` (devuelve `platform: true` y ninguna clínica), "Mi perfil" y `/auth/password-reset` con un enlace. Los enlaces de una cuenta de plataforma apuntan a la plataforma (`Platform:BaseUrl`, `PLATFORM_URL`).

**`[RequirePlatform]`** (nuevo, junto a `ModuleAuthorization`): exige el claim `platform` y la superficie `plataforma`.

**Una sesión de plataforma en un endpoint de clínica** responde `403`: no tiene clínica ni módulos. Hay que revisar que `TenantContext` sin clínica nunca devuelva datos. Hoy `HasInstitution` es `false` y los filtros globales comparan con `Guid.Empty`. Una prueba recorre todos los controladores de clínica con una sesión de plataforma.

## 4. Las cuentas de plataforma

### 4.1 El comando del servidor (P6)

La API acepta comandos antes de arrancar el servidor web: si `args[0]` es `platform-admin`, ejecuta el comando contra la base y termina, sin abrir ningún puerto. En el servidor:

```bash
cd ~/ClinicApp/back
docker compose exec api dotnet ClinicApp.Api.dll platform-admin create --email valo@midominio.com --name "Nombre Apellido"
```

| Comando | Qué hace |
|---|---|
| `platform-admin create --email … --name …` | Crea la cuenta **sin contraseña** (`PasswordSetAt = null`), la agrega a `platform_admins` e **imprime el enlace** para elegir la contraseña (72 horas, `Platform:BaseUrl`). Si el correo ya tiene una cuenta que no es personal de ninguna clínica, solo la agrega a `platform_admins`. Si es personal de una clínica, termina con error y no hace nada. |
| `platform-admin password-link --email …` | Imprime un enlace nuevo para una cuenta de plataforma que perdió su contraseña, y anula los anteriores. Es la salida cuando no queda otra cuenta de plataforma activa. |
| `platform-admin reset-second-factor --email …` | Borra el segundo factor de la cuenta (PL-02), para configurarlo de nuevo en el próximo ingreso. |
| `platform-admin list` | Las cuentas de plataforma, con su estado. Nunca imprime secretos. |

**Las reglas del comando:**
- El enlace se escribe **solo en la terminal** (la salida estándar del comando), nunca en el log de la API ni en la base: en la base queda, como hoy, solo el hash del token.
- Quien puede correrlo es quien tiene acceso por SSH al servidor. No hay otra protección, y no hace falta: ese acceso ya permite todo.
- Cada comando que cambia algo queda en `platform_audit` (PL-05) con `user_id = null` y la acción `comando_servidor`.
- `SEED_PLATFORM_EMAIL` **ya no existe**: no hay ninguna variable de cuentas en el `.env`.

### 4.2 Desde la plataforma

| Endpoint (`[RequirePlatform]`) | Qué hace |
|---|---|
| `GET /api/platform/admins` | Lista: nombre, correo, activa, si eligió su contraseña, si configuró el segundo factor (PL-02) y su último ingreso. |
| `POST /api/platform/admins` | `{ email, name }`. Crea la cuenta sin contraseña y devuelve `201` `{ admin, passwordLink: { url, expiresAt } }` para copiarlo. Si el correo ya tiene una cuenta que no es personal de una clínica, la agrega a `platform_admins` y devuelve `passwordLink: null`. |
| `POST /api/platform/admins/{userId}/password-link` | Un enlace nuevo para otra cuenta de plataforma (invitación vencida o contraseña olvidada). Anula los anteriores y cierra sus sesiones. No sirve para la propia cuenta (`409`): para eso está "Mi perfil". |
| `PATCH /api/platform/admins/{userId}` | `{ active }`. Al desactivarla, se cierran sus sesiones. Una cuenta no se puede desactivar a sí misma, ni se puede desactivar la última activa (`409`). |

## 5. Separar la plataforma de las clínicas (P5)

Una cuenta de plataforma no puede tener una ficha en ninguna clínica, ni al revés. La base no lo puede exigir con una restricción (son dos tablas), así que lo controla la API en los lugares donde se podría crear la mezcla:

| Dónde | Qué pasa |
|---|---|
| El admin de una clínica crea o invita a un usuario (`POST /users`, y la cuenta desde una solicitud de acceso) con el correo de una cuenta de plataforma | `400` en `email`: "No se puede usar este correo. Usa otro." No dice por qué. |
| Una solicitud de acceso con el correo de una cuenta de plataforma | Se responde `202`, como a todas, pero no se guarda. |
| VALO crea una clínica cuyo admin es una cuenta de plataforma (PL-05) | `409` en `adminEmail`: "Ese correo es de una cuenta de plataforma. Usa otro." |
| Se invita una cuenta de plataforma con un correo que ya es personal de una clínica (endpoint o comando) | `409`: "Ese correo ya es personal de una clínica. Usa otro." |

**El soporte dentro de una clínica** se da con otra cuenta, con otro correo, que el admin de la clínica invita como a cualquier usuario.

## 6. Sin correo (P18)

- **`GET /api/auth/options`** (público, nuevo): `{ passwordRecovery: bool }`. Es `true` solo si el correo de la plataforma está configurado (`Messaging:Email:Provider`). Los dos logins lo usan para mostrar u ocultar "Recuperar contraseña".
- **`POST /api/auth/password-recovery` sin correo:** responde `202` como siempre, pero no crea el token ni encola nada, para no dejar correos `fallida` en la cola.
- **`POST /users` con `sendEmail: true` sin correo:** ya funciona así (`emailQueued: false`), y el enlace se devuelve para copiarlo. El front oculta la opción "Enviar por correo" con `passwordRecovery: false` (plan 16).
- **Al configurar el correo,** todo vuelve a funcionar sin cambios de código, y se retoman P12 (los correos editables de la plataforma) y PL-04.

## 7. Configuración nueva

| Variable del `.env` | Configuración | Para qué |
|---|---|---|
| `PLATFORM_URL` | `Platform:BaseUrl` y `Cors:AllowedOrigins:1` | La dirección de la plataforma: los enlaces de sus cuentas y su origen en CORS |
| `PLATFORM_ENABLED` | `Platform:Enabled` | El interruptor de § 2 (`true` por defecto) |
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
- **El comando del servidor:**
  - `create` crea la cuenta sin contraseña, imprime un enlace que sirve y no escribe el enlace en el log;
  - con un correo que es personal de una clínica, no hace nada;
  - `password-link` anula el enlace anterior;
  - no arranca el servidor web.
- **Invitar** devuelve un enlace que sirve una vez; **`password-link`** anula el anterior y cierra las sesiones; no sirve para la propia cuenta.
- Desactivar cuentas de plataforma, incluida la última activa.
- Los controles de § 5.
- **Sin correo:** `GET /auth/options` da `false`; `password-recovery` responde `202` sin crear token ni mensaje. Con correo, da `true`.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** la cuenta y la sesión de plataforma, la superficie y el comando del servidor.
- **`endpoints-api.md`:** la sección nueva "Plataforma" y `GET /auth/options`.
- **`pruebas.md`:** las pruebas nuevas.
- **`documentacion/proceso-despliegue-back.md`:** los comandos `platform-admin`, y crear la primera cuenta en el primer despliegue.
