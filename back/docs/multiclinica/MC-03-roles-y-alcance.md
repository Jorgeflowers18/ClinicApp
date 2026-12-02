# MC-03: roles y alcance

- **Responsable:** Jorge Flores
- **Estado:** 📝 propuesta, pendiente de aprobación (2026-12-01). **No se implementa hasta que lo indiques.**
- **Depende de:** [MC-01](./MC-01-clinicas-y-aislamiento.md). El filtro de sede necesita también [MC-02](./MC-02-sedes-en-los-datos.md). Diseño general en [MC-00](./MC-00-indice.md) § 2.2 y § 2.3.
- **Front:**
  - el alcance y las sedes en la ficha del personal;
  - la lista "Mis pacientes" y la agenda de solo lectura del médico;
  - el menú con los módulos nuevos;
  - el rol Jefe de inventario.

  Su plan se escribe al retomar este.

## Objetivo

Que dentro de una clínica cada persona vea lo que le corresponde:
- **El alcance:** toda la clínica o solo sus sedes asignadas.
- **El médico:**
  - solo sus pacientes y sus historias;
  - sus citas, sin poder agendar;
  - nada del inventario.
- **El Jefe de inventario:** un rol nuevo que maneja la bodega.
- **Recepción:** conserva el inventario, y el administrador puede quitárselo (ya se puede hoy; MC-00 § 2.2).

## 1. Decisiones

| # | Decisión | Propuesta | Estado |
|---|---|---|---|
| D1 | Dónde va el alcance | En la ficha: `staff_members.scope`, `clinica` o `sedes`. Las sedes son las que ya tiene asignadas (`staff_branch_assignments`). | ✅ (MC-00 C7) |
| D2 | El administrador | Siempre `clinica`: una ficha con rol base `admin` no puede tener `sedes` (`400`). | ✅ (MC-00 C7) |
| D3 | Alcance `sedes` sin sedes | No se puede guardar: `400` "Asigna al menos una sede". | 🔍 |
| D4 | Qué limita el alcance | Solo lo que es de una sede: consultorios, citas, bloqueos, stock, lotes, movimientos, órdenes de compra, esterilización y cobros. **Nunca** los pacientes, su historia, sus atenciones ni sus tratamientos realizados. | ✅ (MC-00 § 2.2) |
| D5 | Los pacientes del médico | Los que tienen con su profesional una cita no cancelada (también futura), una atención o un tratamiento realizado (MC-00 § 2.3). De ellos ve la historia completa. | ✅ (MC-00 C9, P1) |
| D6 | Quién ve solo "sus" pacientes | Toda sesión **sin** ninguno de los módulos que necesitan a todos los pacientes: `pacientes`, `citas`, `finanzas` o `mensajeria`. Así el rol de sistema Personal médico queda limitado, y un rol propio que combine médico con recepción ve a todos. Una sesión limitada sin profesional vinculado no ve ningún paciente. | 🔍 |
| D7 | Quién ve solo "sus" citas | Toda sesión con `mi_agenda` y sin `citas`: sus citas en **todas** las sedes, sin alcance de sede, sin crear, mover ni cancelar (`403`). La cita se completa sola al registrar la atención, como hoy. | ✅ (MC-00 C9) |
| D8 | El Inicio, las alertas y los reportes de una sesión limitada | El resumen y la agenda del Inicio cuentan solo sus citas y sus pacientes; las alertas de "citas de hoy" y "cumpleaños", también. | 🔍 |
| D9 | El rol Jefe de inventario | Rol de sistema `builtin = 'inventario'` con `panel` e `inventario`, y **rol base** `inventario`. Las escrituras del inventario aceptan los roles base `admin`, `recepcion` e `inventario`. | ✅ (MC-00 C8) |
| D10 | El encargado de una bodega (MC-00 P3) | El mismo rol Jefe de inventario con alcance `sedes`. Si la clínica quiere otro nombre, crea un rol propio con `inventario`. | 🔍 Pendiente de P3 |
| D11 | Cómo viajan | En el token: `scope`, `branches` (los ids con alcance `sedes`) y `professional_id`. Un cambio se aplica en la siguiente renovación (15 minutos como máximo), igual que hoy con los módulos. | 🔍 |
| D12 | Cómo se aplican | Con filtros globales, como la clínica (MC-01): uno de sede para las entidades `IBranchEntity` y uno de "mis pacientes" para los pacientes y lo que cuelga de ellos. Así ningún controlador puede olvidarlo. | 🔍 |

## 2. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Common/Tenancy/IBranchEntity.cs        ← "esta entidad es de una sede": Guid BranchId
back/src/ClinicApp.Api/Common/Tenancy/IPatientEntity.cs       ← "esta entidad es de un paciente": Guid PatientId
back/src/ClinicApp.Api/Modules/Patients/OwnPatients.cs        ← la regla de D5 como expresión reutilizable (filtro y consultas)
back/src/ClinicApp.Api/Data/Migrations/<fecha>_RolesYAlcance.cs (+ .Designer.cs)
back/tests/ClinicApp.Api.Tests/Integration/BranchScopeTests.cs   ← alcance `sedes` en cada tabla de D4
back/tests/ClinicApp.Api.Tests/Integration/OwnPatientsTests.cs   ← el médico con sus pacientes, sus historias y su agenda
back/tests/ClinicApp.Api.Tests/Integration/InventoryRoleTests.cs ← Jefe de inventario y recepción sin inventario
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Common/Tenancy/TenantContext.cs` | Lee `scope`, `branches` y `professional_id` del token; dice si la sesión está limitada a sus pacientes (D6) o a sus citas (D7) |
| `Common/Tenancy/TenantQueryFilters.cs` | Filtro de sede (`IBranchEntity`) y filtro de "mis pacientes" (`IPatientEntity` y `Patient`) |
| `Common/Tenancy/TenantSaveChangesInterceptor.cs` | Rechaza guardar algo de una sede fuera del alcance |
| `Common/ModuleAuthorization.cs` | Los módulos nuevos en las políticas |
| `Modules/Auth/Roles.cs` | `Inventario` y `Roles.GestionInventario` (`admin,recepcion,inventario`) |
| `Modules/Auth/AccessModules.cs` | Módulos `mi_agenda` y `mis_pacientes`; los permisos de los roles de sistema (§ 3) |
| `Modules/Auth/AccessRoleEntities.cs`, `AccessRolesController.cs` | Rol de sistema Jefe de inventario; el orden de la lista |
| `Modules/Auth/TokenService.cs`, `AuthDtos.cs` | Claims y `user.scope`, `user.branchIds` (D11) |
| `Modules/Auth/UserDtos.cs`, `UsersController.cs` | El rol base `inventario`; las reglas de quién puede dar cada rol se extienden a él |
| `Modules/Staff/StaffEntities.cs`, `StaffDtos.cs`, `StaffController.cs` | `Scope` en la ficha, con D2 y D3 |
| `Modules/Institution/InstitutionProvisioning.cs` | Siembra el rol Jefe de inventario en las clínicas nuevas |
| `Modules/Appointments/Professional.cs` (`Room`), `AppointmentEntities.cs` | `Room`, `Appointment` y `ScheduleBlock : IBranchEntity` (el bloqueo de un profesional, sin sede, lo ven todos) |
| `Modules/Appointments/AppointmentsController.cs`, `ScheduleBlocksController.cs` | `mi_agenda` en las lecturas; las escrituras siguen pidiendo `citas` |
| `Modules/Patients/Patient.cs`, `PatientsController.cs` | `mis_pacientes` en las lecturas; filtro de D5 |
| `Modules/ClinicalHistory/ClinicalHistoryEntities.cs` | `ClinicalRecord`, `ClinicalEncounter` y `ClinicalAttachment : IPatientEntity` |
| `Modules/ClinicalHistory/*Controller.cs` | Lo que hoy pide `historia_clinica` sigue igual; el filtro limita a sus pacientes |
| `Modules/Treatments/TreatmentAssignment.cs` | `: IPatientEntity`; índice `(professional_id, start_date)` para D5 |
| `Modules/Treatments/TreatmentAssignmentsController.cs` | `mis_pacientes` en la lectura |
| `Modules/Inventory/InventoryEntities.cs`, `InventoryStock.cs` | `StockLot`, `StockMovement`, `PurchaseOrder`, `SterilizationCycle` e `InventoryStock : IBranchEntity` |
| `Modules/Inventory/*Controller.cs` | `[Authorize(Roles = Roles.GestionInventario)]` en lugar de `AdminYRecepcion` (D9) |
| `Modules/Finance/FinancialPayment.cs` | `: IBranchEntity` |
| `Modules/Reports/ReportQueries.cs`, `ReportsController.cs` | El SQL escrito a mano aplica el alcance y la sesión limitada (D8) |
| `Modules/Notifications/AlertsController.cs` | Alertas de una sesión limitada (D8) y del alcance de sede |
| `Modules/Auth/UserSeeder.cs` | Cuenta de desarrollo `bodega@clinica.com` / `bodega123`: Jefe de inventario con alcance `sedes` en una sede |
| `tests/.../Infrastructure/TestData.cs`, `HttpHelpers.cs` | Cuentas con alcance y médico con pacientes |
| `tests/.../Integration/AccessRolesTests.cs`, `UsersTests.cs`, `StaffTests.cs`, `PatientsTests.cs`, `ClinicalHistoryTests.cs`, `AppointmentsTests.cs`, `ReportsTests.cs`, `AlertsTests.cs` | El médico ya no tiene `pacientes` ni `citas`; casos nuevos |
| `docs/pruebas.md` | Las pruebas nuevas |

## 3. Módulos y roles de sistema

**Módulos nuevos** del catálogo (`AccessModules.cs`, grupo "Atención clínica"):

| Id | Etiqueta | Qué da |
|---|---|---|
| `mi_agenda` | Mi agenda | Ver sus propias citas, en todas las sedes, sin crearlas ni moverlas (D7) |
| `mis_pacientes` | Mis pacientes | Ver la lista de sus pacientes y su ficha (D5, D6) |

**Roles de sistema** al sembrarlos:

| Rol | Rol base | Módulos | Cambio respecto de hoy |
|---|---|---|---|
| Administrador | `admin` | Todos | Recibe los dos módulos nuevos |
| Recepción | `recepcion` | `panel`, `pacientes`, `citas`, `tratamientos`, `inventario`, `mensajeria`, `finanzas` | Ninguno |
| Personal médico | `medico` | `panel`, `mis_pacientes`, `mi_agenda`, `historia_clinica`, `tratamientos` | `pacientes` → `mis_pacientes`, `citas` → `mi_agenda` |
| **Jefe de inventario** (nuevo) | `inventario` | `panel`, `inventario` | — |

**Qué pide cada endpoint** (cambios en la tabla de `endpoints-api.md` § Roles y módulos):

| Endpoints | Antes | Ahora |
|---|---|---|
| `GET /patients`, `GET /patients/:id` | varios: `pacientes`, `citas`, `historia_clinica`, `tratamientos`, `finanzas`, `mensajeria` | Los mismos más `mis_pacientes`, con el filtro de D6 |
| `GET /appointments`, `GET /appointments/:id` | varios: `citas`, `pacientes`, `historia_clinica`, `mensajeria` | Los mismos más `mi_agenda`, con el filtro de D7 |
| `GET /treatment-assignments` | varios: `tratamientos`, `historia_clinica`, `finanzas`, `pacientes` | Los mismos más `mis_pacientes` |
| Escrituras de `inventory/*` | `inventario` + rol base `admin` o `recepcion` | `inventario` + rol base `admin`, `recepcion` o `inventario` |

## 4. Entidades

### `StaffMember` → tabla `staff_members`

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `Scope` | `string` | `varchar(10)` | `clinica` (por defecto) o `sedes` (`CHECK`). `CHECK (scope = 'clinica' OR role <> 'admin')` (D2). Con `sedes`, al menos una sede asignada (lo valida la API, D3). |
| `Role` | `string` | `varchar(20)` | El `CHECK` suma `inventario` |

### `TreatmentAssignment` → tabla `treatment_assignments`

Índice nuevo `(professional_id, start_date)`. Las citas (`professional_id, start`) y las atenciones (`professional_id`) ya lo tienen.

### Interfaces

| Interfaz | Entidades | Filtro |
|---|---|---|
| `IBranchEntity` | `Room`, `Appointment`, `ScheduleBlock` (si tiene sede), `InventoryStock`, `StockLot`, `StockMovement`, `PurchaseOrder`, `SterilizationCycle`, `FinancialPayment` | Con alcance `sedes`: `branch_id` en sus sedes. Con `mi_agenda` sin `citas`, las citas no se filtran por sede (D7). |
| `IPatientEntity` | `ClinicalRecord`, `ClinicalEncounter`, `ClinicalAttachment`, `TreatmentAssignment`, `Appointment` | Sesión limitada (D6): solo de sus pacientes (D5). En las citas, además, solo las suyas (D7). |

`ClinicalEncounter` y `TreatmentAssignment` tienen sede (MC-02), pero **no** son `IBranchEntity`: la historia nunca se limita por sede (D4).

## 5. Migración `RolesYAlcance`

1. `staff_members.scope` con `clinica` para todas las fichas; el `CHECK` del rol suma `inventario`.
2. En cada clínica, el rol de sistema Personal médico cambia `pacientes` por `mis_pacientes` y `citas` por `mi_agenda`, sin tocar los demás módulos que la clínica le haya dado. El Administrador recibe los dos módulos nuevos.
3. En cada clínica, se crea el rol de sistema Jefe de inventario, sin asignárselo a nadie.
4. El índice de `treatment_assignments`.

**`Down`:** vuelve los módulos del médico, borra el Jefe de inventario si nadie lo tiene y quita `scope`.

## 6. Endpoints

| Endpoint | Cambio |
|---|---|
| `GET /auth/me` y `user` | **Nuevos:** `scope` y `branchIds` |
| `GET /branches/mine` (nuevo) | Las sedes activas de su alcance: todas con `clinica`, las suyas con `sedes`. Para los selectores del front. Cualquier sesión. |
| `GET`, `PUT /staff/:id` | `scope` (D2, D3) |
| `GET /access-roles/modules` | Los dos módulos nuevos |
| `POST`, `PUT /users` | El rol base acepta `inventario` |
| Lecturas de pacientes, citas, historia, tratamientos realizados, inventario, cobros, reportes y alertas | Los filtros de § 4. Un registro fuera del alcance o que no es "suyo" responde `404`. |

## 7. Pruebas

- **Alcance de sede (`BranchScopeTests`), en la sede Norte con alcance `sedes`:**
  - no ve los consultorios, citas, stock, lotes, movimientos, órdenes, ciclos ni cobros de Sur, ni en las listas ni por `id` (`404`);
  - no puede crear nada en Sur (`400` "La sede no existe");
  - sí ve a todos los pacientes y sus historias completas, también las atenciones de Sur (D4);
  - con alcance `clinica`, ve las dos sedes;
  - un admin con `sedes`, `400`; `sedes` sin sedes, `400`.
- **El médico (`OwnPatientsTests`):**
  - ve al paciente con una cita futura con él, al que atendió y al que le hizo un tratamiento;
  - no ve al paciente con solo una cita cancelada con él, ni al de otro médico (`404`, también su historia y sus adjuntos);
  - de su paciente ve la historia completa, también las atenciones de otro médico;
  - ve sus citas de las dos sedes y no las de otros médicos;
  - crear, mover o cancelar una cita, `403`; el inventario, `403`;
  - su Inicio y sus alertas cuentan solo sus citas y sus pacientes;
  - sin profesional vinculado, no ve ningún paciente;
  - un rol propio con `mis_pacientes` y `citas` ve a todos (D6).
- **Inventario (`InventoryRoleTests`):**
  - el Jefe de inventario registra entradas, salidas, órdenes y ciclos;
  - con alcance `sedes` en Norte, no ve ni mueve el stock de Sur;
  - una recepcionista con un rol sin `inventario`, `403`; con el rol Recepción, sigue pudiendo.
- **Token:** un cambio de alcance o de sedes se aplica al renovar.
- **Migración:** las fichas quedan con `clinica`; el rol médico, con los módulos nuevos; el Jefe de inventario, creado en cada clínica.
- **Regresión:** las pruebas de MC-01 y MC-02 pasan.

## 8. Al terminar

- Commit "roles y alcance (MC-03)", con el plan del front.
- `docs/pruebas.md` con las pruebas nuevas.
- Marcar este plan como implementado, con lo que cambió respecto de lo aprobado.
