# ADM-03 — Roles con módulos, aplicados por el servidor

- **Responsable:** Jorge Flores
- **Orden:** 3 de [`ADM-00-indice.md`](./ADM-00-indice.md). Es el más grande: toca la autorización de **todos** los controladores.
- **Estado:** ✅ aprobado e implementado el 2026-11-28 (back y front). Commit `8df3fa3`. Ver § 11.
- **Depende de:** nada, aunque conviene hacerlo después de ADM-01 y ADM-02.
- **Sección del front:** Accesos → Roles (`saas/components/access-catalog-management.tsx`, `role-module-selector.tsx`), la selección de roles en Gestionar acceso, y la navegación y las guardas (`nav-config.ts`, `navigation-visibility.ts`, `protected-route.tsx`).

## 1. Qué se resuelve

En el front, el admin crea roles ("Asistente de inventario") y elige qué módulos ve cada uno. A una persona se le pueden asignar varios. Pero:

- **Roles y asignaciones viven en el navegador** (`accessRoles`, `serverStaffSettings[...].accessRoleIds`).
- **El servidor solo conoce tres roles fijos** (`admin`, `recepcion` y `medico`) y autoriza con `[Authorize(Roles = …)]`.
- Si el admin limita a alguien, la limitación solo se aplica en el navegador del admin. Desde su propio equipo, esa persona ve todo lo que le permite su rol fijo. **La restricción no protege nada.**

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| P1 | Catálogo de módulos | **Fijo en el código** (`AccessModules.cs`), con ids estables en minúsculas y su etiqueta. El front hoy usa la etiqueta como id ("Personal y accesos"); al adaptarse usa estos ids. Ver § 3. |
| P2 | Roles | Tabla `access_roles`: nombre único (sin distinguir mayúsculas ni acentos), descripción, activo y módulos. Tres roles **de sistema** (`builtin`: `admin`, `recepcion`, `medico`) que se siembran con **exactamente** los permisos de hoy, así nada cambia hasta que el admin edite un rol. No se borran: se desactivan. |
| P3 | Asignación | Tabla `user_access_roles`, con uno o más roles por cuenta. Lo que la persona puede usar es la **unión** de los módulos de sus roles **activos**. |
| P4 | Qué decide el servidor | **Los módulos deciden el acceso a cada controlador:** se cambia el `[Authorize(Roles = …)]` de la clase por `[RequireModule(...)]` (tabla del § 6). Las **restricciones finas** que hoy van en métodos sueltos se conservan con el **rol base** (P5). Ejemplos: borrar pacientes solo admin, escribir en inventario solo admin o recepción. |
| P5 | Rol base (`users.role`) | **Se conserva**, obligatorio, uno de los tres. Sirve para las restricciones finas y para la lógica que depende del rol, como el profesional por defecto del médico. El front ya lo manda: `account-access-dialog` toma el primer rol de sistema elegido. |
| P6 | Escalada de privilegios | Quien administra accesos **solo puede crear o asignar roles con módulos que él mismo tiene**, que es la misma regla `assignableIds` del front. Y solo una cuenta con rol base `admin` puede poner a otra el rol base `admin` o el rol de sistema Administrador. |
| P7 | Protección del Administrador | El rol de sistema `admin` no se renombra, no se desactiva y conserva `accesos` y `administracion`. Siempre queda al menos una cuenta activa con esos dos módulos. Nadie puede quitarse a sí mismo el acceso a `accesos`. Son las mismas reglas de `protectAdministration` del front. |
| P8 | Cómo viajan los módulos | **En el token**, claim `modules` (lista). Se calculan al iniciar sesión y en cada refresh. Un cambio de roles se aplica en un máximo de 15 minutos (`AccessTokenMinutes`). Para cortar el acceso de inmediato está bloquear la cuenta (ADM-01), que cierra las sesiones. `AuthUserDto` trae `modules`, para que el front arme el menú y las guardas. |
| P9 | Cobertura | Una prueba recorre **todos** los endpoints registrados y falla si alguno no tiene `[RequireModule]`, `[AllowAnonymous]` o una marca explícita `[AnyAuthenticated]`. Así ningún endpoint nuevo queda sin decidir. |

## 3. Catálogo de módulos (P1)

| Id | Etiqueta en el front | Grupo en el front | Admin | Recepción | Médico |
|---|---|---|:-:|:-:|:-:|
| `panel` | Panel | Operación | ✅ | ✅ | ✅ |
| `pacientes` | Pacientes | Atención clínica | ✅ | ✅ | ✅ |
| `citas` | Citas | Atención clínica | ✅ | ✅ | ✅ |
| `historia_clinica` | Historia clínica | Atención clínica | ✅ | — | ✅ |
| `tratamientos` | Tratamientos | Atención clínica | ✅ | ✅ | ✅ |
| `inventario` | Inventario | Operación | ✅ | ✅ | — |
| `mensajeria` | Mensajería | Operación | ✅ | ✅ | — |
| `finanzas` | Finanzas | Operación | ✅ | ✅ | — |
| `reportes` | Reportes | Operación | ✅ | — | — |
| `accesos` | Personal y accesos | Configuración | ✅ | — | — |
| `administracion` | Administración | Configuración | ✅ | — | — |
| `perfil_institucional` | Perfil institucional | Configuración | ✅ | — | — |

Las columnas Admin, Recepción y Médico son los **roles de sistema sembrados**. Reproducen lo que hoy permiten `Roles.cs` y `defaultGrant` del front.

## 4. Modelo de datos

**`access_roles`:**

| Columna | Tipo | Regla |
|---|---|---|
| `id` | `uuid` | UUID v7 |
| `name` | `varchar(80)` | |
| `normalized_name` | `varchar(80)` | Índice único. Minúsculas y sin acentos, igual que `normalizedCatalogName` del front. |
| `description` | `varchar(300)` | |
| `active` | `bool` | |
| `builtin` | `varchar(10)` null | Índice único parcial. `admin`, `recepcion` o `medico`. |
| `modules` | `text[]` | Solo ids del catálogo (se valida en el código) |
| `created_at`, `updated_at` | `timestamptz` | |

**`user_access_roles`:** `(user_id, access_role_id)` como PK. `ON DELETE CASCADE` con `users` y `RESTRICT` con los roles.

**Migración `RolesModulos`:**
- siembra los tres roles de sistema (§ 3), con ids fijos;
- asigna a cada cuenta el rol de sistema de su `role` actual.

## 5. Endpoints

| Método y ruta | Módulo | Qué hace |
|---|---|---|
| `GET /api/access-roles/modules` | `accesos` | 🆕 `[{ id, label, group }]` en el orden del § 3 |
| `GET /api/access-roles` | `accesos` | 🆕 `[{ id, name, description, active, builtin, modules, userCount }]` |
| `POST /api/access-roles` | `accesos` | 🆕 `{ name, description, active, modules }`. Reglas P6 y P7. |
| `PUT /api/access-roles/{id}` | `accesos` | 🆕 Igual que `POST`. Activar o desactivar es este mismo `PUT` con `active`, como hace hoy el front. |
| `GET /api/users` | `accesos` | 🔧 `UserDto` + `accessRoleIds` |
| `POST /api/users` y `PUT /api/users/{id}` | `accesos` | 🔧 + `accessRoleIds` (mínimo uno; activos, o ya asignados antes). Reglas P5 a P7. |
| `POST /api/auth/login`, `POST /api/auth/refresh`, `GET /api/auth/me` | — | 🔧 `AuthUserDto` + `modules` (P8) |

**Errores (`409` con el campo afectado):**
- nombre duplicado (`name`);
- rol de Administrador protegido (`modules` o `active`);
- quedaría la clínica sin administración (`accessRoleIds`);
- módulos que no tienes (`modules`);
- rol inactivo en una asignación nueva (`accessRoleIds`).

## 6. Mapa de controladores → módulo (P4)

Es un **borrador**: al implementar, cada fila se confirma contra el uso real del front. El caso típico son las búsquedas que usan varias pantallas. "Varios" significa que basta con **uno** de esos módulos. El mapa definitivo está en § 11.

| Controlador o endpoint | Hoy | Propuesta |
|---|---|---|
| `appointments`, `schedule-blocks` | Todos | `citas` |
| `GET professionals`, `GET rooms`, `GET treatments` (catálogos de apoyo) | Todos | Con sesión (`[AnyAuthenticated]`) |
| `POST` y `PUT professionals` | admin | `accesos` (+ rol base admin, como hoy) |
| `POST` y `PUT rooms` | admin | `administracion` |
| `POST` y `PUT treatments` | Todos (clase) | `tratamientos` |
| `users`, `access-requests`, `access-roles` | admin | `accesos` |
| `clinical-history/*` (4 controladores) | admin, médico | `historia_clinica` |
| `GET patients`, `GET patients/{id}` | Todos | Varios: `pacientes`, `citas`, `historia_clinica`, `tratamientos`, `finanzas` |
| `POST patients` | Todos | `pacientes` |
| `PUT patients/{id}` | Todos | Varios: `pacientes`, `historia_clinica` (la historia edita los datos del paciente: `record-workspace.tsx`) |
| `DELETE patients/{id}`, `POST restore` | admin, recepción / admin | `pacientes` (+ las restricciones de rol base de hoy) |
| `treatment-assignments` | Todos / `POST` admin, médico | `GET`: varios (`tratamientos`, `historia_clinica`, `finanzas`). `POST`: `historia_clinica`. |
| `finance` | admin, recepción | `finanzas` |
| `GET inventory/items` y `GET inventory/items/options` | Todos | Varios: `inventario`, `historia_clinica` (materiales y lotes de la atención) |
| Escrituras de `inventory/items`, `purchase-orders`, `suppliers`, `sterilization-cycles` | admin, recepción | `inventario`. Confirmar si la historia lee ciclos de esterilización. |
| `alerts` | Todos | Con sesión: centro de notificaciones del encabezado |
| `notifications` | Todos / escrituras admin, recepción | `GET`: con sesión (centro global). `summary` y `template`: `mensajeria`. |
| `GET reports/summary` y `GET reports/agenda` | Todos | Varios: `panel`, `reportes` |
| `reports/productivity`, `treatments` e `inventory` | admin | `reportes` |
| `GET institution/public` | Público | Público |
| `GET institution/profile` | Todos | Con sesión (marca, sedes y horarios en varias pantallas) |
| `PUT institution/profile` | admin | Varios: `perfil_institucional`, `administracion` (las sedes se guardan por aquí) |
| `specialties`, `professional-types` (ADM-04) | — | `GET`: con sesión. Escrituras: `administracion`. |
| `staff` (ADM-05) | — | `accesos` |
| `absences` (ADM-06) | — | `GET /absences`: varios (`citas`, `accesos`). Escrituras: `accesos`. |

## 7. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Auth/
├── AccessModules.cs              ← catálogo fijo (§ 3)
├── AccessRoleEntities.cs         ← AccessRole, UserAccessRole y su configuración
├── AccessRoleDtos.cs
├── AccessRolesController.cs      ← /api/access-roles
└── AccessRoleRules.cs            ← P6 y P7, compartidas con UsersController
back/src/ClinicApp.Api/Common/
├── RequireModuleAttribute.cs     ← [RequireModule("citas", "pacientes")] y [AnyAuthenticated]
└── ModuleAuthorization.cs        ← proveedor de políticas "module:<ids>" y su handler, que lee el claim
back/src/ClinicApp.Api/Data/Migrations/…_RolesModulos.cs
back/tests/ClinicApp.Api.Tests/Integration/AccessRolesTests.cs
back/tests/ClinicApp.Api.Tests/Integration/ModuleAuthorizationTests.cs
back/tests/ClinicApp.Api.Tests/Unit/EndpointCoverageTests.cs   ← P9
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Auth/TokenService.cs` | Claim `modules` |
| `Auth/AuthController.cs`, `Auth/AuthDtos.cs` | `modules` en login, refresh y `me` |
| `Auth/UsersController.cs`, `Auth/UserDtos.cs` | `accessRoleIds` y reglas P5 a P7 |
| `Program.cs` | Registrar el proveedor de políticas |
| Los ~25 controladores | `[Authorize(Roles = …)]` de clase → `[RequireModule]` según el § 6. Los `[Authorize(Roles)]` de método se quedan. |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `back/backlog.md` (tabla de roles de § Transversal) | Documentación |

## 8. Pruebas

- **Sin cambios visibles:** con los roles sembrados, las pruebas actuales de cada módulo siguen pasando igual. Es la red de seguridad principal.
- **Roles:**
  - crear, editar, desactivar y volver a activar;
  - nombre duplicado sin acentos → `409`;
  - módulo inexistente → `400`;
  - el rol de Administrador protegido (renombrar, desactivar o quitarle `accesos` → `409`).
- **Escalada (P6):** quien no tiene `finanzas` no puede crear ni asignar un rol con `finanzas`; solo el rol base `admin` puede asignar el rol de Administrador.
- **Protección (P7):** no puedes quitarte `accesos`; el último administrador no puede perderlo.
- **Autorización:**
  - con un rol propio solo con `inventario`: `GET /inventory/items` da 200 y `GET /finance/...` da 403;
  - con dos roles se suman los módulos;
  - con un rol desactivado se pierden sus módulos en el siguiente refresh;
  - lookups compartidos: con `citas`, `GET /patients` da 200.
- **Token:** `modules` en login, refresh y `me`.
- **Cobertura (P9):** ningún endpoint sin decisión.

## 9. Cambios en el front

- `nav-config.ts`: cada `NavItem` lleva el id de módulo del § 3. `navigationSections` sale de `GET /access-roles/modules`.
- `navigation-visibility.ts` y `protected-route.tsx`, en modo real: usan `user.modules` de la sesión y dejan de leer `serverStaffSettings[...].accessRoleIds`.
- `access-catalog-management.tsx` y `role-module-selector.tsx`, en modo real: los roles salen de `GET` y se guardan con `POST`/`PUT /access-roles`, en vez de `catalogService.saveRole`. Los ids de módulo pasan de etiqueta a id.
- `account-access-dialog.tsx`: manda `accessRoleIds` en `POST`/`PUT /users`.
- `access-catalogs.ts`: `accessRoles`, `assignedRoles` y `defaultGrant` quedan solo para la demostración.

## 10. Fuera de alcance

- Permisos por acción dentro de un módulo (ver, crear, editar, exportar). El front tiene la idea (`PermissionAction`) pero no la usa en modo real. Las acciones finas siguen con el rol base (P4).
- Roles distintos por sede: es multi-clínica o multi-sede, para más adelante.

## 11. Implementación

**Commit:** `8df3fa3` — back, front, pruebas y documentación.

**Mapa definitivo de controladores → módulo:** quedó en [`endpoints-api.md` § Roles y módulos](./endpoints-api.md#roles-y-módulos). Respecto del borrador del § 6, al confirmarlo contra el uso real del front:
- `GET /patients` también acepta `mensajeria` (la vista previa de mensajes busca el paciente).
- `GET /appointments` acepta `citas`, `pacientes`, `historia_clinica` y `mensajeria` (pestañas de citas del paciente y de la historia, y la vista previa).
- `GET /treatment-assignments` también acepta `pacientes` (pestaña de tratamientos del paciente).
- `GET /inventory/items/options` también acepta `tratamientos` (insumos del formulario de tratamiento).
- `GET /treatments/:id` es para cualquier sesión, como el catálogo.
- `GET /clinical-history/patients/:id` sigue solo con `historia_clinica`: la recepción no lee la historia, como antes.
- Los ciclos de esterilización: solo `inventario` (la historia no los lee).

**Restricciones por rol base:** se conservan donde el plan lo decía (escribir en inventario, dar de baja y restaurar pacientes, crear y editar profesionales). Donde el rol de método era el permiso mismo (reportes detallados, `PUT /institution/profile`, escrituras de consultorios, plantilla de mensajes, `POST /treatment-assignments`), ahora decide el módulo.

**Otros cambios respecto de lo aprobado:**
- **Regla nueva (P6):** quien no tiene rol base `admin` no puede editar ni pedir un enlace de contraseña para una cuenta admin o con módulos que no tiene (`403`). Sin ella, con el enlace podría tomar la cuenta del admin. Dos pruebas de ADM-01 pasaron a esperar ese `403` en vez del `409` "último admin".
- **Claim `modules`:** es un solo texto con los ids separados por espacios, siempre presente (vacío si no tiene módulos). Un token sin el claim (emitido antes de ADM-03) usa los módulos de su rol base, como máximo 15 minutos.
- **Rol base admin solo en un propio:** "No puedes quitarte el rol de administrador" ahora solo aplica si la cuenta ya era admin, porque una cuenta con `accesos` sin ser admin también se edita a sí misma.
- **Candado:** los cambios de roles y de cuentas que pueden dejar a la clínica sin administración se atienden de a uno (`pg_advisory_xact_lock`).
- **Front:** los ids de módulo no reemplazaron a las etiquetas; `saas/lib/api-modules.ts` traduce entre los dos, así la demostración sigue igual. Sin "Panel", el inicio lleva a la primera pantalla permitida. Al guardar un rol, la sesión se renueva por si es propio.
- **Pruebas:** `ModuleAuthorizationTests` quedó dentro de `AccessRolesTests`. E2E nueva: `access-roles.spec.ts`.

**Detalle vigente:** [`endpoints-api.md`](./endpoints-api.md) (§ Roles y módulos, § Roles de acceso) y [`pruebas.md`](./pruebas.md).
