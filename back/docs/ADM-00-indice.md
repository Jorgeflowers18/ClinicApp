# ADM-00 — Índice: backend para la nueva administración del frontend

- **Responsable:** Jorge Flores (backend). La adaptación del frontend, por definir.
- **Fecha:** 2026-11-28.
- **Estado:** ADM-01 a ADM-06 aprobados e implementados (2026-11-28 y 29). ADM-07, en revisión.
- **Origen:** commits del 26 al 28 de noviembre (Fonbort, `ad2b313` a `a71081e`), que agregaron Accesos (usuarios y profesionales, roles, solicitudes) y Administración (sedes, consultorios, especialidades, tipos de profesionales).
- **Prefijo `ADM-`:** distingue estos planes de los anteriores (`plan-*.md`). A diferencia de los anteriores, **los planes ADM se conservan** una vez implementados, como registro de lo decidido: cada uno se commitea por separado, con su estado y los commits que lo implementaron. El detalle vigente de los endpoints está en `endpoints-api.md` y el de las pruebas en `pruebas.md`.

## 1. Por qué hacen falta

El frontend nuevo guarda casi todo en el `localStorage` del navegador, en la clave `clinicapp.saas-demonstration.v1`, aunque se use con la API real. Lo hacen `front/src/modules/saas/catalog-services.ts` y `services.ts`. Consecuencias:

- Lo que configura un administrador solo existe en su navegador. Nadie más lo ve, se pierde si se borran los datos del navegador y no entra en los respaldos.
- El inicio de sesión con nombre de usuario falla en otro equipo.
- El administrador no ve las solicitudes de acceso enviadas desde otros equipos.
- Los roles propios solo restringen la navegación en el navegador donde se configuraron.
- La agenda no sabe de vacaciones ni de sedes desactivadas.

Estos planes llevan cada dato a la base de datos y dan al frontend los endpoints para dejar de usar el navegador en modo real. **El modo demostración (`/login?demo=1`) sigue igual, 100 % local**: no usa ningún endpoint nuevo.

## 2. Planes y orden

| Orden | Plan | Sección del front | Resuelve |
|---|---|---|---|
| 1 | ✅ [`ADM-01-cuentas-identidad.md`](./ADM-01-cuentas-identidad.md), implementado (`f94f423`, `d85a1f0`) | Login, Mi perfil, Gestionar acceso | Nombre de usuario, inicio de sesión con usuario o correo, estados de cuenta (pendiente, bloqueada) |
| 2 | ✅ [`ADM-02-solicitudes-acceso.md`](./ADM-02-solicitudes-acceso.md), implementado (`07d5bb3`) | Accesos → Solicitudes de acceso | Revisar, aprobar, rechazar y vincular solicitudes |
| 3 | ✅ [`ADM-03-roles-modulos.md`](./ADM-03-roles-modulos.md), implementado (`8df3fa3`) | Accesos → Roles, y la navegación | Roles propios con módulos, aplicados **por el servidor** |
| 4 | ✅ [`ADM-04-tipos-especialidades.md`](./ADM-04-tipos-especialidades.md), implementado | Administración → Especialidades y Tipos de profesionales | Catálogos en la base, y especialidad como relación en vez de texto |
| 5 | ✅ [`ADM-05-ficha-personal.md`](./ADM-05-ficha-personal.md), implementado | Accesos → Usuarios y profesionales | Persona única (cuenta + profesional), cédula, teléfono, sedes asignadas, directorio en un solo endpoint |
| 6 | ✅ [`ADM-06-ausencias-estado-profesional.md`](./ADM-06-ausencias-estado-profesional.md), implementado | Estado profesional, Citas | Vacaciones, permisos y retiro, aplicados en la agenda |
| 7 | [`ADM-07-sedes.md`](./ADM-07-sedes.md) | Administración → Sedes | Activar o desactivar sedes y protegerlas al borrar |

**Dependencias:**
- 02 usa el nombre de usuario de 01.
- 05 usa los catálogos de 04 y las sedes asignadas, que 07 protege.
- 06 extiende el `PUT /staff` de 05.
- 03 es independiente, pero conviene hacerlo después de 01 y 02, porque toca **todos** los controladores.
- 07 se puede adelantar: es pequeño y no depende de nadie (la protección al borrar se completa cuando exista 05).

## 3. Mapa: sección del front → endpoint

**Estado:** ✅ existe y no cambia · 🔧 existe y se amplía · 🆕 nuevo.

### Login y recuperación

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| Ingresar con usuario o correo | `POST /api/auth/login` (`identifier`) | 🔧 | 01 |
| ¿Olvidaste tu contraseña? con usuario o correo | `POST /api/auth/password-recovery` (`identifier`) | 🔧 | 01 |
| Restablecer contraseña con el enlace | `POST /api/auth/password-reset` (además marca la contraseña como elegida) | 🔧 | 01 |
| Solicitar acceso, con nombres y usuario propuesto | `POST /api/auth/access-requests` | 🔧 | 02 |

### Sesión y Mi perfil

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| Datos de la sesión: usuario, módulos permitidos, nombres y teléfono | `GET /api/auth/me` y la respuesta del login y del refresh | 🔧 | 01, 03, 05 |
| Mi perfil: cambiar mi nombre de usuario | `PUT /api/auth/me/username` | 🆕 | 01 |
| Mi perfil: nombres, apellidos y teléfono | `PUT /api/auth/me/identity` | 🆕 | 05 |
| Mi perfil: foto, título y biografía | `PUT /api/auth/me/profile` | ✅ | — |
| Comprobar si un nombre de usuario está libre | `GET /api/users/username-availability` | 🆕 | 01 |

### Accesos → Usuarios y profesionales

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| Listado unificado (personas con su cuenta y su profesional) | `GET /api/staff` | 🆕 | 05 |
| Ver perfil | `GET /api/staff/{id}` | 🆕 | 05 |
| Registrar profesional | `POST /api/staff` | 🆕 | 05 |
| Editar perfil (datos personales, profesionales y sedes, en una sola operación) | `PUT /api/staff/{id}` | 🆕 | 05, 06 |
| Nuevo usuario / Crear cuenta | `POST /api/users` (+ `username`, `accessRoleIds`, `firstName`, `lastName`, `accessRequestId`) | 🔧 | 01, 02, 03, 05 |
| Gestionar acceso: correo, usuario, roles y estado | `PUT /api/users/{id}` (+ `username`, `status`, `accessRoleIds`) | 🔧 | 01, 03 |
| Bloquear o desbloquear cuenta | `PUT /api/users/{id}` (`status`) | 🔧 | 01 |
| Reenviar invitación / Restablecer acceso / Solicitar cambio de contraseña | `POST /api/users/{id}/password-link` (+ `revokeSessions`) | 🔧 | 01 |
| Estado profesional: vacaciones y permisos | `GET`, `POST`, `PUT` y `DELETE` en `/api/professionals/{id}/absences` | 🆕 | 06 |
| Estado profesional: activo, inactivo o retirado | `PUT /api/staff/{id}` (`professional.status`) | 🆕 | 06 |

### Accesos → Roles

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| Catálogo de módulos asignables | `GET /api/access-roles/modules` | 🆕 | 03 |
| Listado de roles, con cuántos usuarios tiene cada uno | `GET /api/access-roles` | 🆕 | 03 |
| Nuevo rol | `POST /api/access-roles` | 🆕 | 03 |
| Editar, activar o desactivar un rol | `PUT /api/access-roles/{id}` | 🆕 | 03 |

### Accesos → Solicitudes de acceso

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| Listado y búsqueda | `GET /api/access-requests` | 🆕 | 02 |
| Revisar, aprobar, rechazar o volver a revisar | `PATCH /api/access-requests/{id}/status` | 🆕 | 02 |
| Vincular con una cuenta existente | `POST /api/access-requests/{id}/link` | 🆕 | 02 |
| Crear la cuenta desde la solicitud | `POST /api/users` con `accessRequestId` | 🔧 | 02 |

### Administración

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| Sedes: crear, editar, borrar y horarios | `PUT /api/institution/profile` (+ protección al borrar sedes con personal) | 🔧 | 07 |
| Sedes: activar o desactivar | `PATCH /api/institution/branches/{id}/status` | 🆕 | 07 |
| Consultorios | `GET`, `POST` y `PUT` en `/api/rooms` | ✅ | — |
| Especialidades | `GET`, `POST` y `PUT` en `/api/specialties` | 🆕 | 04 |
| Tipos de profesionales | `GET`, `POST` y `PUT` en `/api/professional-types` | 🆕 | 04 |

### Citas

| Acción en el front | Endpoint | Estado | Plan |
|---|---|---|---|
| No permitir citas con un profesional de vacaciones o con permiso | `POST` y `PUT` en `/api/appointments` (regla nueva en la disponibilidad) | 🔧 | 06 |
| Mostrar las ausencias en el calendario | `GET /api/absences?from&to` | 🆕 | 06 |
| Horario de la sede al agendar | `GET /api/institution/profile` (texto `hours`) | ✅ | — |

### Lo que no necesita endpoint

- **Solo de la demostración:** selector de organización, planes comerciales, "credencial temporal" y la página `/activar-cuenta`. En modo real el frontend debe ocultarlos (ver § 4, T4).
- **Ya funciona con la API:** consultorios, perfil institucional, sedes y sus horarios, y el enlace de contraseña.

## 4. Decisiones transversales

| # | Decisión | Propuesta |
|---|---|---|
| T1 | Una o varias clínicas | **Una sola clínica**, como hoy. El `organizationId` del frontend (`frontend-institution-current`) no se manda a la API. Cuando se retome [`plan-multiclinica.md`](./plan-multiclinica.md), las tablas nuevas de estos planes reciben `institution_id` como las demás. |
| T2 | Valores de estados y tipos | **Los mismos que usa el frontend**, como en el resto de la API: `active`, `blocked`, `pending`, `ACTIVE`, `RETIRED`, `VACATION`… Así no hay traducciones en el cliente. |
| T3 | Datos que hoy están en los navegadores | **No se migran.** Es configuración reciente, sin respaldo y distinta en cada navegador. Después del despliegue, el administrador la vuelve a cargar en la pantalla, ya contra la API. Lo que sí se migra son los datos que ya están en la base: los textos de especialidad y los nombres de usuarios y profesionales. |
| T4 | Modo demostración | Se mantiene local y sin cambios. Se **recomienda ocultar el enlace "Explorar funciones SaaS" en producción** con una variable `VITE_DEMO_ENABLED`. Es un cambio solo del frontend. |
| T5 | Errores | Las mismas convenciones de siempre: `400` de validación con `errors` por campo, `409` con `FieldConflict` (campo y mensaje) para duplicados o reglas de negocio, `404` si no existe y `403` sin permiso. El front local usa `422`: al adaptarlo se pasa a `400`. |
| T6 | Contratos del frontend | Después de cada plan, `npm run api:types` regenera `front/src/shared/api/schema.d.ts`, y el front cambia los `catalogService.*` y `demoStaffAdapter.*` de modo real por llamadas HTTP. Cada plan lista esos cambios en su sección "Cambios en el front". |
| T7 | Pruebas | xUnit contra `clinicapp_test`, como siempre. Cada plan lista sus casos y se documentan en `pruebas.md`. |
| T8 | Dónde va el código | Cuentas, roles y solicitudes van en `Modules/Auth/`. Catálogos, ficha del personal y ausencias van en un módulo nuevo, `Modules/Staff/`, que usa `Professional` de `Appointments`. Las sedes siguen en `Modules/Institution/`. |

## 5. Al terminar cada plan

1. Las pruebas pasan, y se documentan en `pruebas.md` y en `endpoints-api.md`.
2. El plan se marca como implementado: estado, commits y lo que cambió respecto de lo aprobado (§ Implementación).
3. Se actualiza la tabla del § 2 de este índice.
4. Commit y push, uno por plan: la implementación y el plan juntos.
