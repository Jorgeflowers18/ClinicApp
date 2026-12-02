# MC-03: roles y alcance

- **Responsable:** Jorge Flores
- **Estado:** ✅ aprobado e implementado el 2026-12-01, con los cambios de § 9.
- **Depende de:** [MC-01](./MC-01-clinicas-y-aislamiento.md). El filtro de sede necesita también [MC-02](./MC-02-sedes-en-los-datos.md). Diseño general en [MC-00](./MC-00-indice.md) § 2.2 y § 2.3.
- **Front:**
  - el alcance y las sedes en la ficha del personal;
  - la agenda de solo lectura del médico;
  - el aviso cuando el médico abre la historia de un paciente que no es suyo;
  - el menú con los módulos nuevos;
  - el rol Jefe de inventario.

  En este commit, lo mínimo para que nada se rompa (§ 9). El resto, en el plan 14 del front (`front/docs/planes-implementacion/14-roles-y-alcance.md`).

## Objetivo

Que dentro de una clínica cada persona vea lo que le corresponde:
- **El alcance:** toda la clínica o solo sus sedes asignadas.
- **El médico:**
  - ve a **todos** los pacientes de la clínica;
  - ve la **historia clínica solo de sus pacientes**, que es lo delicado;
  - ve sus citas, sin poder agendar;
  - no ve nada del inventario.
- **El Jefe de inventario:** un rol nuevo que maneja la bodega.
- **Recepción:** conserva el inventario, y el administrador puede quitárselo (ya se puede hoy; MC-00 § 2.2).

## 1. Decisiones

| # | Decisión | Propuesta | Estado |
|---|---|---|---|
| D1 | Dónde va el alcance | En la ficha: `staff_members.scope`, `clinica` o `sedes`. Las sedes son las que ya tiene asignadas (`staff_branch_assignments`). | ✅ (MC-00 C7) |
| D2 | El administrador | Siempre `clinica`: una ficha con rol base `admin` no puede tener `sedes` (`400`). | ✅ (MC-00 C7) |
| D3 | Alcance `sedes` sin sedes | No se puede guardar: `400` "Asigna al menos una sede". | 🔍 |
| D4 | Qué limita el alcance | Solo lo que es de una sede: consultorios, citas, bloqueos, stock, lotes, movimientos, órdenes de compra, esterilización y cobros. **Nunca** los pacientes, su historia, sus atenciones ni sus tratamientos realizados. | ✅ (MC-00 § 2.2) |
| D5 | Lo que se limita para el médico | **Solo la historia clínica:** los antecedentes y sus versiones, las atenciones con sus notas, y los adjuntos. La lista de pacientes, su ficha y sus tratamientos realizados no se limitan. | ✅ (MC-00 C9, 2026-12-01) |
| D6 | Quién ve la historia de cualquier paciente | Quien tiene `historia_clinica` **y** el módulo nuevo `historias_todas`. Con `historia_clinica` sin `historias_todas`, solo la de sus pacientes: los que tienen con su profesional una cita no cancelada (también futura), una atención o un tratamiento realizado (MC-00 § 2.3). El Administrador tiene `historias_todas`; el Personal médico, no. Una clínica puede dárselo a otro rol, por ejemplo un director médico. | ✅ (2026-12-01) |
| D7 | Quién ve solo "sus" citas | Toda sesión con `mi_agenda` y sin `citas`: sus citas en **todas** las sedes, sin alcance de sede, y sin crear, mover ni cancelar (`403`). La cita se completa sola al registrar la atención, como hoy. | ✅ (MC-00 C9) |
| D8 | El Inicio y las alertas del médico | Con `mi_agenda` sin `citas`, la agenda del Inicio y la alerta "citas de hoy" muestran solo sus citas. Lo demás (pacientes, cumpleaños) no se limita. | 🔍 |
| D9 | El rol Jefe de inventario | Rol de sistema `builtin = 'inventario'` con `panel` e `inventario`, y **rol base** `inventario`. Las escrituras del inventario aceptan los roles base `admin`, `recepcion` e `inventario`. | ✅ (MC-00 C8) |
| D10 | El encargado de una bodega (MC-00 P3) | El mismo rol Jefe de inventario con alcance `sedes`. Si la clínica quiere otro nombre, crea un rol propio con `inventario`. | ✅ Aprobada (2026-12-01) |
| D11 | Cómo viajan | En el token: `scope`, `branches` (los ids con alcance `sedes`) y `professional_id`. Un cambio se aplica en la siguiente renovación (15 minutos como máximo), igual que hoy con los módulos. | 🔍 |
| D12 | Cómo se aplican | Con filtros globales, como la clínica (MC-01): uno de sede para las entidades `IBranchEntity`, uno de historia para las `IClinicalHistoryEntity` y uno de agenda para las citas. Así ningún controlador puede olvidarlo. | 🔍 |

## 2. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Common/Tenancy/IBranchEntity.cs           ← "esta entidad es de una sede": Guid BranchId
back/src/ClinicApp.Api/Common/Tenancy/IClinicalHistoryEntity.cs  ← "esta entidad es parte de la historia de un paciente": Guid PatientId
back/src/ClinicApp.Api/Modules/ClinicalHistory/OwnPatients.cs    ← "sus pacientes" (D6) como expresión reutilizable (filtro y consultas)
back/src/ClinicApp.Api/Data/Migrations/<fecha>_RolesYAlcance.cs (+ .Designer.cs)
back/tests/ClinicApp.Api.Tests/Integration/BranchScopeTests.cs      ← alcance `sedes` en cada tabla de D4
back/tests/ClinicApp.Api.Tests/Integration/ClinicalHistoryAccessTests.cs ← el médico y las historias de sus pacientes; su agenda
back/tests/ClinicApp.Api.Tests/Integration/InventoryRoleTests.cs    ← Jefe de inventario y recepción sin inventario
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Common/Tenancy/TenantContext.cs` | Lee `scope`, `branches` y `professional_id` del token; dice si la historia se limita a sus pacientes (D6) y si las citas se limitan a las suyas (D7) |
| `Common/Tenancy/TenantQueryFilters.cs` | Filtro de sede (`IBranchEntity`), de historia (`IClinicalHistoryEntity`) y de agenda (`Appointment`) |
| `Common/Tenancy/TenantSaveChangesInterceptor.cs` | Rechaza guardar algo de una sede fuera del alcance |
| `Common/ModuleAuthorization.cs` | Los módulos nuevos en las políticas |
| `Modules/Auth/Roles.cs` | `Inventario` y `Roles.GestionInventario` (`admin,recepcion,inventario`) |
| `Modules/Auth/AccessModules.cs` | Módulos `mi_agenda` e `historias_todas`; los permisos de los roles de sistema (§ 3) |
| `Modules/Auth/AccessRoleEntities.cs`, `AccessRolesController.cs` | Rol de sistema Jefe de inventario; el orden de la lista |
| `Modules/Auth/TokenService.cs`, `AuthDtos.cs` | Claims y `user.scope`, `user.branchIds` (D11) |
| `Modules/Auth/UserDtos.cs`, `UsersController.cs` | El rol base `inventario`; las reglas de quién puede dar cada rol se extienden a él |
| `Modules/Staff/StaffEntities.cs`, `StaffDtos.cs`, `StaffController.cs` | `Scope` en la ficha, con D2 y D3 |
| `Modules/Institution/InstitutionProvisioning.cs` | Siembra el rol Jefe de inventario en las clínicas nuevas |
| `Modules/Appointments/Professional.cs` (`Room`), `AppointmentEntities.cs` | `Room`, `Appointment` y `ScheduleBlock : IBranchEntity` (el bloqueo de un profesional, sin sede, lo ven todos) |
| `Modules/Appointments/AppointmentsController.cs`, `ScheduleBlocksController.cs` | `mi_agenda` en las lecturas; las escrituras siguen pidiendo `citas` |
| `Modules/ClinicalHistory/ClinicalHistoryEntities.cs` | `ClinicalRecord`, `ClinicalEncounter` y `ClinicalAttachment : IClinicalHistoryEntity` (las versiones y las notas se leen por su padre) |
| `Modules/ClinicalHistory/ClinicalRecordsController.cs`, `EncountersController.cs`, `AttachmentsController.cs`, `ClinicalArchiveController.cs` | Lo que hoy pide `historia_clinica` sigue igual; el filtro limita a sus pacientes. Registrar una atención para un paciente que no es suyo: `404`. |
| `Modules/Treatments/TreatmentAssignment.cs` | Índice `(professional_id, start_date)`, para calcular "sus pacientes" (D6) |
| `Modules/Inventory/InventoryEntities.cs`, `InventoryStock.cs` | `StockLot`, `StockMovement`, `PurchaseOrder`, `SterilizationCycle` e `InventoryStock : IBranchEntity` |
| `Modules/Inventory/*Controller.cs` | `[Authorize(Roles = Roles.GestionInventario)]` en lugar de `AdminYRecepcion` (D9) |
| `Modules/Finance/FinancialPayment.cs` | `: IBranchEntity` |
| `Modules/Reports/ReportQueries.cs`, `ReportsController.cs` | El SQL escrito a mano aplica el alcance de sede y, en la agenda del Inicio, D8 |
| `Modules/Notifications/AlertsController.cs` | Las alertas de citas, según D8 y el alcance de sede |
| `Modules/Auth/UserSeeder.cs` | Cuenta de desarrollo `bodega@clinica.com` / `bodega123`: Jefe de inventario con alcance `sedes` en una sede |
| `tests/.../Infrastructure/TestData.cs`, `HttpHelpers.cs` | Cuentas con alcance, y un médico con y sin pacientes |
| `tests/.../Integration/AccessRolesTests.cs`, `UsersTests.cs`, `StaffTests.cs`, `ClinicalHistoryTests.cs`, `ClinicalArchiveTests.cs`, `AppointmentsTests.cs`, `ReportsTests.cs`, `AlertsTests.cs` | El médico ya no tiene `citas` ni la historia de todos; casos nuevos |
| `docs/pruebas.md` | Las pruebas nuevas |

## 3. Módulos y roles de sistema

**Módulos nuevos** del catálogo (`AccessModules.cs`, grupo "Atención clínica"):

| Id | Etiqueta | Qué da |
|---|---|---|
| `mi_agenda` | Mi agenda | Ver sus propias citas, en todas las sedes, sin crearlas ni moverlas (D7) |
| `historias_todas` | Todas las historias clínicas | Con `historia_clinica`, la historia de cualquier paciente de la clínica (D6). Solo, no da nada. |

**Roles de sistema** al sembrarlos:

| Rol | Rol base | Módulos | Cambio respecto de hoy |
|---|---|---|---|
| Administrador | `admin` | Todos | Recibe los dos módulos nuevos |
| Recepción | `recepcion` | `panel`, `pacientes`, `citas`, `tratamientos`, `inventario`, `mensajeria`, `finanzas` | Ninguno |
| Personal médico | `medico` | `panel`, `pacientes`, `mi_agenda`, `historia_clinica`, `tratamientos` | `citas` → `mi_agenda`. Sin `historias_todas`: la historia, solo de sus pacientes. |
| **Jefe de inventario** (nuevo) | `inventario` | `panel`, `inventario` | — |

**Qué pide cada endpoint** (cambios en la tabla de `endpoints-api.md` § Roles y módulos):

| Endpoints | Antes | Ahora |
|---|---|---|
| `GET /appointments`, `GET /appointments/:id` | varios: `citas`, `pacientes`, `historia_clinica`, `mensajeria` | Los mismos más `mi_agenda`, con el filtro de D7 |
| `clinical-history/*` | `historia_clinica` | El mismo, con el filtro de D6 |
| Escrituras de `inventory/*` | `inventario` + rol base `admin` o `recepcion` | `inventario` + rol base `admin`, `recepcion` o `inventario` |

**Citas que ve una sesión con `pacientes` o `historia_clinica` y sin `citas`:** hoy esos módulos también dan `GET /appointments`, porque la ficha del paciente muestra sus citas. Se mantiene: la ficha del paciente muestra todas sus citas. El filtro de D7 solo aplica cuando la sesión **no** tiene `citas` y pide la agenda (`?from&to` sin `patientId`).

## 4. Entidades

### `StaffMember` → tabla `staff_members`

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `Scope` | `string` | `varchar(10)` | `clinica` (por defecto) o `sedes` (`CHECK`). `CHECK (scope = 'clinica' OR role <> 'admin')` (D2). Con `sedes`, al menos una sede asignada (lo valida la API, D3). |
| `Role` | `string` | `varchar(20)` | El `CHECK` suma `inventario` |

### `TreatmentAssignment` → tabla `treatment_assignments`

Índice nuevo `(professional_id, start_date)`. Las citas (`professional_id, start`) y las atenciones (`professional_id`) ya lo tienen.

### Interfaces y filtros

| Interfaz o entidad | Entidades | Filtro |
|---|---|---|
| `IBranchEntity` | `Room`, `Appointment`, `ScheduleBlock` (si tiene sede), `InventoryStock`, `StockLot`, `StockMovement`, `PurchaseOrder`, `SterilizationCycle`, `FinancialPayment` | Con alcance `sedes`: `branch_id` en sus sedes. Con `mi_agenda` sin `citas`, las citas no se filtran por sede (D7). |
| `IClinicalHistoryEntity` | `ClinicalRecord`, `ClinicalEncounter`, `ClinicalAttachment` | Con `historia_clinica` sin `historias_todas`: solo de sus pacientes (D6). Las versiones y las notas se leen por su padre. |
| Agenda | `Appointment` | Con `mi_agenda` sin `citas`, al pedir la agenda: solo las suyas (D7) |

`ClinicalEncounter` tiene sede (MC-02), pero **no** es `IBranchEntity`: la historia nunca se limita por sede (D4).

## 5. Migración `RolesYAlcance`

1. `staff_members.scope` con `clinica` para todas las fichas; el `CHECK` del rol suma `inventario`.
2. En cada clínica:
   - el rol de sistema Personal médico cambia `citas` por `mi_agenda`, sin tocar los demás módulos que la clínica le haya dado;
   - el Administrador recibe `mi_agenda` e `historias_todas`.
3. **Los roles propios** que hoy tienen `historia_clinica` reciben también `historias_todas`, para que nadie pierda lo que hoy ve. Solo el rol de sistema Personal médico queda limitado. La clínica revisa después sus roles propios.
4. En cada clínica, se crea el rol de sistema Jefe de inventario, sin asignárselo a nadie.
5. El índice de `treatment_assignments`.

**`Down`:** vuelve los módulos del médico, quita los dos módulos nuevos, borra el Jefe de inventario si nadie lo tiene y quita `scope`.

## 6. Endpoints

| Endpoint | Cambio |
|---|---|
| `GET /auth/me` y `user` | **Nuevos:** `scope` y `branchIds` |
| `GET /branches/mine` (nuevo) | Las sedes activas de su alcance: todas con `clinica`, las suyas con `sedes`. Para los selectores del front. Cualquier sesión. |
| `GET`, `PUT /staff/:id` | `scope` (D2, D3) |
| `GET /access-roles/modules` | Los dos módulos nuevos |
| `POST`, `PUT /users` | El rol base acepta `inventario` |
| `clinical-history/*` | Con D6, la historia de un paciente que no es suyo responde `404`; la lista de atenciones (`GET /clinical-history/encounters`) trae solo las de sus pacientes |
| Lecturas de citas, inventario, cobros, reportes y alertas | Los filtros de § 4. Un registro fuera del alcance responde `404`. |

## 7. Pruebas

- **Alcance de sede (`BranchScopeTests`), en la sede Norte con alcance `sedes`:**
  - no ve los consultorios, citas, stock, lotes, movimientos, órdenes, ciclos ni cobros de Sur, ni en las listas ni por `id` (`404`);
  - no puede crear nada en Sur (`400` "La sede no existe");
  - sí ve a todos los pacientes y sus historias completas, también las atenciones de Sur (D4);
  - con alcance `clinica`, ve las dos sedes;
  - un admin con `sedes`, `400`; `sedes` sin sedes, `400`.
- **El médico (`ClinicalHistoryAccessTests`):**
  - ve la lista de **todos** los pacientes y la ficha de cualquiera;
  - abre la historia (antecedentes, atenciones, adjuntos y archivo clínico) del paciente con una cita futura con él, del que atendió y del que le hizo un tratamiento;
  - la historia del paciente con solo una cita cancelada con él, o de otro médico, responde `404`, también sus adjuntos por `id`; registrarle una atención, `404`;
  - de su paciente ve la historia completa, también las atenciones de otro médico;
  - en la agenda ve sus citas de las dos sedes y no las de otros médicos; crear, mover o cancelar una cita, `403`;
  - el inventario, `403`;
  - sin profesional vinculado, no abre ninguna historia;
  - con `historias_todas`, abre la de cualquiera;
  - el Administrador abre todas.
- **Inventario (`InventoryRoleTests`):**
  - el Jefe de inventario registra entradas, salidas, órdenes y ciclos;
  - con alcance `sedes` en Norte, no ve ni mueve el stock de Sur;
  - una recepcionista con un rol sin `inventario`, `403`; con el rol Recepción, sigue pudiendo.
- **Token:** un cambio de alcance o de sedes se aplica al renovar.
- **Migración:**
  - las fichas quedan con `clinica`;
  - el rol médico queda con `mi_agenda` y sin `historias_todas`;
  - los roles propios con `historia_clinica` reciben `historias_todas`;
  - el Jefe de inventario queda creado en cada clínica.
- **Regresión:** las pruebas de MC-01 y MC-02 pasan.

## 8. Al terminar

- Commit "roles y alcance (MC-03)", con el plan del front.
- `docs/pruebas.md` con las pruebas nuevas.
- Marcar este plan como implementado, con lo que cambió respecto de lo aprobado.

## 9. Implementación

**Commit:** "roles y alcance (MC-03)". Migración `RolesYAlcance`.

**Cambios respecto de lo aprobado:**
- **"Sus pacientes" (D6):** no hay `OwnPatients.cs`. Un filtro de acción global (`Common/Tenancy/ClinicalHistoryAccessFilter.cs`) carga, solo cuando la sesión tiene `historia_clinica` sin `historias_todas`, los ids de sus pacientes (citas no canceladas, atenciones y tratamientos realizados con su profesional) en `TenantContext.OwnPatientIds`; el filtro global de `IClinicalHistoryEntity` y las guardas de los controladores (`db.HidesHistoryOf(patientId)`) usan esa lista. Sin profesional vinculado, la lista está vacía: ninguna historia.
- **`IBranchEntity` e `IClinicalHistoryEntity`** están en un solo archivo, `Common/Tenancy/IBranchEntity.cs`.
- **Cobros (`FinancialPayment`):** **no** se limitan por sede. Con el filtro, el saldo de un paciente que pagó en otra sede se vería mal. Tienen sede (MC-02) y `?branchId=` sigue filtrando.
- **Guardar fuera del alcance:** no hay interceptor nuevo. `BranchRules.ResolveAsync` responde `400` "La sede no existe" con una sede fuera del alcance, y sin `branchId` usa la principal si está en el alcance, o la primera de sus sedes.
- **La agenda (D7):** no es un filtro global, como decía § 3: `GET /appointments` sin `patientId` trae solo las suyas; por `patientId` (la ficha) y por `id`, todas. Las alertas de hoy y el Inicio (`ReportQueries.OwnProfessional`) cuentan solo las suyas (D8). Los bloqueos (`GET /schedule-blocks`) y las ausencias aceptan `mi_agenda`.
- **El inventario del médico:** `GET /inventory/items` y `GET /inventory/items/{id}` piden solo `inventario` (antes aceptaban `historia_clinica`). Los formularios clínicos y de tratamientos usan `/inventory/items/options`, que no cambió.
- **El rol de sistema de una cuenta nueva:** `BuiltinRoleIdAsync` daba el de Recepción a todo rol base que no fuera admin ni médico; ahora cada rol base recibe el suyo (también `inventario`).
- **El stock con alcance `sedes`:** el total del insumo (`stock`) es la suma de sus sedes; `branches` trae solo esas.
- **`GET /branches/mine`:** está en `InstitutionController`.
- **Los módulos del médico** se guardan en el orden del catálogo: `panel`, `pacientes`, `historia_clinica`, `mi_agenda`, `tratamientos`.

**Migración:** `scope` (`clinica` por defecto), sus tres checks y el índice `(professional_id, start_date)`. Datos: el rol médico cambia `citas` por `mi_agenda`; el administrador recibe `mi_agenda` e `historias_todas`; los roles propios con `historia_clinica` reciben `historias_todas`; cada clínica recibe "Jefe de inventario". `Down` no se aplica si alguien tiene ese rol. Se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después): subir, bajar y volver a subir, con un rol propio "Asistente" que recibió `historias_todas` y lo perdió al bajar.

**Front (en este commit):**
- `mi_agenda` e `historias_todas` en el catálogo de secciones (`api-modules.ts`, `nav-config.ts`, grupo "Atención clínica" en `role-module-groups.ts`): se pueden dar y quitar en Roles.
- "Mi agenda" abre la pantalla de Citas (`opensSection`, en el menú y en `ProtectedRoute`), **de solo lectura** (`appointments/lib/agenda-access.ts`): título "Mi agenda", sin "Nueva cita" ni "Bloquear horario", sin seleccionar horas y sin cambiar el estado ni reprogramar en el detalle.
- El rol `inventario` ("Jefe de inventario") en los tipos.

**Pruebas:** back 595 (`BranchScopeTests`, `ClinicalHistoryAccessTests` e `InventoryRoleTests` nuevas; `ClinicKit.StaffAccountAsync` y `MakeMedicoPatientAsync`; ajustadas las de la historia, el archivo clínico, el registro de la atención, las citas, las alertas, los roles y la clínica B). Front: `tsc` y lint sin cambios; unitarias 82 (`agenda-access.test.mjs` nueva); E2E 45 de 49, con las 4 fallas conocidas de antes (`administration.spec.ts` y el nombre de la clínica en el login). `clinical.spec.ts` hace suyo al paciente del archivo clínico (`makeDoctorPatient` en `tests/helpers/api.ts`).
