# MC-01: clínicas y aislamiento

- **Responsable:** Jorge Flores
- **Estado:** ✅ aprobado e implementado el 2026-12-01 (back y front), con los cambios de § 9.
- **Depende de:** nada. Es el primero de la multi-clínica ([MC-00](./MC-00-indice.md)).
- **Front:** plan 13 (elegir y cambiar de clínica), implementado en el mismo commit y borrado; lo vigente está en `documentacion/arquitectura-frontend.md` § Varias clínicas.

## Objetivo

Que la base guarde varias clínicas y que **ninguna vea los datos de otra**:
- cada tabla de datos de una clínica lleva `institution_id`;
- al entrar, la persona elige la clínica, que viaja en el token;
- la API filtra y asigna la clínica sola, sin que cada controlador tenga que acordarse.

**Fuera de este plan:**
- la sede en los datos (consultorios, stock, citas…): MC-02;
- el alcance por sede, los módulos del médico y el Jefe de inventario: MC-03;
- la configuración de WhatsApp y correo por clínica: MC-04. Hasta entonces, el servidor sigue con una sola configuración de mensajería (D10).

Con una sola clínica, la app se ve y funciona **igual que hoy**: nadie elige nada al entrar.

## 1. Decisiones

| # | Decisión | Propuesta | Estado |
|---|---|---|---|
| D1 | El vínculo persona–clínica | La ficha del personal (`staff_members`) pasa a ser "la persona en una clínica" (MC-00 C5). Se lleva el rol base, el profesional, los roles de acceso y el estado de esa clínica. `users` queda con lo de la persona. | 🔍 |
| D2 | Lo que el admin de una clínica puede hacer con la cuenta de una persona que **también trabaja en otra clínica** | Solo lo de su clínica: su rol, sus roles de acceso, su profesional, sus sedes y darla de baja **en su clínica**. **No** cambia el correo ni el usuario, no genera el enlace de contraseña y no bloquea la cuenta: eso afectaría a las otras clínicas. Responde `409`: "Esta persona también trabaja en otra clínica: solo ella puede cambiar sus datos de acceso." Con una persona que solo trabaja en su clínica, todo sigue igual que hoy. | ✅ Aprobada (2026-12-01) |
| D3 | El login antes de elegir clínica (`GET /institution/public`) | Con **una sola clínica activa** en el sistema, devuelve su nombre y su logo, igual que hoy. Con varias, devuelve `null` y el login muestra solo la marca VALO: antes de entrar no se sabe a qué clínica va. | ✅ Aprobada (2026-12-01) |
| D4 | Las solicitudes de acceso (MC-00 P7) | El formulario pide el **código de la clínica** (`slug`). Con un código que no existe, la solicitud igual responde `204`, para no revelar qué clínicas usan la app, pero no se guarda. Con una sola clínica activa, el código es opcional y la solicitud va a esa clínica. | ✅ Aprobada (2026-12-01) |
| D5 | La zona horaria | `ClinicClock` deja de ser único para el servidor: es por petición y usa la zona de la clínica de la sesión, guardada en memoria 5 minutos. Las tareas en segundo plano piden el reloj de cada clínica (`ClinicClock.For(zona)`). `Clinic:TimeZone` pasa a `Clinic:DefaultTimeZone`, que solo se usa al crear una clínica sin zona. | 🔍 |
| D6 | Los catálogos de una clínica nueva | `InstitutionProvisioning` crea la clínica con todo lo que hoy siembran las migraciones: su sede principal, los 3 roles de sistema, los tipos de profesional y las especialidades, y las plantillas de mensajes con sus variables. Lo mismo hace la migración con la clínica existente, que ya los tiene. | 🔍 |
| D7 | El N.° de historia por clínica | La secuencia global `patient_record_number_seq` se reemplaza por un contador en la clínica (`institutions.next_record_number`), que se toma con `UPDATE … RETURNING` dentro de la transacción del alta. Único por `(institution_id, record_number)`. Los pacientes existentes **conservan** su número. | ✅ Aprobada (2026-12-01) |
| D8 | El pase de selección | Un JWT de 5 minutos, con otra audiencia (`clinicapp-select`) y solo el id de la persona: la API no lo acepta como token de acceso. No se guarda en la base. | 🔍 |
| D9 | La sesión es de una clínica | `refresh_tokens.institution_id`. Renovar mantiene la clínica. Cambiar de clínica revoca la sesión actual y abre otra con la clínica nueva. | 🔍 |
| D10 | La mensajería hasta MC-04 | Sus tablas reciben `institution_id` en este plan (el historial y las plantillas ya son por clínica), pero los canales siguen siendo los del `.env` del servidor. El despachador y el webhook trabajan clínica por clínica. **Una segunda clínica no debe activar la mensajería hasta MC-04:** saldría con el número y el remitente de la primera. | 🔍 |
| D11 | Los tokens emitidos antes de este plan | No traen `institution_id`: la API responde `401` y el frontend renueva la sesión. La renovación funciona, porque la migración pone la clínica existente en todos los `refresh_tokens`. Nadie tiene que volver a escribir la contraseña. | 🔍 |
| D12 | Los adjuntos existentes | Los archivos nuevos se guardan en `{institutionId}/{patientId}/{id}.{ext}`. Los existentes **no se mueven**: `storage_path` guarda la ruta relativa de cada uno, así que siguen funcionando. | 🔍 |

## 2. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Common/Tenancy/
├── ITenantEntity.cs               ← "esta entidad es de una clínica": Guid InstitutionId
├── TenantContext.cs               ← la clínica de la petición (claim institution_id), o la que fija una tarea en segundo plano
├── TenantQueryFilters.cs          ← aplica HasQueryFilter a toda entidad ITenantEntity (con reflexión, en OnModelCreating)
└── TenantSaveChangesInterceptor.cs ← al guardar: asigna la clínica a lo nuevo y rechaza otra clínica
back/src/ClinicApp.Api/Modules/Institution/InstitutionProvisioning.cs  ← crea una clínica con sus catálogos (D6)
back/src/ClinicApp.Api/Modules/Auth/SessionInstitutions.cs              ← las clínicas activas de una persona y la validación de la elección
back/src/ClinicApp.Api/Data/Migrations/<fecha>_MultiClinica.cs (+ .Designer.cs)
back/tests/ClinicApp.Api.Tests/Infrastructure/ClinicKit.cs              ← crear la segunda clínica, sus cuentas y entrar a una u otra
back/tests/ClinicApp.Api.Tests/Integration/TenancyTests.cs              ← aislamiento entre clínicas, módulo por módulo
back/tests/ClinicApp.Api.Tests/Integration/InstitutionSelectionTests.cs ← login con varias clínicas, pase, cambio de clínica
back/tests/ClinicApp.Api.Tests/Unit/TenantCoverageTests.cs              ← toda tabla con institution_id es ITenantEntity y tiene filtro
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Data/AppDbContext.cs` | Recibe `TenantContext`. Aplica `TenantQueryFilters`. `UserAccessRoles` → `StaffMemberAccessRoles`. Quita la secuencia `patient_record_number_seq` (D7). |
| `Program.cs` | Registra `TenantContext` (scoped), `TenantSaveChangesInterceptor`, `InstitutionProvisioning` y `ClinicClock` como scoped (D5). El seeder de la clínica corre antes que el de usuarios. |
| `Common/ClinicClock.cs` | Por petición, con la zona de la clínica de la sesión (en memoria 5 minutos). `ClinicClock.For(zona)` para las tareas en segundo plano. `Clinic:DefaultTimeZone`. |
| `Common/RateLimits.cs` | `POST /auth/select-institution` con el límite del login |
| `Modules/Auth/AuthEntities.cs` | `User` pierde `Role` y `ProfessionalId`. `RefreshToken.InstitutionId`. `AccessRequest.InstitutionId` (D4). |
| `Modules/Auth/AuthConfiguration.cs` | Quita `ck_users_role` y el índice único de `users.professional_id`. FK e índices nuevos de `refresh_tokens` y `access_requests`. El índice de solicitud abierta por correo pasa a ser por clínica. |
| `Modules/Auth/AccessRoleEntities.cs` | `AccessRole : ITenantEntity`. `UserAccessRole` → `StaffMemberAccessRole`. Índices únicos por clínica: `(institution_id, normalized_name)` y `(institution_id, builtin)`. Los ids fijos de los roles de sistema quedan solo para la clínica existente. |
| `Modules/Auth/AccessRoleRules.cs` | Los módulos salen de la ficha (`ModulesForMemberAsync`). El candado `access-control` es por clínica. "Siempre queda un administrador" se revisa dentro de la clínica. |
| `Modules/Auth/AccessRolesController.cs` | Lee los roles de sistema por `builtin`, no por id fijo |
| `Modules/Auth/AuthController.cs` | Login con una o varias clínicas; `POST /auth/select-institution`; refresh con la clínica de la sesión; `/auth/me` con `institution` e `institutions`; `PUT /auth/me/identity` cambia la ficha de la clínica actual; solicitud de acceso con código (D4) |
| `Modules/Auth/AuthDtos.cs` | `LoginResponse` con la variante "elige clínica"; `AuthUserDto` con `institution` e `institutions`; `SelectInstitutionRequest`; `InstitutionChoiceDto` |
| `Modules/Auth/AuthOptions.cs` | `SelectionTokenMinutes` (5) y la audiencia del pase |
| `Modules/Auth/TokenService.cs` | Claim `institution_id`; el rol base y los módulos salen de la ficha; crea y valida el pase (D8) |
| `Modules/Auth/AccessRequestDtos.cs`, `AccessRequestsController.cs` | La solicitud es de una clínica (D4) |
| `Modules/Auth/UserDtos.cs`, `UsersController.cs` | Las cuentas de la clínica son las que tienen ficha en ella. Crear con un correo que ya existe crea solo la ficha. Rol, profesional y roles de acceso se guardan en la ficha. Reglas de D2. |
| `Modules/Auth/UserSeeder.cs` | Las cuentas de desarrollo y el administrador inicial (`Seed__AdminEmail`) con su ficha en la clínica (§ 5) |
| `Modules/Staff/StaffEntities.cs` | `StaffMember : ITenantEntity`, con `Role`, `Status` y `LastSelectedAt`. Índices por clínica (§ 3). |
| `Modules/Staff/StaffPeople.cs` | El vínculo con el profesional queda en la ficha (`users.professional_id` ya no existe) |
| `Modules/Staff/StaffController.cs`, `StaffDtos.cs` | El estado en la clínica (`active` / `inactive`); la cédula repetida se busca solo en la clínica |
| `Modules/Staff/CatalogEntities.cs` | `ProfessionalType` y `Specialty : ITenantEntity`. Nombre único por clínica. |
| `Modules/Staff/AbsenceEntities.cs` | `ProfessionalAbsence : ITenantEntity` |
| `Modules/Staff/ProfessionalSpecialtyRules.cs` | El SQL escrito a mano agrega la clínica |
| `Modules/Institution/InstitutionEntities.cs` | `InstitutionProfile` suma `Slug`, `TimeZone`, `Active`, `NextRecordNumber` y `CreatedAt`. `SingleId` → `DemoId`. `InstitutionBranch : ITenantEntity`. |
| `Modules/Institution/InstitutionController.cs`, `InstitutionDtos.cs` | El perfil es el de la clínica de la sesión, con su zona horaria (se valida que exista). `GET /institution/public` según D3. |
| `Modules/Institution/InstitutionSeeder.cs` | Crea las clínicas con `InstitutionProvisioning` (§ 5) |
| `Modules/Appointments/Professional.cs`, `AppointmentEntities.cs`, `CatalogConfiguration.cs`, `AppointmentConfiguration.cs` | `Professional`, `Room`, `Appointment` y `ScheduleBlock : ITenantEntity`. El nombre del consultorio es único por clínica (MC-02 lo pasa a sede). |
| `Modules/Appointments/AppointmentsController.cs` | El `FOR UPDATE` agrega la clínica |
| `Modules/Appointments/ProfessionalQueries.cs`, `ProfessionalsController.cs` | La cuenta de un profesional sale de la ficha |
| `Modules/Appointments/CatalogSeeder.cs` | Profesionales y consultorios de desarrollo en cada clínica de prueba |
| `Modules/Patients/Patient.cs`, `PatientConfiguration.cs`, `PatientsController.cs` | `Patient : ITenantEntity`. N.° de historia por clínica (D7). El candado por cédula agrega la clínica. |
| `Modules/Treatments/Treatment.cs`, `TreatmentAssignment.cs`, `TreatmentConfiguration.cs`, `TreatmentsController.cs` | `Treatment` y `TreatmentAssignment : ITenantEntity`. El SQL escrito a mano agrega la clínica. |
| `Modules/Inventory/InventoryEntities.cs`, `InventoryConfiguration.cs` | `InventoryItem`, `StockLot`, `StockMovement`, `Supplier`, `PurchaseOrder` y `SterilizationCycle : ITenantEntity`, con sus índices |
| `Modules/Inventory/StockService.cs`, `PurchaseOrdersController.cs` | Los `FOR UPDATE` agregan la clínica |
| `Modules/ClinicalHistory/ClinicalHistoryEntities.cs`, `ClinicalHistoryConfiguration.cs` | `ClinicalRecord`, `ClinicalEncounter`, `ClinicalAttachment`, `ArchiveCategory` y `ArchiveTag : ITenantEntity` |
| `Modules/ClinicalHistory/AttachmentStorage.cs` | Ruta nueva con la clínica (D12) |
| `Modules/ClinicalHistory/AttachmentCleanupService.cs` | Recorre las clínicas con `IgnoreQueryFilters()`, con el reloj de cada una |
| `Modules/ClinicalHistory/ClinicalArchiveController.cs` | El candado `archive-catalog` es por clínica |
| `Modules/Finance/FinancialPayment.cs` | `FinancialPayment : ITenantEntity` |
| `Modules/Messaging/MessagingEntities.cs`, `MessageTemplates.cs` | `OutboundMessage` y `MessageTemplate : ITenantEntity`. Plantilla única por `(institution_id, type, channel)`. Las semillas (`HasData`) llevan la clínica existente. |
| `Modules/Messaging/MessageDispatcher.cs` | Toma los mensajes de todas las clínicas (`IgnoreQueryFilters()`) y procesa cada uno con su clínica y su reloj. Los recordatorios y la sincronización de plantillas, clínica por clínica. |
| `Modules/Messaging/WhatsAppWebhook.cs`, `WhatsAppTemplateSync.cs` | El webhook busca el mensaje por `wamid` sin filtro y trabaja con su clínica |
| `Modules/Reports/ReportQueries.cs` | Las 3 consultas SQL escritas a mano agregan `institution_id` |
| `appsettings.json` | `Clinic:TimeZone` → `Clinic:DefaultTimeZone` |
| `ClinicApp.Api.http` | Login con varias clínicas y `select-institution` |
| `back/README.md`, `docker-compose.yml`, `.env.example` | `SEED_INSTITUTION_NAME`, `SEED_INSTITUTION_SLUG`, `SEED_INSTITUTION_TIME_ZONE` |
| `documentacion/proceso-despliegue-prod.md`, `proceso-despliegue-back.md` | Las variables nuevas de la semilla |
| `tests/.../Infrastructure/ApiFactory.cs`, `TestData.cs`, `HttpHelpers.cs` | La clínica de prueba, y el login que elige la clínica cuando hace falta |
| `tests/.../Integration/SessionTests.cs`, `UsersTests.cs`, `StaffTests.cs`, `AccessRolesTests.cs`, `AccessRequestsTests.cs`, `InstitutionTests.cs`, `PatientsTests.cs` | Adaptadas al rol en la ficha, al N.° de historia por clínica y a D2–D4 |
| `docs/pruebas.md` | Las pruebas nuevas |

Los controladores de los demás módulos **no cambian**: el filtro y la asignación son automáticos.

## 3. Entidades

### `InstitutionProfile` → tabla `institutions` (columnas nuevas)

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `Slug` | `string` | `varchar(60)` | Único. Minúsculas, números y guiones (`^[a-z0-9]+(-[a-z0-9]+)*$`, `CHECK`). Es el código de la clínica (D4). La existente recibe `demo`. |
| `TimeZone` | `string` | `varchar(60)` | Nombre IANA. La API lo valida al guardar (`400` "Zona horaria no válida"). La existente recibe el `Clinic:TimeZone` de hoy. |
| `Active` | `bool` | `boolean` | Por defecto `true`. Con `false`, nadie entra a esa clínica (MC-00 C13). |
| `NextRecordNumber` | `int` | `integer` | Próximo N.° de historia (D7). La existente recibe el máximo actual + 1. `CHECK (next_record_number >= 1)`. |
| `CreatedAt` | `DateTime` | `timestamptz` | |

`SingleId` pasa a llamarse `DemoId`: sigue siendo el id de la clínica existente, que usan las semillas y las pruebas.

### `StaffMember` → tabla `staff_members` (la ficha en una clínica)

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `InstitutionId` | `Guid` | `uuid` FK → `institutions` (restrict) | La asigna la API |
| `Role` | `string` | `varchar(20)` | **Rol base en esta clínica**: `admin`, `recepcion` o `medico` (`CHECK`). Viene de `users.role`. Solo las fichas con cuenta lo usan; las de un profesional sin cuenta tienen `medico`. |
| `Status` | `string` | `varchar(10)` | `active` o `inactive` (`CHECK`). Dar de baja a alguien **en esta clínica** (D2). |
| `LastSelectedAt` | `DateTime?` | `timestamptz` null | Última vez que entró a esta clínica: ordena la lista para elegir |

Cambian los índices:
- `(institution_id, user_id)` único cuando `user_id` no es `null`: una ficha por persona y clínica (antes, `user_id` único).
- `professional_id` sigue único: un profesional es de una sola clínica.
- `ix_staff_members_document`: `(institution_id, document_type, document_number)` único cuando el número no está vacío. La misma cédula puede estar en dos clínicas.

### `StaffMemberAccessRole` → tabla `staff_member_access_roles` (reemplaza `user_access_roles`)

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `StaffMemberId` | `Guid` | `uuid` FK → `staff_members` (cascade) | PK compuesta `(staff_member_id, access_role_id)` |
| `AccessRoleId` | `Guid` | `uuid` FK → `access_roles` (restrict) | El rol debe ser de la misma clínica que la ficha (lo valida la API) |

### Cambios en las tablas de `auth`

| Tabla | Cambio |
|---|---|
| `users` | Se quitan `role` y `professional_id`. Quedan el correo y el usuario (únicos en todo el sistema), la contraseña, "Mi perfil", `status` y las fechas. `status = blocked` o `inactive` bloquea a la persona en **todas** sus clínicas. |
| `refresh_tokens` | `institution_id uuid` FK → `institutions` (restrict), obligatoria. Sin filtro: se lee por su token (D9). |
| `access_requests` | `institution_id uuid` FK → `institutions` (restrict), con filtro (D4). El índice único de solicitud abierta pasa a `(institution_id, email)`. |
| `access_roles` | `institution_id` (abajo). Únicos por clínica: `(institution_id, normalized_name)` y `(institution_id, builtin)`. |

### La columna `institution_id` en las tablas de datos

En **todas** estas tablas, con la misma definición:

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `InstitutionId` | `Guid` | `uuid` FK → `institutions` (restrict) | Obligatoria. La asigna la API al guardar. Índice; los índices de búsqueda empiezan por ella. |

| Módulo | Tablas |
|---|---|
| `auth` y `staff` | `access_roles`, `staff_members`, `professional_types`, `specialties`, `professional_absences` |
| `institution` | `institution_branches` (ya la tiene: solo implementa `ITenantEntity`) |
| `appointments` | `professionals`, `rooms`, `appointments`, `schedule_blocks` |
| `patients` | `patients` |
| `treatments` | `treatments`, `treatment_assignments` |
| `inventory` | `inventory_items`, `stock_lots`, `stock_movements`, `suppliers`, `purchase_orders`, `sterilization_cycles` |
| `clinical-history` | `clinical_records`, `clinical_encounters`, `clinical_attachments`, `archive_categories`, `archive_tags` |
| `finance` | `financial_payments` |
| `messaging` | `outbound_messages`, `message_templates` |

**No la llevan:**
- las hijas que se leen por su padre: `treatment_consumptions`, `purchase_order_lines`, `sterilization_cycle_items`, `encounter_notes`, `clinical_record_versions`, `clinical_attachment_tags`, `clinical_attachment_audit`, `professional_specialties`, `specialty_professional_types`, `staff_branch_assignments`, `staff_member_access_roles`, `message_template_variables`;
- lo de la persona: `users`, `password_reset_tokens`;
- los catálogos del sistema: `message_channels`, `message_variables`, `message_contingency_rules`.

**Índices únicos que pasan a ser por clínica:**

| Índice de hoy | Pasa a |
|---|---|
| `patients.record_number` | `(institution_id, record_number)` |
| `rooms.name` entre los activos | `(institution_id, name)` entre los activos (MC-02 lo pasa a la sede) |
| `professional_types.normalized_name`, `specialties.normalized_name` | `(institution_id, normalized_name)` |
| `message_templates (type, channel)` | `(institution_id, type, channel)` |

Los demás únicos (`source_key`, `appointment_id` de la atención, `provider_message_id`, los tokens) son ids o claves que ya no se repiten entre clínicas.

## 4. Cómo funciona el aislamiento

- **`TenantContext`** (scoped):
  - lee el claim `institution_id` del token;
  - sin sesión, su clínica es `Guid.Empty` y el filtro no devuelve nada;
  - el login, `select-institution` y las tareas en segundo plano la fijan con `Use(institutionId)`.
- **Filtro global:** `TenantQueryFilters` recorre el modelo y, a cada entidad `ITenantEntity`, le pone `HasQueryFilter(e => e.InstitutionId == tenant.InstitutionId)`. Se aplica también en `Include`, `Count`, `Any` y `FromSql` componible.
- **Al guardar:** `TenantSaveChangesInterceptor`:
  - a lo nuevo sin clínica, le pone la de la sesión;
  - si algo nuevo o modificado tiene otra clínica, lanza un error y no guarda nada;
  - sin clínica en la sesión, guardar algo `ITenantEntity` es un error de programación.
- **SQL escrito a mano:** el `FOR UPDATE` no admite el filtro de EF, y `Database.SqlQuery` no lo aplica. Cada uno agrega `AND institution_id = {tenant}` explícito:
  - `AppointmentsController`, `StockService`, `PurchaseOrdersController` y `AccessRequestsController`;
  - las 3 consultas de `ReportQueries`, la de `TreatmentsController` y la de `ProfessionalSpecialtyRules`;
  - la consulta que toma mensajes en `MessageDispatcher`.
- **Candados de PostgreSQL con nombre fijo:** agregan la clínica (`access-control:{id}`, `archive-catalog:{id}`, `patient-document:{id}:{cédula}`). Los que usan un id (`encounter:`, `payment:`…) no cambian.
- **Lo que corre sin sesión usa `IgnoreQueryFilters()` a propósito,** cada uno con un comentario de por qué:
  - el login, la renovación y `select-institution`;
  - la recuperación de contraseña;
  - el despachador de mensajes, el webhook y la limpieza de adjuntos.
- **Un `id` de otra clínica** responde `404` en `GET`, `PUT` y `DELETE`, y `400` dentro de un cuerpo, porque el filtro no lo encuentra.
- **`TenantCoverageTests`** (prueba unitaria) falla si una entidad nueva con `InstitutionId` no implementa `ITenantEntity`. Así ninguna tabla queda sin filtro por olvido.

## 5. Migración `MultiClinica` y semillas

**Migración**, en este orden:
1. `institutions`: agrega `slug`, `time_zone`, `active`, `next_record_number` y `created_at`. La fila existente recibe `demo`, el `Clinic:TimeZone` actual (`America/Guayaquil`), `true` y el máximo `record_number` + 1.
2. Agrega `institution_id` **nulable** a las tablas de § 3, la llena con la clínica existente y la vuelve obligatoria, con su FK y sus índices.
3. `staff_members`:
   - agrega `role`, `status` y `last_selected_at`;
   - copia `users.role` en la ficha de cada cuenta;
   - pasa `users.professional_id` a la ficha (en la mayoría ya está, por ADM-05);
   - las fichas sin cuenta reciben `medico`, y todas, `active`.
4. Crea `staff_member_access_roles`, copia `user_access_roles` (de la cuenta a su ficha) y borra `user_access_roles`.
5. Quita `users.role`, `users.professional_id` y `ck_users_role`.
6. `refresh_tokens.institution_id` y `access_requests.institution_id`: la clínica existente.
7. Rehace los índices únicos de § 3.
8. Quita la secuencia `patient_record_number_seq`.

**`Down`:** revierte en orden inverso. Si ya hay más de una clínica, no se puede revertir: no se borran datos.

**Se revisa** con `dotnet ef migrations script` y se prueba en `clinicapp_migcheck` (copia de `clinicapp`, borrada después): los datos quedan en la clínica existente, cada cuenta conserva su rol, sus roles de acceso y su profesional, y nadie pierde lo que veía.

**Semillas:**
- **En cualquier entorno:** `InstitutionSeeder` crea la clínica de `Seed__InstitutionName`, `Seed__InstitutionSlug` y `Seed__InstitutionTimeZone` si ese `slug` no existe, con `InstitutionProvisioning`. Sin esas variables, y con la base vacía, crea "ClinicApp Odontología" (`demo`), como hoy.
- **`Seed__AdminEmail`:** crea la cuenta si no existe y su ficha de administrador en la clínica de la semilla. Si la cuenta ya existe, solo crea la ficha.
- **En `Development`:**
  - las tres cuentas de hoy quedan en "ClinicApp Odontología";
  - una segunda clínica, "Clínica prueba" (`prueba`), con `admin2@clinica.com` / `admin123`;
  - `medico@clinica.com` tiene también una ficha de administrador en "Clínica prueba", para probar la elección y el cambio de clínica.

## 6. Endpoints

| Endpoint | Cambio |
|---|---|
| `POST /auth/login` | Con **una** clínica activa: igual que hoy. Con **varias**: `200` sin cookie, `{ requiresInstitution: true, selectionToken, institutions: InstitutionChoiceDto[] }`, la última que usó primero. Sin ninguna: `403` "No tienes una clínica activa. Comunícate con el administrador de tu clínica." Cuenta bloqueada o desactivada: `403`, como hoy. |
| `POST /auth/select-institution` (nuevo) | `{ institutionId, selectionToken? }`. Con `selectionToken`: después del login. Sin él: cambiar de clínica con la sesión actual (cookie de renovación), que se revoca. Responde `{ accessToken, expiresIn, user }` con la cookie nueva. `401` si el pase no vale o venció; `403` si no tiene una ficha activa en esa clínica o la clínica está desactivada. Mismo límite que el login. |
| `POST /auth/refresh` | Mantiene la clínica de la sesión. `401` si la clínica o la ficha se desactivaron. |
| `GET /auth/me` y `user` en las respuestas de sesión | `role`, `professionalId` y `modules` son los de la clínica actual. **Nuevos:** `institution` (`{ id, name, logoText, logoImage }`) e `institutions` (las clínicas activas de la persona, para el menú "Cambiar de clínica"). |
| `PUT /auth/me/identity` | Cambia la ficha de la clínica actual |
| `GET /institution/public` | Según D3: con una sola clínica activa, la de hoy; con varias, `null`. |
| `GET`, `PUT /institution/profile` | El de la clínica de la sesión. **Nuevos en la respuesta:** `slug` y `timeZone`; `timeZone` se puede cambiar (`400` si no existe). El `slug` no se cambia desde la app. |
| `POST /auth/access-requests` | **Nuevo:** `institutionCode` (D4) |
| `GET /users`, `POST /users`, `PUT /users/:id`, `POST /users/:id/password-link` | Las cuentas con ficha en la clínica. `POST` con un correo que ya existe crea solo la ficha, y responde sin enlace de contraseña. Las reglas de D2. |

`InstitutionChoiceDto`: `{ id, name, logoText, logoImage, role, lastSelected }`.

## 7. Pruebas

Con dos clínicas (A = la existente, B = "Clínica prueba"):

- **Aislamiento (`TenancyTests`), para cada módulo:**
  - en las listas, A no ve los pacientes, citas, bloqueos, profesionales, consultorios, historias, atenciones, adjuntos, tratamientos, insumos, lotes, movimientos, proveedores, órdenes, ciclos, pagos, mensajes, plantillas, roles, fichas ni solicitudes de B;
  - por `id`, `GET`, `PUT` y `DELETE` de un registro de B desde A responden `404`, y el registro de B no cambia;
  - con referencias de B dentro de un cuerpo (una cita con un paciente de B, una orden con un insumo de B, un consumo con un insumo de B), `400`;
  - **reportes e Inicio:** los totales de A no cuentan nada de B;
  - **stock:** una salida en A no toca el stock de B.
- **Al guardar:** lo que crea A queda con `institution_id = A` sin enviarlo.
- **Documentos:**
  - la misma cédula se registra en A y en B, como paciente y como ficha;
  - repetida dentro de la misma clínica, `409`;
  - el N.° de historia empieza en 1 en B y sigue su propia cuenta en A.
- **Elegir clínica (`InstitutionSelectionTests`), con `medico@clinica.com` (médico en A, admin en B):**
  - el login responde la lista y el pase, sin cookie;
  - con una sola clínica, entra directo;
  - elegir B da una sesión de B con rol `admin`;
  - una clínica donde no trabaja, `403`; un pase vencido, `401`; el pase usado como token de acceso, `401`;
  - cambiar de A a B revoca la sesión de A, y la renovación mantiene B;
  - un token sin `institution_id` (D11) da `401`, y la renovación lo arregla.
- **Desactivados:**
  - con B desactivada, no aparece en la lista, y renovar una sesión de B da `401`;
  - con la ficha de A en `inactive`, la persona sigue entrando a B.
- **D2:** el admin de A no puede cambiar el correo, el enlace de contraseña ni el bloqueo de alguien que también trabaja en B (`409`), y sí su rol en A.
- **D3:** con una clínica activa, `/institution/public` la devuelve; con dos, `null`.
- **D4:** la solicitud con el código de B la ve el admin de B y no el de A; con un código que no existe, `204` y no se guarda.
- **Zona horaria:** con A en `America/Guayaquil` y B en `Asia/Tokyo`, "hoy" es distinto en la esterilización y en la agenda de cada una.
- **Mensajería:** el despachador envía los mensajes de las dos clínicas, cada uno con su plantilla y su hora.
- **`TenantCoverageTests`:** cada entidad con `InstitutionId` implementa `ITenantEntity`.
- **Migración:** en `clinicapp_migcheck`, aplicar, revertir y volver a aplicar conserva los datos.
- **Regresión:** las ~550 pruebas actuales del back pasan, todas contra la clínica A.

## 8. Al terminar

- Commit "clínicas y aislamiento (MC-01)", junto con el plan 13 del front.
- `docs/pruebas.md` con las pruebas nuevas.
- Marcar este plan como implementado, con lo que cambió respecto de lo aprobado.
- `estructura-base.md` y `endpoints-api.md` se actualizan al cerrar los cuatro planes (MC-00 § Planes).

## 9. Implementación

**Commit:** "clínicas y aislamiento (MC-01)". Migración `20261202012354_MultiClinica`.

**Cambios respecto de lo aprobado:**
- **Al guardar:** no hay un `TenantSaveChangesInterceptor` aparte: `AppDbContext` sobrescribe `SaveChanges` y llama a `TenantQueryFilters.Guard`, que hace lo mismo (asigna la clínica, rechaza otra y rechaza cambiarla).
- **`InstitutionTimeZones`** (la zona de cada clínica en memoria 5 minutos) está en `Common/ClinicClock.cs`. Las tareas en segundo plano usan `TimeProvider` para la hora UTC y fijan la clínica para lo demás.
- **D3:** con varias clínicas activas, `GET /institution/public` devuelve el nombre y el logo **vacíos** (no `null`): el login ya no muestra la clínica cuando el nombre está vacío, y el front no cambió.
- **Login:** responde `LoginResult` (la sesión, o `requiresInstitution` con el pase y las clínicas); `refresh` y `select-institution` siguen respondiendo `LoginResponse`. Una persona con todas sus fichas dadas de baja recibe `403` "Tu cuenta está desactivada", como antes; sin ninguna ficha, "No tienes una clínica activa".
- **El estado:** la baja (`inactive`) pasó de la cuenta a la ficha: la migración deja la cuenta activa y la ficha inactiva. El bloqueo sigue en la cuenta. En `/users`, `status` junta los dos.
- **Contraseña:** la recuperación y el uso del enlace piden además alguna clínica activa. El correo de recuperación queda en el historial de la última clínica que usó la persona, con su plantilla.
- **Sesiones:** cambiar el rol o dar de baja en una clínica cierra solo las sesiones de esa clínica (`RevokeClinicSessionsAsync`); bloquear, todas.
- **Crear cuenta con profesional:** si el profesional ya tenía su ficha sin cuenta, la cuenta usa esa ficha (ADM-05, F7).
- **`FOR UPDATE`:** las 5 consultas con `FOR UPDATE` usan `IgnoreQueryFilters()` y la clínica explícita, para que EF no las envuelva y el bloqueo se aplique tal cual.
- **El despachador** recorre todas las clínicas (también las desactivadas, para no dejar mensajes a medio enviar). El webhook busca el mensaje sin filtro y trata cada uno con su clínica. La limpieza de adjuntos lee los de todas las clínicas.
- **Semillas:** la migración crea la primera clínica si no existe ("ClinicApp Odontología", `demo`). `InstitutionSeeder` corre antes que los usuarios; con `Seed__InstitutionSlug`, si la primera clínica está vacía (sin personal ni pacientes) la toma en lugar de crear otra. En desarrollo, admin2@clinica.com se llama "Sofía Paredes".
- **Solicitudes de acceso sin código:** se guardan solo si hay una sola clínica activa.
- **Pruebas:** `ApiFactory` entra a la primera clínica cuando el login pide elegir; `api.Db()` trabaja en la primera clínica (`api.Db(id)` en otra) y `api.Clock` es su reloj. Las pruebas de solicitudes de acceso mandan el código `demo`, y la de "Sin indicarlo no recuerda" usa recepción (el médico tiene dos clínicas). La del token anterior a ADM-03 lleva la clínica, y una nueva comprueba D11.

**Migración:** se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, llevada hasta `CanalWhatsApp` y borrada después), con una cuenta vinculada a un profesional y otra inactiva: aplicar, revertir y volver a aplicar conserva el rol, el estado, el profesional y los roles de acceso de cada cuenta; todo queda en la primera clínica, con `demo`, `America/Guayaquil` y el contador de historias en el máximo + 1, y ninguna columna `institution_id` queda con valor por defecto.

**Pruebas:** back 569 (`TenancyTests`, `InstitutionSelectionTests`, `TenantCoverageTests` y una en `AccessRolesTests` nuevas). Front: `tsc`, lint y 78 unitarias (`institution-switch.test.mjs` nueva). E2E: 44 de 49; fallan las 4 que ya fallaban antes (las 3 de `administration.spec.ts` y "el nombre de la clínica… inicio de sesión sin sesión" de `admin.spec.ts`, que además ahora ve dos clínicas). `multiclinic.spec.ts` (5) y `access-requests.spec.ts` pasan.
