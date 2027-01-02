# Estructura base del backend — ClinicApp

Estado al **2026-11-30**: base del proyecto, `auth` (con roles de acceso por módulos), `staff` (ficha del personal, tipos y especialidades, vacaciones y permisos), catálogo de `treatments` (con sus insumos), `inventory`, `patients`, `appointments` (profesionales, consultorios, citas y bloqueos), `clinical-history`, `institution`, `notifications`, el servicio de mensajería (`messaging`, MSG-01), `finance` (etapa A) y `reports`: **todos los módulos del frontend**, incluida la administración nueva (Accesos y Administración). Este documento describe **cómo está armada la API y qué guarda la base de datos**. Los endpoints están en [`endpoints-api.md`](./endpoints-api.md), y lo pendiente por módulo en [`../backlog.md`](../backlog.md).

## 1. Tecnología

| Pieza | Elección |
|---|---|
| API | .NET 10 (LTS), ASP.NET Core Web API con controladores |
| Acceso a datos | Entity Framework Core 10 + Npgsql. Migraciones en `Data/Migrations`; `dotnet-ef` 10.0.15 como herramienta local (`dotnet tool restore`). |
| Base de datos | PostgreSQL 17 en Docker (`docker-compose.yml`, contenedor `clinicapp-db`, puerto local 5433) |
| Autenticación | JWT (`Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.15) y cookie de refresh `httpOnly` |
| Documentación interactiva | OpenAPI en `/openapi/v1.json` y Scalar en `/scalar` (solo en desarrollo) |

Los paquetes NuGet se fijan en la versión **10.0.15**: las versiones 11.x apuntan a .NET 11 y no compilan en este proyecto.

## 2. Organización del código

Un solo proyecto (`src/ClinicApp.Api`), con una carpeta por módulo. Los nombres de los módulos son los mismos de `front/src/modules/`.

```text
back/
├── ClinicApp.slnx, global.json, dotnet-tools.json
├── docker-compose.yml, .env.example        ← base de datos local
├── README.md, backlog.md, backlog-desgloce.md
├── docs/                                    ← este documento, endpoints-api.md, pruebas.md y los planes en curso
├── tutorial/fase-0.md                       ← guía paso a paso de cómo se armó la base
├── tests/ClinicApp.Api.Tests/              ← pruebas unitarias y de integración (ver docs/pruebas.md)
└── src/ClinicApp.Api/
    ├── Program.cs                           ← servicios y pipeline (orden de los middlewares)
    ├── appsettings.json, appsettings.Development.json
    ├── ClinicApp.Api.http                   ← peticiones de prueba
    ├── Common/
    │   ├── Paging.cs                        ← PageQuery, PagedResult<T>, ToPagedResultAsync
    │   ├── ProblemDetailsSetup.cs           ← títulos de error en español; 500 sin detalle en producción
    │   ├── Validation.cs                    ← título de los 400, ValidationError(), FieldConflict() (409 con campo), [IsoDate]
    │   ├── ModuleAuthorization.cs           ← [RequireModule(...)] y [AnyAuthenticated]: acceso por módulos
    │   ├── CatalogNames.cs                  ← normalized_name: minúsculas y sin tildes, para nombres únicos
    │   ├── EcuadorianCedula.cs              ← validación de la cédula (mismo algoritmo y mensajes del front)
    │   ├── ClinicClock.cs                   ← "hoy" y conversión de horas en la zona horaria de la clínica de la sesión (InstitutionTimeZones)
    │   ├── Tenancy/                         ← varias clínicas (§ 3.1): ITenantEntity, IBranchEntity, IClinicalHistoryEntity, TenantContext,
    │   │                                       TenantQueryFilters (filtros globales y la guarda al guardar), ClinicalHistoryAccessFilter
    │   ├── SecretProtector.cs               ← cifra los secretos de la mensajería de cada clínica (Data Protection)
    │   ├── TextSearch.cs                    ← búsqueda sin tildes (unaccent) y patrones ILIKE
    │   ├── JsonbConversion.cs               ← HasJsonbConversion(): una clase de C# en una columna jsonb
    │   ├── RateLimits.cs                    ← límite de intentos de los endpoints públicos de auth y de la prueba de mensajería
    │   └── BearerSecuritySchemeTransformer.cs ← botón "Bearer" en Scalar
    ├── Data/
    │   ├── AppDbContext.cs                  ← un DbSet por tabla
    │   └── Migrations/
    └── Modules/
        ├── Auth/         ← cuentas, roles de acceso y módulos, sesiones, recuperación de contraseña, solicitudes de acceso
        ├── Staff/        ← ficha del personal y sus sedes, tipos y especialidades, vacaciones y permisos
        ├── Treatments/   ← catálogo de tratamientos, sus insumos y los tratamientos realizados
        ├── Inventory/    ← insumos, lotes, movimientos, proveedores, órdenes, esterilización
        ├── Patients/     ← pacientes (baja lógica, N.° de historia clínica)
        ├── Appointments/ ← profesionales, consultorios, citas y bloqueos de horario
        ├── ClinicalHistory/ ← historia, versiones, atenciones, notas y adjuntos
        ├── Institution/  ← perfil de cada clínica y sus sedes; crear una clínica (InstitutionProvisioning); la sede de cada registro (BranchRules)
        ├── Legal/        ← textos legales (PL-03): versiones, limpieza del HTML (LegalHtml), qué acepta cada clínica (LegalRules) y sus avisos
        ├── Notifications/ ← alertas del día
        ├── Messaging/    ← servicio de mensajería: cola única, despachador, canales (correo y WhatsApp) con la configuración de cada clínica, historial, estado, prueba y webhook
        ├── Finance/      ← pagos de los pacientes, cartera y resúmenes
        └── Reports/      ← los 5 reportes por periodo (consultas agrupadas)
```

**Patrón de cada módulo:**

| Archivo | Contenido |
|---|---|
| `*Entities.cs` o `<Entidad>.cs` | Clases que se convierten en tablas |
| `*Configuration.cs` | Detalles de cada tabla: largos, precisión, índices, `CHECK`, llaves foráneas. `AppDbContext` las aplica todas solo, con `ApplyConfigurationsFromAssembly`. |
| `*Dtos.cs` | Lo que entra y sale de la API. Son clases distintas de las entidades, para que la tabla pueda cambiar sin romper el contrato del frontend. Las reglas de validación replican los esquemas Zod del frontend. |
| `*Controller.cs` | Los endpoints |
| Servicios (`TokenService`, `StockService`) | Lógica compartida que no pertenece a un solo endpoint |

## 3. Convenciones de la base de datos

| Tema | Regla |
|---|---|
| Nombres | snake_case (`UseSnakeCaseNamingConvention`): `DurationMinutes` → `duration_minutes`, `pk_treatments`, `fk_stock_lots_inventory_items_item_id` |
| Identificadores | `uuid`. Los genera el servidor con `Guid.CreateVersion7()` (UUID v7: crecen con el tiempo, así que también sirven para ordenar). |
| Clínica | Toda tabla de datos tiene `institution_id` y un filtro global: cada sesión ve solo lo de su clínica (§ 3.1). |
| Sede | Lo que es de un local (consultorios, citas, stock, lotes, movimientos, órdenes, esterilización, atenciones, tratamientos realizados, cobros) tiene `branch_id` (§ 3.1). |
| Fechas con hora | `timestamptz`, siempre en UTC (`DateTime.UtcNow`) |
| Fechas sin hora | `date` (`DateOnly` en C#). En el JSON van como `"YYYY-MM-DD"`. |
| Dinero | `numeric(10,2)` (`decimal` en C#): hasta 99 999 999,99 sin errores de redondeo |
| Texto | `varchar(n)` con el largo máximo del formulario |
| Opciones fijas | Texto con restricción `CHECK` (por ejemplo `role IN ('admin', 'recepcion', 'medico', 'inventario')`). Los valores son los mismos del frontend. |
| Estructuras anidadas | `jsonb`: `users.profile` y las secciones de la historia clínica |
| Estados calculados | `users.active` y `professionals.active` son **columnas generadas** (`GENERATED ALWAYS AS (status = …) STORED`; en EF, `HasComputedColumnSql` y un `set` privado). Se escribe `status`, y las consultas que filtran por `active` siguen igual. Lo que depende de la fecha (cuenta pendiente, profesional de vacaciones hoy) **no se guarda**: se calcula al leer. |
| Nombres únicos de catálogo | Columna `normalized_name` (minúsculas y sin tildes, `CatalogNames`) con índice único: `access_roles`, `professional_types` y `specialties`. Así "Recepción" y "recepcion" no conviven. |
| Catálogos | **No se borran: se desactivan** (`active`). Un elemento inactivo no se ofrece para asignaciones nuevas, pero lo que ya lo tiene lo conserva: roles, tipos, especialidades, sedes, profesionales, consultorios y tratamientos. |
| Concurrencia | Las reglas que dependen de otras filas se protegen con índices únicos parciales (por ejemplo, una solicitud abierta por correo) o con candados de PostgreSQL por transacción (`pg_advisory_xact_lock`): choques de citas, periodos de ausencia y cambios que podrían dejar a la clínica sin administración. |
| Borrados | Las tablas de historia (movimientos, lotes) usan **restrict**: no se puede borrar lo que tiene historial. Las partes de un todo (líneas de una orden, consumos de un tratamiento, tokens de un usuario) usan **cascade**. Las referencias de auditoría a `users` usan **set null**. |
| Auditoría | `created_by_user_id` en movimientos de stock, órdenes de compra y ciclos de esterilización (no se expone en la API) |
| Secretos | En la base nunca hay contraseñas ni tokens en claro: contraseñas con PBKDF2 (`PasswordHasher`), tokens de sesión y de recuperación como hash SHA-256. Los de la mensajería de cada clínica (clave SMTP, token y clave secreta de Meta, token del webhook), que hay que poder leer para enviar, van **cifrados** con ASP.NET Data Protection (`SecretProtector`); sus llaves están en `DataProtection:KeysPath` y van en los respaldos. |

## 3.1 Varias clínicas y sedes

El sistema se vende a varias clínicas. **Ninguna clínica ve los datos de otra**, aunque tengan el mismo dueño. Se armó con los planes MC-01 a MC-04 (2026-12-01), que se borraron al completarse; el detalle de cada decisión queda en el historial de git (carpeta `back/docs/multiclinica/`, un commit por plan).

| Nivel | Tabla | Qué es |
|---|---|---|
| Persona | `users` | Una cuenta: correo, usuario, contraseña y "Mi perfil". Puede trabajar en varias clínicas. |
| Clínica | `institutions` | Un negocio: sus pacientes, su personal, su catálogo, sus roles, sus plantillas, su mensajería y sus reportes |
| Sede | `institution_branches` | Un local de la clínica: sus consultorios, su bodega y su esterilización |

**La ficha** (`staff_members`) es el vínculo persona–clínica: el rol base, el profesional, los roles de acceso, el estado y el alcance **en esa clínica** (§ 10).

**La clínica en cada tabla:**
- **`institution_id`** (`uuid` FK → `institutions`, restrict, obligatoria) en todas las tablas de datos: `access_roles`, `access_requests`, `refresh_tokens`, `staff_members`, `professional_types`, `specialties`, `professional_absences`, `institution_branches`, `professionals`, `rooms`, `appointments`, `schedule_blocks`, `patients`, `treatments`, `treatment_assignments`, `inventory_items`, `inventory_stock`, `stock_lots`, `stock_movements`, `suppliers`, `purchase_orders`, `sterilization_cycles`, `clinical_records`, `clinical_encounters`, `clinical_attachments`, `archive_categories`, `archive_tags`, `financial_payments`, `outbound_messages`, `message_templates`, `institution_email_settings` e `institution_whatsapp_settings`.
- **No la llevan:** las hijas que se leen por su padre (líneas, consumos, versiones, notas, etiquetas, auditoría, especialidades del profesional, sedes de la ficha, roles de la ficha, variables de la plantilla), lo de la persona (`users`, `password_reset_tokens`) y los catálogos del sistema (`message_channels`, `message_variables`, `message_contingency_rules`).
- **Únicos por clínica:** `patients (institution_id, record_number)`, `access_roles (institution_id, normalized_name)` y `(institution_id, builtin)`, `professional_types` y `specialties (institution_id, normalized_name)`, `message_templates (institution_id, type, channel)`, `access_requests (institution_id, email)` abierta, `staff_members (institution_id, user_id)` y `(institution_id, document_type, document_number)`. La misma cédula puede estar en dos clínicas.

**Cómo se aísla:**
- **`TenantContext`** (scoped) lee el claim `institution_id` del token. Sin sesión, su clínica es `Guid.Empty` y el filtro no devuelve nada. El login, `select-institution` y las tareas en segundo plano la fijan con `Use(id)`.
- **Filtro global** (`TenantQueryFilters`): cada entidad `ITenantEntity` recibe `HasQueryFilter` con la clínica de la sesión (también en `Include`, `Count`, `Any` y `FromSql` componible). Un `id` de otra clínica responde `404` en `GET`, `PUT` y `DELETE`, y `400` dentro de un cuerpo.
- **Al guardar** (`AppDbContext.SaveChanges` → `TenantQueryFilters.Guard`): a lo nuevo sin clínica le pone la de la sesión; si algo tiene otra clínica, o se le cambia, no guarda nada.
- **SQL escrito a mano:** las consultas con `FOR UPDATE` usan `IgnoreQueryFilters()` y la clínica explícita (EF no las envuelve y el bloqueo se aplica tal cual); las de `ReportQueries`, también. Los candados de PostgreSQL con nombre fijo llevan la clínica (`access-control:{id}`, `archive-catalog:{id}`, `patient-document:{id}:{cédula}`).
- **Lo que corre sin sesión** usa `IgnoreQueryFilters()` a propósito, con un comentario: el login, la renovación, `select-institution`, la recuperación de contraseña, el webhook de WhatsApp y la limpieza de adjuntos. El despachador de mensajes y la sincronización de plantillas recorren las clínicas de a una (también las desactivadas).
- **`TenantCoverageTests`** falla si una entidad con `InstitutionId` no implementa `ITenantEntity`.

**La sesión:** el login con una sola clínica activa da la sesión como siempre; con varias, un **pase** (JWT con audiencia `clinicapp-select`, 5 minutos) y la lista, y `POST /auth/select-institution` da la sesión de la elegida. El token lleva `institution_id`, `modules`, `scope`, `branches` y `professional_id` de esa clínica; un token sin clínica responde `401`. El token de refresh guarda su clínica. Cambiar el rol o el alcance (o las sedes de quien ve solo las suyas), o dar de baja a alguien en una clínica, cierra sus sesiones **de esa clínica**; bloquear la cuenta, todas.

**Crear una clínica:** `InstitutionProvisioning` la crea con su sede principal, los 4 roles de sistema, una copia de las plantillas de mensajes con sus variables y el correo de la plataforma (sin WhatsApp). `InstitutionSeeder` crea la de `Seed:InstitutionSlug` si no existe. El N.° de historia es correlativo por clínica (`institutions.next_record_number`, con `UPDATE … RETURNING`). La zona horaria es la de cada clínica (`ClinicClock` por petición; `InstitutionTimeZones` las guarda 5 minutos).

**La sede (`branch_id`, `uuid` FK → `institution_branches`, restrict):**

| Tabla | Reglas |
|---|---|
| `rooms` | Obligatoria. El nombre no se repite entre los activos de la sede: `(branch_id, name) WHERE active`. |
| `appointments` | Obligatoria. Índice `(branch_id, start)`. El consultorio tiene que ser de la sede de la cita; sin sede, la del consultorio. Un profesional no tiene dos citas a la misma hora en toda la clínica, y atiende en cualquier sede. |
| `schedule_blocks` | La del consultorio. `null` en el bloqueo de un profesional: vale en todas las sedes. |
| `clinical_encounters`, `treatment_assignments` | Obligatoria: la de la cita, o la que se envía |
| `stock_lots`, `stock_movements` | Obligatoria. Índices FEFO `(item_id, branch_id, expiration_date)` y `(item_id, branch_id, created_at)`. |
| `purchase_orders` | La sede que recibe: los lotes se crean en ella |
| `sterilization_cycles` | Obligatoria |
| `financial_payments` | Donde se cobró |
| `inventory_stock` | El stock y el mínimo de cada insumo en cada sede (§ 7) |

Sin `branchId`, lo nuevo va a la sede principal (o a la primera de su alcance) (`BranchRules.ResolveAsync`); una sede inactiva no recibe nada nuevo (`409`), y una de otra clínica o fuera del alcance no existe (`400` "La sede no existe"). Las listas aceptan `?branchId=`. Una sede con registros no se borra (`409`).

**El alcance** (`staff_members.scope`): `clinica` (toda la clínica) o `sedes` (solo las sedes asignadas). Con `sedes`, un filtro global limita las entidades `IBranchEntity` a sus sedes: consultorios, citas, bloqueos (los de un profesional, sin sede, se ven en todas), stock, lotes, movimientos, órdenes y ciclos. **No se limitan** los pacientes, la historia ni los cobros (el saldo de un paciente que pagó en otra sede tiene que cuadrar). El administrador siempre tiene `clinica` (`ck_staff_members_admin_scope`), y con `sedes` hace falta al menos una sede. `GET /branches/mine` da las sedes de la sesión.

**La historia del médico:** con `historia_clinica` y sin `historias_todas` (el Personal médico), un filtro global limita las entidades `IClinicalHistoryEntity` (`clinical_records`, `clinical_encounters`, `clinical_attachments`) a **sus pacientes**: los que tienen con su profesional una cita no cancelada (también futura), una atención o un tratamiento realizado. `ClinicalHistoryAccessFilter` (filtro de acción global) carga esos ids una vez por petición (`TenantContext.OwnPatientIds`), y los controladores responden `404` "Paciente no encontrado" al abrir o registrar algo de otro (`db.HidesHistoryOf`). Sin profesional vinculado, ninguna historia. La lista de pacientes y su ficha no se limitan.

**La agenda del médico:** con `mi_agenda` y sin `citas`, `GET /appointments` trae solo sus citas, en todas las sedes y sin el alcance de sede; por `patientId` (la ficha del paciente), todas. No crea, mueve ni cancela (`403`). Las alertas de hoy y el Inicio cuentan solo las suyas.

**La mensajería** es de cada clínica (§ 13).

## 4. Diagrama de tablas

```mermaid
erDiagram
    users ||--o{ refresh_tokens : "sesiones"
    users ||--o{ password_reset_tokens : "recuperación"
    treatments ||--o{ treatment_consumptions : "consume"
    inventory_items ||--o{ treatment_consumptions : ""
    inventory_items ||--o{ stock_lots : "lotes"
    inventory_items ||--o{ stock_movements : "historial"
    stock_lots ||--o{ stock_movements : ""
    suppliers ||--o{ purchase_orders : ""
    purchase_orders ||--o{ purchase_order_lines : "líneas"
    inventory_items ||--o{ purchase_order_lines : ""
    purchase_orders ||--o{ stock_lots : "origen"
    purchase_orders ||--o{ stock_movements : ""
    sterilization_cycles ||--o{ sterilization_cycle_items : "instrumentos"
    inventory_items ||--o{ sterilization_cycle_items : ""
    users ||--o{ stock_movements : "registró"
    users ||--o{ purchase_orders : "creó"
    users ||--o{ sterilization_cycles : "registró"
    patients ||--o{ stock_movements : "consumo"
    users ||--o{ patients : "registró"
    professionals ||--o| users : "usuario"
    professionals ||--o{ sterilization_cycles : "responsable"
    patients ||--o{ appointments : "citas"
    professionals ||--o{ appointments : ""
    rooms ||--o{ appointments : ""
    treatments ||--o{ appointments : ""
    professionals ||--o{ schedule_blocks : "bloqueos"
    rooms ||--o{ schedule_blocks : ""
    treatments ||--o{ treatment_assignments : "realizados"
    patients ||--o{ treatment_assignments : ""
    treatment_assignments ||--o{ stock_movements : "consumo"
    patients ||--o| clinical_records : "historia"
    clinical_records ||--o{ clinical_record_versions : "versiones"
    patients ||--o{ clinical_encounters : "atenciones"
    professionals ||--o{ clinical_encounters : ""
    appointments ||--o| clinical_encounters : ""
    clinical_encounters ||--o{ encounter_notes : "notas"
    patients ||--o{ clinical_attachments : "adjuntos"
    institutions ||--o{ institution_branches : "sedes"
    patients ||--o{ outbound_messages : "mensajes"
    appointments ||--o{ outbound_messages : ""
    users ||--o{ outbound_messages : "correos del personal"
    message_channels ||--o{ outbound_messages : "canal"
    patients ||--o{ financial_payments : "pagos"
    treatments ||--o{ financial_payments : ""
    staff_members ||--o{ staff_member_access_roles : "roles"
    access_roles ||--o{ staff_member_access_roles : ""
    institutions ||--o{ staff_members : "fichas (cada tabla de datos lleva institution_id, § 3.1)"
    inventory_items ||--o{ inventory_stock : "stock por sede"
    institution_branches ||--o{ inventory_stock : ""
    institutions ||--o| institution_email_settings : "correo"
    institutions ||--o| institution_whatsapp_settings : "WhatsApp"
    users ||--o{ access_requests : "revisó, sugerida, vinculada"
    professionals ||--o{ access_requests : "sugerido"
    staff_members |o--o| users : "cuenta"
    staff_members |o--o| professionals : "profesional"
    staff_members ||--o{ staff_branch_assignments : "sedes"
    institution_branches ||--o{ staff_branch_assignments : ""
    professional_types ||--o{ professionals : "tipo"
    professionals ||--o{ professional_specialties : "especialidades"
    specialties ||--o{ professional_specialties : ""
    specialties ||--o{ specialty_professional_types : "tipos compatibles"
    professional_types ||--o{ specialty_professional_types : ""
    professionals ||--o{ professional_absences : "vacaciones y permisos"
```

`treatment_assignments.source_encounter_id` es un UUID **sin llave foránea** todavía (ver § 15).

## 5. Módulo `auth`

### `users`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `email` | `varchar(254)` | | Único. Se guarda en minúsculas. |
| `name` | `varchar(120)` | | Nombre que se muestra |
| `password_hash` | `varchar(200)` | | PBKDF2. Se vuelve a calcular al iniciar sesión si el algoritmo se actualiza. |
| `username` | `varchar(30)` | sí | Nombre de usuario para iniciar sesión sin el correo. Único cuando no es `null` (`ix_users_username`) y siempre en minúsculas (`ck_users_username_lowercase`): `CRios` y `crios` no pueden convivir. 3 a 30 caracteres, empieza con letra; letras, números, `.`, `_` y `-`, sin `@`; hay palabras reservadas (`Usernames.cs`). Las cuentas creadas antes no tienen. |
| `status` | `varchar(10)` | | `active` (por defecto), `inactive` o `blocked` (`ck_users_status`). `blocked` bloquea a la persona en **todas** sus clínicas y cierra todas sus sesiones (seguridad, temporal). La baja de una clínica es de la ficha (`staff_members.status`); en `/users`, `status` junta los dos. |
| `active` | `boolean` | | **Generada**: `status = 'active'`. No se escribe. |
| `password_set_at` | `timestamptz` | sí | Cuándo la persona eligió su contraseña con el enlace (`password-reset`). Mientras es `null`, la API muestra la cuenta como `pending`: ese estado **no se guarda**. |
| `profile` | `jsonb` | sí | "Mi perfil": `{ fullName, title, specialty, bio, avatarColor, avatarImage }`. `avatarImage` es una data URL de hasta ~300 KB. |
| `created_at` | `timestamptz` | | |
| `last_login_at` | `timestamptz` | sí | |
| `totp_secret` | `varchar(500)` | sí | PL-02, solo cuentas de plataforma: el secreto TOTP en Base32, **cifrado** con `SecretProtector`. Nunca se devuelve. Con `totp_enabled_at` en `null` es uno pendiente de confirmar. |
| `totp_enabled_at` | `timestamptz` | sí | Cuándo se confirmó el segundo factor |
| `totp_last_step` | `bigint` | sí | El último paso de tiempo usado: un código no sirve dos veces |
| `second_factor_pass_id` | `uuid` | sí | El pase vigente entre la contraseña y el código (solo vale el último) |
| `second_factor_failures` | `integer` | | Códigos equivocados seguidos con ese pase; a los 5 el pase deja de valer |

El rol base, el profesional y los roles de acceso son de cada clínica: están en la ficha (`staff_members`, § 10).

### `user_recovery_codes` (códigos de respaldo, PL-02)

`id` PK, `user_id` FK → `users` (cascade), `code_hash` (`varchar(64)`, SHA-256 del código sin guion y en minúsculas; único por cuenta), `created_at` y `used_at`. Son 10 por cuenta, de un solo uso; al generar otros, los anteriores se borran.

### `refresh_tokens`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `user_id` | `uuid` FK → `users` (cascade) | | Índice |
| `token_hash` | `varchar(64)` | | SHA-256 en hexadecimal del token de la cookie. Único. |
| `created_at`, `expires_at` | `timestamptz` | | Vida: 7 días con "Recordarme" (`Auth:RefreshTokenDays`); 12 horas sin él (`Auth:SessionRefreshHours`) |
| `persistent` | `boolean` | | "Recordarme": cookie con fecha de vencimiento. Si es `false`, la cookie es de sesión. Se hereda al rotar. |
| `institution_id` | `uuid` FK → `institutions` (restrict) | sí | La clínica de la sesión. Sin filtro: se lee por su token. `null`: una sesión de plataforma (PL-01), que al renovarse sigue siendo de plataforma y solo se renueva por la plataforma. |
| `revoked_at` | `timestamptz` | sí | Al cerrar sesión, al rotar o al detectar reuso |
| `replaced_by_token_id` | `uuid` | sí | Token que lo reemplazó al rotar. Sirve para detectar el reuso de un token robado. |

### `password_reset_tokens`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `user_id` | `uuid` FK → `users` (cascade) | | Índice |
| `token_hash` | `varchar(64)` | | SHA-256 del token del enlace. Único. |
| `created_at`, `expires_at` | `timestamptz` | | Vida: 60 minutos para la recuperación (`Auth:PasswordResetMinutes`); 72 horas para el enlace que genera el admin (`Auth:InvitationHours`) |
| `used_at` | `timestamptz` | sí | Un solo uso. Al pedir un enlace nuevo, los anteriores se invalidan. |

### `access_requests`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `institution_id` | `uuid` FK → `institutions` (restrict) | | La clínica de su código (`institutionCode`); sin código, solo si hay una sola clínica activa |
| `email` | `varchar(254)` | | Una sola solicitud **abierta** por correo en cada clínica: índice único parcial `(institution_id, email) WHERE status <> 'created'`. Si la persona vuelve a pedir acceso, se actualiza esa solicitud y vuelve a `pending`; si la anterior ya está en `created`, se crea otra. |
| `first_name`, `last_name` | `varchar(80)` | | Vacíos si no se indicaron. Juntos, hasta 120. |
| `full_name` | `varchar(120)` | | Nombres y apellidos, o el nombre completo si se mandó así |
| `requested_username` | `varchar(30)` | sí | Usuario propuesto, en minúsculas. Se valida el formato, pero **no se reserva**: la disponibilidad se revisa al crear la cuenta. |
| `institution` | `varchar(160)` | | Vacío si no se indicó |
| `message` | `varchar(1000)` | | Vacío si no se indicó |
| `status` | `varchar(20)` | | `pending`, `reviewed`, `approved`, `rejected` o `created` (`ck_access_requests_status`). Cambios permitidos: `pending` → `reviewed`, `approved` o `rejected`; `reviewed` → `approved` o `rejected`; `approved` → `approved` (cambiar la persona elegida) o `rejected`; `rejected` → `reviewed` ("Volver a revisar"). `created` es final y solo se alcanza al crear o vincular la cuenta. |
| `suggested_user_id` | `uuid` FK → `users` (set null) | sí | Persona elegida al aprobar (una cuenta): solo una anotación |
| `suggested_professional_id` | `uuid` FK → `professionals` (set null) | sí | Persona elegida al aprobar (un profesional sin cuenta): solo una anotación |
| `linked_user_id` | `uuid` FK → `users` (set null) | sí | La cuenta creada o vinculada (estado `created`). La solicitud se bloquea (`FOR UPDATE`) al crear o vincular: dos admins a la vez no crean dos cuentas. |
| `reviewed_at` | `timestamptz` | sí | Último cambio de estado |
| `reviewed_by_user_id` | `uuid` FK → `users` (set null) | sí | Quién hizo ese cambio |
| `created_at`, `updated_at` | `timestamptz` | | Índices. La lista va de la más reciente a la más antigua. |

Los datos de las solicitudes rechazadas se conservan: un borrado automático después de N días queda para una decisión aparte (protección de datos).

### `access_roles` (roles de acceso)

Un rol da acceso a varios **módulos**. Cada clínica tiene los suyos. Una ficha tiene uno o más (`staff_member_access_roles`), y puede usar la **unión** de los módulos de sus roles **activos**. Los módulos viajan en el token (claim `modules`), así que un cambio se aplica en la siguiente renovación (15 minutos como máximo).

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | UUID v7. Ningún rol tiene id fijo: los de sistema los crea `InstitutionProvisioning` con cada clínica (PL-00). |
| `institution_id` | `uuid` FK → `institutions` (restrict) | | |
| `name` | `varchar(80)` | | |
| `normalized_name` | `varchar(80)` | | Único por clínica: el nombre no se repite sin distinguir mayúsculas ni tildes |
| `description` | `varchar(300)` | | |
| `active` | `boolean` | | Los roles no se borran: se desactivan, y quien tiene un rol inactivo deja de tener sus módulos |
| `builtin` | `varchar(10)` | sí | `admin`, `recepcion`, `medico` o `inventario` en los cuatro **roles de sistema** (Administrador, Recepción, Personal médico y Jefe de inventario); `null` en los que crea el admin. Único por clínica. El Administrador no se renombra, no se desactiva y conserva `accesos` y `administracion`. Una cuenta nueva recibe el rol de sistema de su rol base. |
| `modules` | `text[]` | | Ids del catálogo fijo de módulos (`AccessModules.cs`; se valida en el código) |
| `created_at`, `updated_at` | `timestamptz` | | |

**Catálogo de módulos** (fijo en el código) y lo que tienen los roles de sistema al sembrarse:

| Id | Etiqueta en el front | Administrador | Recepción | Personal médico | Jefe de inventario |
|---|---|:-:|:-:|:-:|:-:|
| `panel` | Panel | ✅ | ✅ | ✅ | ✅ |
| `pacientes` | Pacientes | ✅ | ✅ | ✅ | — |
| `citas` | Citas | ✅ | ✅ | — | — |
| `historia_clinica` | Historia clínica | ✅ | — | ✅ | — |
| `mi_agenda` | Mi agenda: sus citas, sin agendar (§ 3.1) | ✅ | — | ✅ | — |
| `historias_todas` | Todas las historias clínicas: con `historia_clinica`, la de cualquier paciente (§ 3.1) | ✅ | — | — | — |
| `tratamientos` | Tratamientos | ✅ | ✅ | ✅ | — |
| `inventario` | Inventario | ✅ | ✅ | — | ✅ |
| `mensajeria` | Mensajería | ✅ | ✅ | — | — |
| `finanzas` | Finanzas | ✅ | ✅ | — | — |
| `reportes` | Reportes | ✅ | — | — | — |
| `accesos` | Personal y accesos | ✅ | — | — | — |
| `administracion` | Administración | ✅ | — | — | — |
| `perfil_institucional` | Perfil institucional | ✅ | — | — | — |

La migración `RolesYAlcance` les dio `historias_todas` a los roles propios que tenían `historia_clinica`, para que nadie perdiera lo que veía.

Qué módulo pide cada endpoint: [`endpoints-api.md` § Roles y módulos](./endpoints-api.md#roles-y-módulos).

### `staff_member_access_roles`

`(staff_member_id, access_role_id)` PK. `staff_member_id` FK → `staff_members` (cascade); `access_role_id` FK → `access_roles` (restrict), de la misma clínica. Reemplazó a `user_access_roles` (MC-01): los roles son de la ficha en cada clínica. En cada clínica siempre queda al menos una ficha activa con `accesos` y `administracion`, y nadie se quita a sí mismo `accesos`.

**Cuentas de desarrollo** (`UserSeeder`): con la tabla `users` vacía y en `Development`:
- en "ClinicApp Odontología" (`demo`): `admin@clinica.com` / `admin123`, `recepcion@clinica.com` / `recepcion123`, `medico@clinica.com` / `medico123` y `bodega@clinica.com` / `bodega123` (Jefe de inventario con alcance `sedes` en la sede principal), con los usuarios `admin`, `recepcion`, `medico` y `bodega`;
- en "Clínica prueba" (`prueba`): `admin2@clinica.com` / `admin123`, y una ficha de administrador para `medico@clinica.com`, para probar la elección y el cambio de clínica;
- sin ficha en ninguna clínica, la cuenta de plataforma `plataforma@clinica.com` / `plataforma123` (usuario `plataforma`). Se crea aunque las demás ya existan.

En cualquier entorno se crea un administrador inicial si existen `Seed__AdminEmail`, `Seed__AdminPassword` (mínimo 12 caracteres) y `Seed__InstitutionSlug`, con su ficha en esa clínica. Sin la clínica no se crea. Se quitan en PL-05.

### `platform_admins` (cuentas de plataforma, PL-01)

La cuenta de plataforma (VALO, P5) es una fila de `users`, con el mismo login y contraseña, más esta. No es de una clínica y no pasa por el filtro global.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `user_id` | `uuid` PK, FK → `users` (cascade) | | |
| `active` | `boolean` | | Quita el permiso sin borrar la cuenta. Siempre queda una activa. |
| `created_at` | `timestamptz` | | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | Quién la invitó. `null`: la creó el comando del servidor. |

**Una cuenta de plataforma no puede ser personal de ninguna clínica, ni al revés.** La base no lo puede exigir (son dos tablas); lo controla la API (`PlatformAccounts`):
- el admin de una clínica no puede crear ni editar una cuenta con el correo de una cuenta de plataforma: `400` "No se puede usar este correo. Usa otro.", sin decir por qué;
- una solicitud de acceso con ese correo responde `202`, como todas, pero no se guarda;
- no se puede invitar a la plataforma un correo que es personal de una clínica (`409`).

**La superficie (`SurfaceContext`).** Cada petición es de la app de las clínicas (`clinicas`) o de la plataforma (`plataforma`). nginx pone el encabezado `X-ClinicApp-Surface` en cada bloque (con `proxy_set_header`, que reemplaza el del navegador). En producción (`Platform:DefaultSurface=clinicas`) una petición es de la plataforma solo si trae `plataforma` **y** su host es el de `Platform:BaseUrl`; en desarrollo (`auto`) vale el encabezado o el `Origin` `http://localhost:5174`. `PlatformBoundaryMiddleware` (entre la autenticación y la autorización):
- los endpoints `[RequirePlatform]` responden `404` sin una sesión de plataforma, por otra superficie, con `Platform:Enabled=false` o si la cuenta ya no está activa en `platform_admins`;
- una sesión de plataforma recibe `403` en cualquier otro endpoint con sesión, salvo los `[AllowPlatformSession]` (`/auth/me`, `me/profile` y `me/username`).

**El token de plataforma** lleva `sub`, `email`, `name`, `platform = 1` y `modules` vacío; no lleva `institution_id`, rol, alcance ni sedes. Un token sin clínica solo vale si es de plataforma.

**El segundo factor (PL-02, `SecondFactorService`).** Por la plataforma, la contraseña no abre sesión: devuelve un pase de 5 minutos (JWT con su propia audiencia, `clinicapp-2fa`, y el id del pase, que tiene que ser el último de la cuenta) y se pide el código de una app autenticadora (TOTP, RFC 6238: HMAC-SHA1, pasos de 30 segundos, 6 dígitos; `Totp`) o un código de respaldo. Sin segundo factor configurado, se configura en ese momento. Reglas: el paso actual, el anterior y el siguiente; un código no sirve dos veces; 5 equivocados seguidos anulan el pase; un candado por cuenta (`pg_advisory_xact_lock`) para intentos simultáneos. **Es obligatorio** (`Platform:RequireSecondFactor`, siempre `true` fuera de desarrollo); en desarrollo se apaga para la cuenta `plataforma@clinica.com`, pero una cuenta que lo configuró lo usa igual. No usa ningún servicio externo: el QR lo dibuja el navegador. Si se pierden las llaves de Data Protection, los secretos no se pueden descifrar y hay que restablecer el segundo factor de cada cuenta.

**El comando del servidor (`PlatformCommands`).** Si el primer argumento es `platform-admin`, la API ejecuta el comando contra la base y termina, sin abrir puertos ni correr las semillas: `create --email … --name …` (crea la cuenta sin contraseña e imprime su enlace de 72 horas), `password-link --email …` (un enlace nuevo; anula los anteriores y cierra sus sesiones), `reset-second-factor --email …` (borra su segundo factor y cierra sus sesiones, PL-02) y `list`. El enlace sale solo por la terminal, nunca por el log. Comandos en `documentacion/proceso-despliegue-back.md` § 11.

## 6. Módulo `treatments`

### `treatments`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `name` | `varchar(120)` | | 2 a 120 caracteres |
| `category` | `varchar(80)` | | 2 a 80 caracteres |
| `description` | `varchar(1000)` | sí | |
| `duration_minutes` | `integer` | | 5 a 1440 |
| `price` | `numeric(10,2)` | | Precio de catálogo, 0 a 99 999 999,99 |
| `active` | `boolean` | | Los inactivos no se ofrecen en la historia clínica |
| `created_at` | `timestamptz` | | |

### `treatment_consumptions`

Insumos que consume un tratamiento cada vez que se realiza.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `treatment_id` | `uuid` FK → `treatments` (cascade) | | PK compuesta `(treatment_id, item_id)`: un insumo no se repite en el mismo tratamiento |
| `item_id` | `uuid` FK → `inventory_items` (restrict) | | Índice |
| `quantity` | `integer` | | ≥ 1 (`CHECK`) |

### `treatment_assignments`

Tratamientos realizados a un paciente. La API los registra ya completados desde la historia clínica.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `treatment_id` | `uuid` FK → `treatments` (restrict) | | Índice `(treatment_id, start_date)` |
| `patient_id` | `uuid` FK → `patients` (restrict) | | Índice `(patient_id, start_date)` |
| `total_sessions`, `completed_sessions` | `integer` | | 1 y 1 al registrar. `CHECK (0 ≤ completed ≤ total, total ≥ 1)`. |
| `status` | `varchar(15)` | | `en_progreso`, `completado`, `suspendido` (`CHECK`) |
| `start_date` | `date` | | Fecha de la atención; no futura |
| `tooth` | `varchar(60)` | | Pieza o zona; `""` si no aplica |
| `source_encounter_id` | `uuid` | sí | Atención de origen. **Sin FK** por ahora: el frontend registra el tratamiento antes de crear la atención. |
| `source_key` | `varchar(200)` | sí | Idempotencia (atención + ítem). Único cuando no es `null`. |
| `price` | `numeric(10,2)` | sí | Costo cobrado (`CHECK ≥ 0`). `null` en asignaciones antiguas: vale el precio del catálogo. |
| `professional_id` | `uuid` FK → `professionals` (restrict) | sí | Profesional que lo realizó: lo llena `POST …/encounters/register` (el registro por pasos lo deja vacío). Índice `(professional_id, start_date)`, para "sus pacientes" (§ 3.1). |
| `branch_id` | `uuid` FK → `institution_branches` (restrict) | | La sede donde se realizó: de ella se descuentan los insumos |
| `created_at` | `timestamptz` | | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |

## 7. Módulo `inventory`

**Regla central:** cada sede tiene su stock. `inventory_stock.stock` es siempre igual a la suma de `stock_lots.quantity` del insumo **en esa sede**, e `inventory_items.stock` es el total de la clínica (la suma de las sedes).
- **Quién lo cambia:** solo `StockService` (`AddEntryAsync`, `ConsumeAsync` y `StockAtAsync`, siempre con la sede). Bloquea la fila del insumo (`SELECT … FOR UPDATE`) dentro de una transacción, así dos salidas simultáneas no pueden dejar el stock negativo. Una salida en una sede no pasa con el stock de otra.
- **Entradas:** cada entrada crea un lote.
- **Salidas:** descuentan por FEFO (primero en vencer, primero en salir). Los lotes sin vencimiento salen al final y, entre lotes iguales, sale primero el más antiguo. Se crea un movimiento por cada lote tocado.

### `inventory_items`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `name` | `varchar(120)` | | 2 a 120. Índice. |
| `category` | `varchar(80)` | | 2 a 80 |
| `unit` | `varchar(30)` | | "caja", "unidad", "ml"... |
| `kind` | `varchar(20)` | | `consumible` o `instrumental` (`CHECK`) |
| `min_stock` | `integer` | | ≥ 0. El **mínimo por defecto**: lo recibe cada sede al crear el insumo y al cambiarlo. El de una sede está en `inventory_stock`. |
| `unit_cost` | `numeric(10,2)` | | ≥ 0 |
| `supplier` | `varchar(120)` | sí | Texto libre (no enlaza con `suppliers`) |
| `stock` | `integer` | | ≥ 0 (`CHECK`). El total de la clínica. Solo lo cambia el servidor. |
| `created_at` | `timestamptz` | | |

### `inventory_stock` (stock por sede)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `item_id` | `uuid` FK → `inventory_items` (cascade) | | PK `(item_id, branch_id)` |
| `branch_id` | `uuid` FK → `institution_branches` (restrict) | | Cada sede nueva recibe una fila por insumo |
| `stock` | `integer` | | ≥ 0 (`CHECK`). Solo lo cambia `StockService`. |
| `min_stock` | `integer` | | ≥ 0. Crítico si `stock <= min_stock`: la alerta es por sede. Se cambia con `PUT /inventory/items/{id}/branches/{branchId}`. |
| `updated_at` | `timestamptz` | | |

Con alcance `sedes`, el `stock` del insumo en la API es la suma de **sus** sedes. `stock_lots`, `stock_movements`, `purchase_orders` y `sterilization_cycles` tienen `branch_id` (§ 3.1).

### `stock_lots`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `item_id` | `uuid` FK → `inventory_items` (restrict) | | Índice `(item_id, expiration_date)` para el orden FEFO |
| `quantity` | `integer` | | Cantidad **restante**, ≥ 0 |
| `expiration_date` | `date` | sí | |
| `purchase_order_id` | `uuid` FK → `purchase_orders` (restrict) | sí | Orden de origen |
| `received_at` | `timestamptz` | | |

### `stock_movements` (inmutable)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `item_id` | `uuid` FK → `inventory_items` (restrict) | | Índice `(item_id, created_at)` |
| `type` | `varchar(10)` | | `entrada` o `salida` (`CHECK`) |
| `quantity` | `integer` | | > 0 |
| `reason` | `varchar(300)` | | |
| `lot_id` | `uuid` FK → `stock_lots` (restrict) | sí | Lote creado (entrada) o descontado (salida) |
| `purchase_order_id` | `uuid` FK → `purchase_orders` (restrict) | sí | |
| `treatment_assignment_id` | `uuid` FK → `treatment_assignments` (restrict) | sí | Tratamiento realizado que consumió el insumo |
| `patient_id` | `uuid` FK → `patients` (restrict) | sí | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | Auditoría |
| `created_at` | `timestamptz` | | |

### `suppliers`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `name` | `varchar(120)` | | 2 a 120 |
| `contact_name` | `varchar(120)` | sí | |
| `phone` | `varchar(30)` | sí | |
| `email` | `varchar(254)` | sí | Correo válido, en minúsculas |
| `address` | `varchar(250)` | sí | |
| `notes` | `varchar(1000)` | sí | |
| `created_at` | `timestamptz` | | |

### `purchase_orders`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `supplier_id` | `uuid` FK → `suppliers` (restrict) | | Índice |
| `status` | `varchar(20)` | | `pendiente`, `recibida` o `cancelada` (`CHECK`) |
| `notes` | `varchar(1000)` | sí | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `created_at` | `timestamptz` | | Índice |
| `received_at` | `timestamptz` | sí | Se fija al recibir |

### `purchase_order_lines`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | No se expone |
| `purchase_order_id` | `uuid` FK → `purchase_orders` (cascade) | | |
| `position` | `integer` | | Orden de la línea en la orden (0, 1, 2...) |
| `item_id` | `uuid` FK → `inventory_items` (restrict) | | |
| `quantity` | `integer` | | ≥ 1 |
| `unit_cost` | `numeric(10,2)` | | ≥ 0 |
| `expiration_date` | `date` | sí | Vencimiento del lote que se crea al recibir |

### `sterilization_cycles`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `performed_at` | `date` | | No futura. Índice. |
| `result` | `varchar(20)` | | `aprobado` o `fallido` (`CHECK`) |
| `responsible_professional_id` | `uuid` FK → `professionals` (restrict) | | Profesional existente y activo (lo valida la API) |
| `notes` | `varchar(1000)` | sí | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `created_at` | `timestamptz` | | |

### `sterilization_cycle_items`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `cycle_id` | `uuid` FK → `sterilization_cycles` (cascade) | | PK compuesta `(cycle_id, item_id)` |
| `item_id` | `uuid` FK → `inventory_items` (restrict) | | Solo insumos `instrumental` (lo valida la API) |

## 8. Módulo `patients`

### `patients`

Baja lógica: un paciente nunca se borra, porque tiene citas, tratamientos, historia y pagos. Los textos opcionales se guardan como `""`.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `record_number` | `integer` | | N.° de historia clínica. Lo asigna la secuencia `patient_record_number_seq` (`DEFAULT nextval(...)`). Único. La API lo muestra como `HC-000123`. |
| `first_name`, `last_name` | `varchar(80)` | | 2 a 80 |
| `document_id` | `varchar(20)` | | Cédula o pasaporte. Índice **no único**: los datos que se importarán tienen cédulas repetidas. La API rechaza repetidas entre pacientes activos. |
| `document_type` | `varchar(10)` | | `cedula`, `pasaporte`, `otro` o `''` sin indicar (`CHECK`). Con `cedula` la API valida el dígito verificador. |
| `birth_date` | `date` | sí | Obligatoria en la API; nulable solo para datos importados con fechas imposibles |
| `gender` | `varchar(10)` | | `femenino`, `masculino`, `otro` (`CHECK`) |
| `marital_status` | `varchar(15)` | | `""` o 5 opciones (`CHECK`) |
| `occupation`, `company` | `varchar(120)` | | |
| `nationality` | `varchar(60)` | | |
| `phone` | `varchar(30)` | | Opcional (`''`); si hay, al menos 7 dígitos |
| `email` | `varchar(254)` | | En minúsculas, o `""` |
| `address` | `varchar(250)` | | |
| `city` | `varchar(120)` | | |
| `notes` | `varchar(2000)` | | |
| `notifications_enabled` | `boolean` | | `true` por defecto |
| `notifications_consent_at` | `timestamptz` | sí | Cuándo se marcó `notifications_enabled` (consentimiento para avisos por WhatsApp o correo, MSG-03). Lo pone la API al crear o al marcarla; se borra al desmarcarla. Null en los pacientes anteriores. |
| `emergency_contact_name` / `_relationship` / `_phone` | `varchar(120)` / `(60)` / `(30)` | | |
| `insurance_provider`, `insurance_policy` | `varchar(120)`, `varchar(60)` | | |
| `consent_signed` | `boolean` | | |
| `treatment_status` | `varchar(20)` | | `activo`, `en seguimiento`, `pendiente`, `inactivo` (`CHECK`) |
| `last_visit_at` | `date` | sí | Manual por ahora |
| `created_at` | `timestamptz` | | Índice (orden de la lista) |
| `updated_at` | `timestamptz` | sí | |
| `created_by_user_id`, `updated_by_user_id` | `uuid` FK → `users` (set null) | sí | Auditoría |
| `deleted_at` | `timestamptz` | sí | Baja lógica. Índice. |
| `deleted_by_user_id` | `uuid` FK → `users` (set null) | sí | |

**Búsqueda sin tildes:** la extensión `unaccent` de PostgreSQL (`TextSearch.Unaccent` en el código) permite que "perez" encuentre "Pérez".

## 9. Módulo `appointments`

Agenda: catálogos (que no se borran, se desactivan con `active = false`), citas y bloqueos de horario.

### `professionals`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `name` | `varchar(120)` | | 3 a 120, con el título ("Dra. Carla Ríos"). Índice. |
| `specialty` | `varchar(250)` | | **Texto calculado** de sus especialidades (`professional_specialties`): los nombres en orden alfabético, unidos con " · ". Se recalcula al guardar el profesional y al renombrar una especialidad. Se conserva para que la agenda, los reportes y la historia sigan mostrándolo sin unir tablas. |
| `registration_number` | `varchar(40)` | | Registro MSP / Senescyt; `""` si no se registró |
| `professional_type_id` | `uuid` FK → `professional_types` (restrict) | sí | Su tipo (§ 10). Índice. |
| `status` | `varchar(10)` | | `ACTIVE` (por defecto), `INACTIVE` o `RETIRED` (`ck_professionals_status`). Retirado es inactivo para todo, con otra etiqueta, y se puede revertir. Vacaciones y permisos **no son un estado**: son periodos (`professional_absences`). |
| `active` | `boolean` | | **Generada**: `status = 'ACTIVE'`. Un profesional inactivo o retirado no recibe citas. |
| `created_at` | `timestamptz` | | |

La persona y su cuenta están en `staff_members.professional_id` (único: un profesional es de una sola clínica). La API calcula además `effectiveStatus`: `INACTIVE` o `RETIRED` si es su estado; si no, `VACATION` o `LEAVE` cuando hoy (hora de la clínica) cae dentro de un periodo; si no, `ACTIVE`.

### `rooms`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `name` | `varchar(60)` | | 2 a 60. Índice único entre los activos (`WHERE active`). |
| `active` | `boolean` | | |
| `created_at` | `timestamptz` | | |

### `appointments`

Las horas van en UTC; la API convierte desde y hacia la hora de la clínica.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `patient_id` | `uuid` FK → `patients` (restrict) | | Índice `(patient_id, start)` |
| `professional_id` | `uuid` FK → `professionals` (restrict) | | Índice `(professional_id, start)` |
| `treatment_id` | `uuid` FK → `treatments` (restrict) | sí | |
| `room_id` | `uuid` FK → `rooms` (restrict) | sí | Índice `(room_id, start)` |
| `start`, `end` | `timestamptz` | | `CHECK (end > start)`. Índice `start`. |
| `status` | `varchar(15)` | | `programada`, `confirmada`, `cancelada`, `completada`, `no_asistio` (`CHECK`) |
| `notes` | `varchar(1000)` | sí | |
| `created_at`, `updated_at` | `timestamptz` | `updated_at` sí | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `status_changed_at` | `timestamptz` | sí | Último cambio de estado |
| `status_changed_by_user_id` | `uuid` FK → `users` (set null) | sí | |

### `schedule_blocks`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `professional_id` | `uuid` FK → `professionals` (restrict) | sí | |
| `room_id` | `uuid` FK → `rooms` (restrict) | sí | `CHECK`: al menos uno de los dos |
| `start`, `end` | `timestamptz` | | `CHECK (end > start)`. Índice `start`. |
| `reason` | `varchar(300)` | | |
| `created_at` | `timestamptz` | | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |

`rooms`, `appointments` y `schedule_blocks` tienen `branch_id` (§ 3.1): el nombre del consultorio es único entre los activos **de su sede**.

**Sin choques de horario:** lo garantiza la API (`AvailabilityService`), no la base, porque el choque puede ser con otra tabla (un bloqueo). Para que dos peticiones simultáneas no pasen las dos, toma un candado de PostgreSQL (`pg_advisory_xact_lock`) por profesional y por consultorio durante la transacción.

## 10. Módulo `staff` (personal)

La **persona** del personal, con su cuenta y su profesional; los catálogos de tipos y especialidades; y las vacaciones y permisos de los profesionales.

### `staff_members` (ficha del personal)

Una fila por persona **y clínica** (§ 3.1). Se vincula con su cuenta (0 o 1) y con su profesional (0 o 1), y tiene al menos uno de los dos. Una cuenta y el profesional vinculado a ella son la misma persona: al vincularlos, queda la ficha de la cuenta, con lo que le faltaba (documento, teléfono) y las sedes de las dos; al desvincularlos, el profesional recibe una ficha nueva con los mismos nombres (el documento no se copia, porque es único). Lo resuelve `StaffPeople.ReconcileAsync`, desde `/users`, `/professionals` o los seeders. Es el vínculo de la persona con cada clínica (§ 3.1).

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `institution_id` | `uuid` FK → `institutions` (restrict) | | |
| `user_id` | `uuid` FK → `users` (restrict) | sí | Único por clínica cuando no es `null` (`(institution_id, user_id)`): una ficha por persona y clínica |
| `professional_id` | `uuid` FK → `professionals` (restrict) | sí | Único cuando no es `null` |
| `role` | `varchar(20)` | | **Rol base en esta clínica**: `admin`, `recepcion`, `medico` o `inventario` (`ck_staff_members_role`). Lo que la persona puede usar lo deciden sus roles de acceso; el rol base queda para las restricciones finas (por ejemplo, dar de baja pacientes, o las escrituras del inventario: `Roles.GestionInventario`). Las fichas de un profesional sin cuenta tienen `medico`. |
| `status` | `varchar(10)` | | `active` o `inactive` (`ck_staff_members_status`): dar de baja a alguien **en esta clínica** |
| `scope` | `varchar(10)` | | `clinica` (por defecto) o `sedes` (`ck_staff_members_scope`): el alcance (§ 3.1). El administrador, siempre `clinica` (`ck_staff_members_admin_scope`). |
| `last_selected_at` | `timestamptz` | sí | Última vez que entró a esta clínica: ordena la lista para elegir |
| `first_name`, `last_name` | `varchar(80)` | | Obligatorios. Al cambiarlos, `users.name` y `professionals.name` pasan a "Nombres Apellidos" (esos siguen siendo el nombre que se muestra; el título "Dra." va en Mi perfil). |
| `document_type` | `varchar(12)` | | `cedula`, `pasaporte`, `extranjero`, `ruc` u `otro` (`ck_staff_members_document_type`; la API usa `otro` por defecto) |
| `document_number` | `varchar(20)` | | Vacío si no se indicó. Único por clínica y tipo cuando no está vacío (`ix_staff_members_document`). La cédula se valida con el algoritmo del front (`EcuadorianCedula.cs`), solo si el documento cambió: un dato viejo no bloquea la ficha. |
| `phone` | `varchar(25)` | | Opcional, `^\+?[\d ()-]{7,20}$` |
| `created_at`, `updated_at` | `timestamptz` | | |

Además, el check `ck_staff_members_account_or_professional`: `user_id` o `professional_id` no es `null`.

### `staff_branch_assignments` (sedes asignadas)

`(staff_member_id, branch_id)` PK. `staff_member_id` FK → `staff_members` (cascade); `branch_id` FK → `institution_branches` (restrict): una sede con personal no se borra, se desactiva. Una sede inactiva no se asigna a una persona que no la tenía, pero la que ya estaba se conserva. Sin horario por sede.

### `professional_types` y `specialties` (catálogos)

Las dos tablas tienen las mismas columnas:

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `name` | `varchar(80)` | | |
| `normalized_name` | `varchar(80)` | | Índice único: el nombre no se repite sin distinguir mayúsculas ni tildes |
| `description` | `varchar(300)` | | |
| `active` | `boolean` | | No se borran: se desactivan. Lo inactivo no se asigna de nuevo, pero quien ya lo tiene lo conserva. |
| `created_at`, `updated_at` | `timestamptz` | | |

### `specialty_professional_types` (tipos compatibles)

`(specialty_id, professional_type_id)` PK. `specialty_id` FK → `specialties` (cascade); `professional_type_id` FK → `professional_types` (restrict). Qué tipos de profesional usan la especialidad. **Sin filas, sirve para cualquiera.** Una especialidad con tipos solo se asigna a un profesional de uno de esos tipos (la regla `specialtySelectionError` del front). Un tipo inactivo no se agrega como compatible.

### `professional_specialties`

`(professional_id, specialty_id)` PK. `professional_id` FK → `professionals` (cascade); `specialty_id` FK → `specialties` (restrict). Un profesional tiene al menos una. De aquí sale el texto `professionals.specialty`.

### `professional_absences` (vacaciones y permisos)

Un periodo en que el profesional no atiende. El estado "de vacaciones hoy" se calcula con estos periodos (`effectiveStatus`), así que no hace falta una tarea que cambie estados al terminar.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `professional_id` | `uuid` FK → `professionals` (cascade) | | Índice `(professional_id, start_date)` |
| `type` | `varchar(10)` | | `VACATION` o `LEAVE` (`ck_professional_absences_type`) |
| `start_date`, `end_date` | `date` | | Inclusivas, en hora de la clínica. `end_date >= start_date` (`ck_professional_absences_dates`). Dos periodos del mismo profesional no se cruzan: se valida en el código, con un candado por profesional (sin `EXCLUDE`, para no depender de `btree_gist`). |
| `note` | `varchar(300)` | | |
| `created_at` | `timestamptz` | | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |

**En la agenda:** no se crea una cita, ni se mueve a otro profesional u otro día, si el profesional está ausente esa fecha (`409`). Las citas que ya estaban dentro de un periodo nuevo **no se cancelan solas**: al guardar el periodo, la API dice cuántas hay.

## 11. Módulo `clinical-history`

Las secciones anidadas del formulario van en columnas `jsonb` (una por sección), guardadas con `HasJsonbConversion()` (`Common/JsonbConversion.cs`) y validadas por la API con las reglas de los esquemas Zod. Lo que se busca, filtra u ordena va en columnas normales.

### `clinical_records` (una por paciente)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `patient_id` | `uuid` PK, FK → `patients` (restrict) | | |
| `revision` | `integer` | | Concurrencia optimista (token de EF Core) |
| `chart` | `jsonb` | sí | Odontograma y periodontograma tal como los exporta la librería; no se valida por dentro |
| `medical_background`, `allergies_and_medication`, `habits`, `dental_background`, `periodontal_background`, `plan`, `data_consent`, `truth_declaration`, `exam_requests` | `jsonb` | | Una sección cada una |
| `created_at`, `updated_at` | `timestamptz` | | |
| `updated_by_user_id` | `uuid` FK → `users` (set null) | sí | |

### `clinical_record_versions` (inmutable)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `patient_id` | `uuid` FK → `clinical_records` (restrict) | | Único `(patient_id, revision)` |
| `revision` | `integer` | | La revisión que se reemplazó |
| `data` | `jsonb` | sí | La historia completa en esa revisión (con la forma de la respuesta de la API) |
| `saved_by_user_id` | `uuid` FK → `users` (set null) | sí | Quién había guardado esa versión |
| `saved_at` | `timestamptz` | | Cuándo |

### `clinical_encounters` (inmutable)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | Lo genera el frontend (idempotencia) |
| `patient_id` | `uuid` FK → `patients` (restrict) | | Índice `(patient_id, date)` |
| `date` | `date` | | No futura. Índice. |
| `professional_id` | `uuid` FK → `professionals` (restrict) | | Índice |
| `legacy_professional_name` | `varchar(120)` | sí | Solo para atenciones importadas |
| `appointment_id` | `uuid` FK → `appointments` (restrict) | sí | Único cuando no es `null`: una cita, una atención |
| `reason`, `present_illness` | `varchar(500)`, `varchar(2000)` | | |
| `asa` | `varchar(3)` | | `''`, `I` a `IV` (`CHECK`) |
| `vitals`, `risk_assessment`, `extraoral_exam`, `intraoral_exam`, `pain`, `caries_risk`, `periodontal_risk`, `diagnoses`, `prognosis`, `periodontal_diagnosis`, `maintenance_interval`, `requested_exams`, `performed_treatments` | `jsonb` | | Una sección cada una |
| `chart_snapshot`, `clinical_snapshot` | `jsonb` | sí | Copias del odontograma y de las alertas al guardar |
| `diagnosis_summary` | `text` | | Diagnósticos unidos por " · ", para buscar. No se expone. |
| `procedures`, `evolution`, `notes` | `varchar(4000)` | | |
| `materials`, `exam_findings` | `varchar(1000)` | | |
| `next_visit` | `date` | sí | |
| `created_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `created_at` | `timestamptz` | | |

### `encounter_notes` (inmutable)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `encounter_id` | `uuid` FK → `clinical_encounters` (restrict) | | |
| `text` | `varchar(4000)` | | Mínimo 10 |
| `author_user_id` | `uuid` FK → `users` (set null) | sí | |
| `author_name` | `varchar(120)` | | Copia del nombre al firmar |
| `created_at` | `timestamptz` | | |

### `clinical_attachments`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `patient_id` | `uuid` FK → `patients` (restrict) | | Índice |
| `alias` | `varchar(255)` | | Nombre con que lo subió el usuario (`name` en la API) |
| `kind` | `varchar(30)` | | 12 tipos (`CHECK`) |
| `mime` | `varchar(50)` | | JPG, PNG, WebP o PDF (`CHECK`); lo decide el servidor por los primeros bytes |
| `size` | `bigint` | | 1 byte a 20 MB (`CHECK`) |
| `storage_path` | `varchar(200)` | | `{patientId}/{id}.{ext}`, relativo a `Attachments:RootPath`. No se expone. |
| `linked_at` | `timestamptz` | sí | `null` = nunca se guardó en una historia (se borra a las 24 h) |
| `removed_at` | `timestamptz` | sí | Se quitó de la historia; el archivo se conserva |
| `purged_at` | `timestamptz` | sí | El protocolo de conservación borró el archivo (apagado por defecto); la fila queda |
| `uploaded_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `created_at` | `timestamptz` | | Índice `(linked_at, created_at)` para la limpieza |
| `digest` | `varchar(64)` | sí | SHA-256 (hex) del archivo, calculado por el servidor. Índice `(patient_id, digest)`: detecta originales repetidos. |
| `metadata_version` | `integer` | | 0 = sin metadatos del archivo clínico; sube con cada edición o archivado (concurrencia optimista) |
| `display_name`, `clinical_type` | `varchar(200)`, `varchar(40)` | | Nombre visible y tipo clínico (los de `ArchiveKeys.ClinicalTypes`); `''` sin metadatos |
| `study_date` | `date` | sí | Fecha del estudio |
| `category_id` | `uuid` FK → `archive_categories` (set null) | sí | |
| `professional_id` | `uuid` FK → `professionals` (set null) | sí | |
| `encounter_id` | `uuid` FK → `clinical_encounters` (set null) | sí | Debe ser una atención del paciente |
| `treatment_assignment_id` | `uuid` FK → `treatment_assignments` (set null) | sí | Tratamiento realizado del paciente (`treatmentId` en la API) |
| `exam_request_id` | `varchar(60)` | sí | Examen solicitado de la historia cuyo resultado es este archivo; no se reasigna |
| `zone`, `notes` | `varchar(150)`, `varchar(3000)` | | |
| `metadata_updated_at`, `archived_at` | `timestamptz` | sí | `archived_at`: archivado (sigue en la historia; la vista lo oculta) |

**Archivos:** en `Attachments:RootPath` (producción: `/var/lib/clinicapp/attachments`, incluida en los respaldos; desarrollo: `App_Data/attachments`, ignorada por git). La tarea `AttachmentCleanupService` corre cada hora.

### `archive_categories` y `archive_tags` (catálogo del archivo clínico)

| Tabla | Columnas |
|---|---|
| `archive_categories` | `id uuid` PK, `name varchar(60)`, `description varchar(300)`, `color varchar(20)` (`neutral`, `cyan`, `violet`, `amber`, `green`; `CHECK`), `archived_at`, `version integer`, `created_at`, `updated_at` |
| `archive_tags` | `id uuid` PK, `name varchar(40)`, `version integer`, `created_at`, `updated_at` |

Los nombres no se repiten sin tildes ni mayúsculas: lo controla la API, con un candado de PostgreSQL (`archive-catalog`). Nada se borra; las categorías se archivan.

### `clinical_attachment_tags`

`(attachment_id, tag_id)` PK; `attachment_id` FK → `clinical_attachments` (cascade), `tag_id` FK → `archive_tags` (cascade), `position integer` (orden en que se eligieron).

### `clinical_attachment_audit`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `attachment_id` | `uuid` FK → `clinical_attachments` (cascade) | | Índice `(attachment_id, at)` |
| `action` | `varchar(20)` | | `adjuntar`, `editar`, `archivar`, `restaurar` (`CHECK`) |
| `fields` | `text[]` | | Campos que cambiaron (nombres del JSON) |
| `actor_user_id` | `uuid` FK → `users` (set null) | sí | |
| `actor_name` | `varchar(120)` | | Nombre del usuario en ese momento |
| `at` | `timestamptz` | | |

## 12. Módulo `institution`

### `institutions` (una fila por clínica)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | UUID v7. Ninguna clínica tiene id fijo: una base recién migrada no tiene clínicas, y todas se crean con `InstitutionProvisioning` (PL-00). |
| `slug` | `varchar(60)` | | El **código** de la clínica (solicitudes de acceso). Único; minúsculas, números y guiones (`CHECK`). La de desarrollo y la de las pruebas, `demo`. |
| `time_zone` | `varchar(60)` | | Zona horaria IANA de la clínica: define "hoy" y las horas. La API la valida al guardar. |
| `active` | `boolean` | | Con `false`, nadie entra a esa clínica |
| `next_record_number` | `integer` | | Próximo N.° de historia de la clínica (`CHECK >= 1`) |
| `created_at` | `timestamptz` | | |
| `name` | `varchar(160)` | | Nombre comercial. Con varias clínicas activas, `GET /institution/public` lo devuelve vacío. |
| `subtitle` | `varchar(120)` | | Texto debajo del nombre (login y barra lateral); `''` si no hay |
| `legal_name` | `varchar(200)` | | Razón social |
| `ruc` | `varchar(13)` | | 13 dígitos o `''` (`CHECK`) |
| `phone`, `email`, `address`, `website` | `varchar(30)`, `(254)`, `(250)`, `(200)` | | |
| `logo_text` | `varchar(10)` | | Iniciales que se muestran sin imagen |
| `logo_image` | `text` | sí | Data URL PNG, JPG o WebP de hasta ~500 KB |
| `notes`, `hours` | `varchar(1000)`, `varchar(500)` | | |
| `updated_at` | `timestamptz` | | |
| `updated_by_user_id` | `uuid` FK → `users` (set null) | sí | |

### `institution_branches`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | UUID v7 que genera el servidor |
| `institution_id` | `uuid` FK → `institutions` (cascade) | | |
| `position` | `integer` | | Orden en la pantalla. La API muestra "Sede N" (N = lugar en la lista) si `name` está vacío. |
| `name`, `address`, `phone`, `hours` | `varchar(120)`, `(250)`, `(30)`, `(500)` | | |
| `is_main` | `boolean` | | Índice único parcial `WHERE is_main`: como máximo una principal |
| `active` | `boolean` | | Por defecto `true`. Una sede inactiva conserva su personal, sus citas y su historial, pero no se asigna a personas nuevas. Se cambia con su propio endpoint, no al guardar el perfil. **La principal no puede estar inactiva** (`ck_institution_branches_main_active`: `active OR NOT is_main`). |

Una sede con personal asignado no se borra (`staff_branch_assignments`, restrict): la API responde `409` y pide desactivarla.

## 12.1 Módulo `legal` (textos legales, PL-03)

Los términos de uso y la política de privacidad, con todo su histórico. Según la LOPDP, cada clínica es la responsable de los datos de sus pacientes y VALO la encargada del tratamiento. ⚖️ **El texto lo escribe VALO con su asesoría legal**; la app lo guarda limpio, lo versiona, lo muestra y registra quién aceptó qué versión.

### `legal_documents` (global, una fila por versión)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | UUID v7 |
| `kind` | `varchar(40)` | | `terminos_uso` o `politica_privacidad` (`CHECK`) |
| `version` | `varchar(40)` | | Texto libre (`1.0`, `2027-01`). **Único por tipo.** |
| `title` | `varchar(200)` | | |
| `content_html` | `text` | | El HTML **ya limpio** (`LegalHtml`), hasta 500 000 caracteres |
| `change_summary` | `varchar(2000)` | | Qué cambió; va en el aviso. Vacío en la primera; obligatorio al publicar las siguientes. |
| `effective_from` | `date` | | Desde qué día rige, en la zona de `Clinic:DefaultTimeZone` |
| `notice_mode` | `varchar(40)` | sí | `solo_aviso` o `requiere_aceptacion` (`CHECK`). ⚖️ Se elige al publicar cada versión nueva, sin valor por defecto. `null` en la primera de cada tipo. |
| `status` | `varchar(20)` | | `borrador`, `publicada` o `reemplazada` (`CHECK`). Si no es borrador, `published_at` es obligatorio (`CHECK`). |
| `created_at`, `updated_at` | `timestamptz` | | |
| `created_by_user_id`, `published_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `published_at` | `timestamptz` | sí | |

**Reglas:**
- **Una versión publicada no se edita ni se borra**: para cambiarla se publica otra. Un borrador sí.
- **Publicar** pasa la anterior del tipo a `reemplazada`. No puede regir antes de hoy ni antes que la última publicada. Dos publicaciones del mismo tipo no se cruzan (`pg_advisory_xact_lock` por tipo).
- **Rige** la última publicada con `effective_from` de hoy o antes (a igual fecha, la publicada después). Una con fecha futura queda **anunciada** y rige desde ese día; mientras tanto sigue rigiendo la anterior, aunque esté `reemplazada`.

**El HTML, sin XSS (`LegalHtml`, librería `HtmlSanitizer`).** Se muestra en páginas públicas, así que se limpia al guardarse con una lista de lo permitido:
- **etiquetas:** `h1`–`h4`, `p`, `br`, `ul`, `ol`, `li`, `strong`, `em`, `u`, `a`, `blockquote`, `table`, `thead`, `tbody`, `tr`, `th` y `td`;
- **atributos:** solo `href` en `a`, con `https:` o `mailto:` (si no, se quita el `href`); cada enlace sale con `target="_blank"` y `rel="noopener noreferrer"`;
- **lo demás se quita.** Una etiqueta no permitida deja su texto (un `div` o un `span` pegado desde un editor), salvo las de código o contenido incrustado (`script`, `style`, `iframe`, `svg`, `form`…), que se van con su contenido. Un texto que queda vacío no se guarda. El front lo vuelve a limpiar al mostrarlo.

### `legal_acceptances` (de cada clínica)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `institution_id` | `uuid` FK → `institutions` (restrict) | | La clínica que acepta. Filtro global. |
| `document_id` | `uuid` FK → `legal_documents` (restrict) | | **Único con la clínica**: una aceptación por clínica y versión. |
| `user_id` | `uuid` FK → `users` (restrict) | | El admin que aceptó en nombre de la clínica |
| `accepted_at` | `timestamptz` | | |

No se borra. **Acepta la clínica, por medio de su admin**; el resto del personal no acepta nada. Qué tiene que aceptar (`LegalRules.Requirements`), por tipo:
- **si nunca aceptó una versión de ese tipo** (la primera vez que entra su admin): la que rige, o la anunciada si todavía no rige ninguna;
- **si ya aceptó una:** la última, solo si alguna posterior a la aceptada se publicó como `requiere_aceptacion`.

Es **bloqueante** cuando ya rige: el front no deja seguir al admin hasta aceptarla. Antes, la puede aceptar desde el aviso. Con `solo_aviso`, seguir usando el servicio desde `effective_from` se entiende como aceptación (aceptación tácita). **El bloqueo lo hace el front**: la API registra la aceptación, pero no rechaza las demás peticiones de un admin con algo pendiente.

### `legal_notifications` (de cada clínica)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `institution_id` | `uuid` FK → `institutions` (restrict) | | Filtro global |
| `document_id` | `uuid` FK → `legal_documents` (restrict) | | **Único con la persona y la clínica** |
| `user_id` | `uuid` FK → `users` (cascade) | | El admin avisado |
| `created_at` | `timestamptz` | | |
| `seen_at` | `timestamptz` | sí | Cuándo cerró el aviso en la app (o aceptó la versión) |

**Al publicar una versión nueva** (no la primera de su tipo), se crea un aviso para cada admin activo de cada clínica activa. Cuando una clínica acepta por primera vez un tipo, su admin recibe también el aviso de las versiones posteriores ya anunciadas (al publicarlas, la clínica no tenía nada aceptado o no existía). En la app se muestra solo el aviso de la última versión de cada tipo. ⏸ El aviso por correo, al retomar los correos de la plataforma (P18).

## 13. Módulos `notifications` y `messaging` (servicio de mensajería)

El módulo `notifications` ya no tiene tablas: solo `GET /alerts`. La plantilla única (`notification_templates`) se reemplazó por `message_templates` (MSG-02).

**Servicio de mensajería (`messaging`).** Un solo servicio envía todos los mensajes de la aplicación: a los pacientes, los avisos de citas por WhatsApp y correo; al personal, la recuperación de contraseña y la invitación, solo por correo. Se armó con los planes MSG-01 (cola y correo), MSG-02 (plantillas) y MSG-03 (WhatsApp), del 2026-11-30 y 2026-12-01; se borraron al completarse y el detalle de cada decisión queda en el historial de git. Los endpoints y las reglas de envío están en [`endpoints-api.md`](./endpoints-api.md) § 12.

**Cómo está armado:**
- **Módulo, no microservicio:** `Modules/Messaging` dentro de la API (un VPS chico y cientos de mensajes al día), con una frontera estricta. El resto de la aplicación solo conoce `IMessagingService`, y **fuera de `Modules/Messaging` nadie lee ni escribe estas tablas**: las alertas y los reportes le piden los datos. Ningún otro módulo sabe qué canal ni qué proveedor se usa.
- **Una sola cola:** `outbound_messages` es la cola y el historial, también de los correos del personal (patrón *outbox*: el mensaje se guarda en la misma transacción que la cita, así no se pierde).
- **Canales intercambiables:** cada canal implementa `IMessageChannel`, con un proveedor real (`smtp`, `cloud`) y uno de desarrollo (`log`). El SMS ya no se usa: queda en el catálogo de canales solo por el historial.
- **De cada clínica** (MC-04): su WhatsApp (su app de Meta y su número) y su correo (el **de la plataforma**, con su nombre y "Responder a" su correo, o **su propio SMTP**) se configuran en la app y se guardan en `institution_email_settings` e `institution_whatsapp_settings`, con los secretos cifrados. El servidor solo tiene el correo de la plataforma (`Messaging:Email:*`), que usan los correos al personal (salen antes de elegir clínica), y el modo `log` de desarrollo, en el que nada sale de verdad. Cada mensaje se envía con la configuración de su clínica (`SendContext`). Una clínica sin WhatsApp manda sus avisos por correo; sin ningún canal, no los registra.
- **Ruta propia:** todo lo del servicio está bajo `/api/messaging/` (historial, plantillas, estado, prueba y webhook). Lo que queda fuera (`/api/auth/*`, `/api/users/*`, `/api/alerts`) es de los módulos que lo **usan**.
- **Todo queda guardado:** el contenido completo de cada mensaje, con su error si falló, también el de los correos con el enlace de contraseña (un solo uso, 60 min o 72 h; ningún endpoint ni pantalla muestra los correos del personal). Ninguna fila se borra: lo que ya no corresponde pasa a `descartada`.
- **Catálogos sin CRUD:** canales, variables y reglas de contingencia los llena la migración y cambian con otra migración.

| Pieza (`Modules/Messaging/`) | Qué hace |
|---|---|
| `IMessagingService` / `MessagingService` | Única entrada: elige el canal (con las reglas de contingencia), arma el texto y agrega la fila al `DbContext` de quien llama, que la guarda junto con su cambio. Da los fallidos y las plantillas con problemas a las alertas, y el conteo de enviados a los reportes. |
| `AppointmentMessages` | Los avisos que dispara la agenda (`IAppointmentEvents`): crear, reprogramar y cancelar. |
| `TemplateRenderer`, `TemplateVariables` | Reemplazan las variables del catálogo, validan las plantillas y calculan qué variables usa cada una. |
| `MessageDispatcher` | Tarea en segundo plano: recordatorios, envío, reintentos, contingencia `fallo_envio`, enlaces vencidos y sincronización diaria de las plantillas de WhatsApp. |
| `Channels/` | `EmailChannel` (MailKit) y `LogEmailChannel`; `WhatsAppChannel` (`WhatsAppClient`, API Cloud de Meta) y `LogWhatsAppChannel`. `ChannelException` dice si un error se reintenta. |
| `WhatsAppWebhook`, `WhatsAppTemplateSync` | Firma y estados del webhook; sincronización de plantillas con Meta. |
| `PhoneNumbers` | El celular en formato internacional, o `null` si no es un celular. |
| `ChannelSettingsProvider` | Los canales de la clínica de la sesión (`ClinicChannels`: el correo a sus pacientes, su cuenta de WhatsApp y el correo de la plataforma), leídos una vez por scope con los secretos descifrados solo en memoria. |
| `MessagingSettingsController` | `/api/messaging/settings`: la configuración de la clínica (módulo `administracion`). Comprueba la cuenta en Meta antes de guardarla. |
| `ChannelSettingsImport` | Al arrancar, copia una sola vez el WhatsApp que el servidor tenía en el `.env` antes de MC-04 a la clínica existente, cifrado. |
| `MessagingSettings` | `Messaging:*` del servidor: el despachador, el correo de la plataforma (la API no arranca con `smtp` sin sus datos), el modo `log`, la versión de la Graph API por defecto y el WhatsApp de antes (solo para la copia). |

**Separarlo en otro contenedor:** el despachador ya se puede apagar en la API (`Messaging:RunDispatcher = false`) y correr con la misma imagen contra la misma base (`FOR UPDATE SKIP LOCKED`), y nginx mandaría `/api/messaging/` al contenedor nuevo sin cambiar la URL del webhook. Lo que hoy lo ata al resto (se resuelve el día que se separe):
- el historial busca por nombre o cédula del paciente con un join a `patients`;
- al encolar, el servicio lee el paciente, el profesional, el consultorio, el tratamiento y la clínica para armar el texto. Separado, quien encola mandaría esos datos ya resueltos, y el historial guardaría el nombre y la cédula en la fila.

### `message_channels` (catálogo, sin CRUD)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `code` | `varchar(10)` PK | | `email`, `whatsapp`, `sms` |
| `name` | `varchar(40)` | | "Correo", "WhatsApp", "SMS" |
| `description` | `varchar(200)` | | Para qué se usa |
| `in_use` | `boolean` | | `false` en `sms`: ya no se usa, solo existe por el historial |
| `sort_order` | `integer` | | Orden en el front |

La llena la migración. Que un canal esté configurado lo dice la configuración de cada clínica, no esta tabla.

### `outbound_messages` (cola e historial; antes `notification_logs`)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `patient_id` | `uuid` FK → `patients` (restrict) | sí | Mensaje a un paciente. Check `ck_outbound_messages_recipient`: exactamente uno de `patient_id` y `user_id`. Índice. |
| `user_id` | `uuid` FK → `users` (restrict) | sí | Correo al personal (recuperación, invitación). Índice. |
| `appointment_id` | `uuid` FK → `appointments` (restrict) | sí | |
| `appointment_start` | `timestamptz` | sí | Hora de la cita cuando se armó el mensaje. Único `(appointment_id, type, appointment_start)` sin contar los `descartada` ni las copias por correo (`fallback_of_id`): el mismo aviso no se repite para la misma hora, y una cita reprogramada puede recibir otro recordatorio. |
| `type` | `varchar(25)` | | `confirmacion_cita`, `recordatorio_cita`, `reprogramacion_cita`, `cancelacion_cita`, `recuperacion_contrasena`, `invitacion` (`CHECK`) |
| `channel` | `varchar(10)` FK → `message_channels` (restrict) | | Índice |
| `status` | `varchar(10)` | | `pendiente` (en la cola), `enviada`, `entregada` y `leida` (WhatsApp, por el webhook; solo avanzan), `fallida`, `descartada` (la cita se canceló o se reprogramó antes del envío) (`CHECK`). Índice `(status, next_attempt_at)`: la cola. |
| `recipient` | `varchar(254)` | | Correo o teléfono usado. No se expone. |
| `template_id` | `uuid` FK → `message_templates` (restrict) | sí | La plantilla con la que se armó (MSG-02). Null en los mensajes anteriores. Índice. |
| `subject` | `varchar(200)` | sí | Asunto (correo) |
| `message` | `varchar(2000)` | | El texto completo, tal como salió. **Se guarda siempre**, también en los correos con enlace. En WhatsApp, el texto de Meta con los parámetros. |
| `parameters` | `jsonb` | sí | Solo WhatsApp: los valores de `{{1}}…{{n}}`, en orden (MSG-03) |
| `provider_template_name` | `varchar(100)` | sí | Solo WhatsApp: nombre de la plantilla en Meta al enviarse |
| `provider_template_language` | `varchar(10)` | sí | Solo WhatsApp: su idioma (`es`) |
| `delivered_at` | `timestamptz` | sí | WhatsApp: cuándo lo entregó Meta |
| `read_at` | `timestamptz` | sí | WhatsApp: cuándo lo leyó el paciente |
| `fallback_of_id` | `uuid` FK → `outbound_messages` (restrict) | sí | La copia por correo apunta al WhatsApp que falló (contingencia `fallo_envio`). Índice. |
| `contingency_rule_id` | `uuid` FK → `message_contingency_rules` (restrict) | sí | La regla que mandó este mensaje por correo. Índice. |
| `expires_at` | `timestamptz` | sí | Solo en los correos con enlace: si vence sin enviarse, queda `fallida` |
| `attempts` | `integer` | | Intentos hechos. Al tercero fallido, `fallida`. |
| `next_attempt_at` | `timestamptz` | | Cuándo se puede intentar: ahora al crearse, +1 y +5 minutos en los reintentos |
| `provider_message_id` | `varchar(128)` | sí | Id del proveedor (Message-ID del correo, `wamid` de WhatsApp). Único cuando no es null. |
| `error_code` | `varchar(20)` | sí | Código del proveedor (por ejemplo `550` de SMTP o `131026` de Meta) |
| `error` | `varchar(500)` | sí | Motivo de la falla, o por qué se descartó |
| `created_at` | `timestamptz` | | |
| `sent_at` | `timestamptz` | sí | Cuándo terminó (enviado, fallido o descartado). Índice (orden y filtro del historial). |

### `message_templates` (una por tipo y canal)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | Fijo en las iniciales (`…00e1` a `…00e6` las de correo, `…00f1` a `…00f4` las de WhatsApp) |
| `type` | `varchar(25)` | | Los 6 tipos de `outbound_messages` (`CHECK`) |
| `channel` | `varchar(10)` FK → `message_channels` (restrict) | | **Canal por el que se usa la plantilla.** Único `(type, channel)`. |
| `name` | `varchar(80)` | | Para el front: "Confirmación de cita · Correo" |
| `subject` | `varchar(150)` | sí | Asunto. Obligatorio en correo (check `ck_message_templates_subject`). |
| `body` | `varchar(2000)` | | Texto con variables (`[nombre del cliente]`…). En WhatsApp, el texto de Meta con `{{n}}` (lo trae la sincronización; antes, el sugerido). |
| `editable` | `boolean` | | `false` en las del personal (recuperación de contraseña, invitación): su texto cambia con una migración |
| `active` | `boolean` | | Una inactiva no se envía. Check `ck_message_templates_active`: `editable OR active` (las de solo lectura siempre activas). Check `ck_message_templates_whatsapp_active`: una de WhatsApp solo puede estar activa si `provider_status = 'aprobada'`. |
| `updated_at` | `timestamptz` | | |
| `updated_by_user_id` | `uuid` FK → `users` (set null) | sí | Índice |
| `provider_template_name` | `varchar(100)` | sí | Solo WhatsApp: nombre en Meta (minúsculas, números y `_`) |
| `provider_language` | `varchar(10)` | sí | Solo WhatsApp: idioma en Meta (`es`) |
| `provider_status` | `varchar(15)` | sí | Solo WhatsApp: `sin_configurar`, `pendiente`, `aprobada`, `rechazada`, `pausada`, `desactivada`, `no_coincide` (`CHECK`) |
| `provider_status_reason` | `varchar(300)` | sí | Motivo del rechazo, o qué no coincide |
| `provider_synced_at` | `timestamptz` | sí | Última sincronización con Meta |

Cada clínica recibe, al crearse (`InstitutionProvisioning`), su copia de las plantillas de `MessageTemplateSeed`, con ids propios: las 6 de correo (las 4 de citas y las 2 del personal) y las 4 de WhatsApp de los avisos de citas (MSG-03), inactivas y `sin_configurar`, con el nombre y el texto sugeridos para registrar en Meta. La migración no siembra plantillas (PL-00).

### `message_variables` (catálogo, sin CRUD)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `token` | `varchar(40)` PK | | Con corchetes: `[nombre del cliente]` |
| `label` | `varchar(60)` | | "Nombre del cliente" |
| `source` | `varchar(200)` | | De dónde sale el valor |
| `example` | `varchar(100)` | | Para la vista previa |
| `fallback` | `varchar(60)` | sí | Qué se envía si falta el dato ("la clínica", "por confirmar", `""`); null: el dato siempre existe |
| `scope` | `varchar(15)` | | `cita` (las 4 de citas), `reprogramacion` (solo el aviso de cambio), `personal` (las 2 del personal) o `todas` (`CHECK`) |
| `sort_order` | `integer` | | Orden en el editor |

La llena la migración con 13 variables. El servidor sabe resolver exactamente esas: una que no esté aquí (por ejemplo `[sede]`) no se puede guardar en una plantilla.

### `message_template_variables`

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `template_id` | `uuid` FK → `message_templates` (cascade) | | PK `(template_id, position)` |
| `position` | `integer` | | 1, 2, 3…: en correo, el orden en que aparecen en el asunto y el cuerpo (sin repetir); se recalcula al guardar. En WhatsApp será el `{{n}}`. |
| `variable_token` | `varchar(40)` FK → `message_variables` (restrict) | | Índice |

### `message_contingency_rules` (sin CRUD)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | Fijo en las iniciales (`…00c1` a `…00c3`) |
| `primary_channel` | `varchar(10)` FK → `message_channels` (restrict) | | Check: distinto de `fallback_channel` |
| `fallback_channel` | `varchar(10)` FK → `message_channels` (restrict) | | Índice |
| `trigger` | `varchar(25)` | | `fallo_envio`, `sin_destinatario` o `plantilla_no_disponible` (`CHECK`) |
| `message_type` | `varchar(25)` | sí | Null = todos los avisos de citas (`CHECK` con los tipos) |
| `description` | `varchar(200)` | | Para leerla en la base |
| `active` | `boolean` | | Una inactiva no se aplica |
| `created_at` | `timestamptz` | | |

Único `(primary_channel, trigger, message_type)` con `NULLS NOT DISTINCT`: una sola regla por caso. La migración crea tres, **WhatsApp → correo** para todos los tipos: `fallo_envio` (WhatsApp falló del todo), `sin_destinatario` (el paciente no tiene un celular válido) y `plantilla_no_disponible` (la plantilla de WhatsApp no está aprobada y activa).

### `institution_email_settings` (el correo de cada clínica)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `institution_id` | `uuid` PK, FK → `institutions` (cascade) | | Una por clínica. La migración y `InstitutionProvisioning` la crean en `plataforma`. |
| `mode` | `varchar(12)` | | `plataforma`, `smtp` o `apagado` (`CHECK`) |
| `smtp_host`, `smtp_port`, `smtp_username` | `varchar(200)`, `integer`, `varchar(200)` | | Con `smtp`. Puerto 1 a 65535 (`CHECK`): 465 con TLS directo; otro, STARTTLS. |
| `smtp_password_protected` | `text` | sí | Cifrada. Nunca se devuelve: la API dice si está y sus últimos 4 caracteres. |
| `from_address` | `varchar(254)` | | El remitente con `smtp` |
| `from_name` | `varchar(120)` | | Vacío: el nombre de la clínica |
| `reply_to` | `varchar(254)` | | "Responder a". Con `plataforma` y vacío, el correo del perfil de la clínica. |
| `updated_at` | `timestamptz` | | |
| `updated_by_user_id` | `uuid` FK → `users` (set null) | sí | |

### `institution_whatsapp_settings` (el WhatsApp de cada clínica)

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `institution_id` | `uuid` PK, FK → `institutions` (cascade) | | Sin fila, la clínica no tiene WhatsApp |
| `active` | `boolean` | | Apagado, los avisos salen por correo |
| `api_version` | `varchar(10)` | | La versión de la Graph API (`v25.0` por defecto, `Messaging:WhatsApp:ApiVersion`) |
| `phone_number_id`, `business_account_id` | `varchar(40)` | | Los ids del número y de la cuenta de WhatsApp Business (WABA). El número es único entre clínicas cuando no está vacío. |
| `access_token_protected`, `app_secret_protected`, `verify_token_protected` | `text` | sí | Cifrados: el token del usuario del sistema de Meta, la clave secreta de la app (firma del webhook) y el token de verificación (lo genera la app). |
| `webhook_key` | `varchar(40)` | | Único. La parte final de la URL del webhook de la clínica (`/api/messaging/webhooks/whatsapp/{clave}`), aleatoria. |
| `last_webhook_at` | `timestamptz` | sí | Último evento de Meta |
| `updated_at` | `timestamptz` | | |
| `updated_by_user_id` | `uuid` FK → `users` (set null) | sí | |

**Envío:** el mensaje se guarda `pendiente` en la transacción de quien lo pide (patrón *outbox*) y lo envía la tarea `MessageDispatcher`, en el momento (la despiertan `SavedChanges` y el interceptor de transacciones) o cada 10 s, **clínica por clínica**. Toma las pendientes de a una con `FOR UPDATE SKIP LOCKED` y las entrega al canal con la configuración de su clínica (`IMessageChannel`: `EmailChannel` por SMTP con MailKit o `LogEmailChannel` en desarrollo; `WhatsAppChannel` por la API Cloud de Meta o `LogWhatsAppChannel` en desarrollo); los correos al personal, con el de la plataforma. Un WhatsApp que falla del todo deja su copia por correo en la misma transacción. **Ninguna fila se borra.**

**El webhook:** cada clínica tiene su URL (`…/whatsapp/{clave}`), y la firma y el token de verificación se validan con los suyos; solo cambia sus mensajes. La URL sin clave valida con `Messaging:WhatsApp:AppSecret` y `VerifyToken` del servidor mientras estén (la de antes de MC-04).

## 14. Módulo `finance`

### `financial_payments`

Pagos de los pacientes por sus tratamientos. Un pago no se borra: se anula, con motivo.

| Columna | Tipo | Nulo | Reglas |
|---|---|---|---|
| `id` | `uuid` PK | | |
| `patient_id` | `uuid` FK → `patients` (restrict) | | Índice `(patient_id, treatment_id)` |
| `treatment_id` | `uuid` FK → `treatments` (restrict) | | El paciente debe tener ese tratamiento realizado (lo valida la API) |
| `date` | `date` | | No futura. Índice. |
| `amount` | `numeric(10,2)` | | `CHECK (amount > 0)`; no puede superar el saldo pendiente (lo valida la API) |
| `method` | `varchar(20)` | | 7 métodos (`CHECK`) |
| `reference`, `observations` | `varchar(100)`, `varchar(500)` | | |
| `status` | `varchar(10)` | | `registrado`, `anulado`, `reversado` (`CHECK`) |
| `void_reason` | `varchar(300)` | sí | Obligatorio al anular |
| `registered_by_user_id`, `voided_by_user_id` | `uuid` FK → `users` (set null) | sí | |
| `created_at`, `voided_at` | `timestamptz` | `voided_at` sí | |
| `branch_id` | `uuid` FK → `institution_branches` (restrict) | | Donde se cobró. Los cobros **no** se limitan por el alcance de sede: el saldo de un paciente tiene que cuadrar. |

**La cartera no tiene tabla propia:** se calcula al leer, agrupando `treatment_assignments.price` y `financial_payments.amount` por paciente + tratamiento (`FinanceCalculator`). Cuotas, seguros y factura electrónica (etapa B) tendrán sus tablas cuando se diseñe el ítem 8.

## 15. Migraciones aplicadas

| Migración | Crea |
|---|---|
| `20270102140300_Inicial` | **Todo el esquema** (las 51 tablas, con sus índices, checks y llaves foráneas), la extensión `unaccent` y los tres catálogos globales: `message_channels` (3 canales), `message_variables` (15 variables) y `message_contingency_rules` (3 reglas). **No crea ninguna clínica** ni nada de una clínica. |
| `20270102151518_CuentasDePlataforma` | PL-01: `platform_admins`; `refresh_tokens.institution_id` pasa a ser opcional (las sesiones de plataforma). Al bajarla, se borran antes las sesiones sin clínica. |
| `20270102154157_SegundoFactor` | PL-02: en `users`, `totp_secret`, `totp_enabled_at`, `totp_last_step`, `second_factor_pass_id` y `second_factor_failures`; la tabla `user_recovery_codes`. |
| `20270102195611_TextosLegales` | PL-03: `legal_documents`, `legal_acceptances` y `legal_notifications`. |

**La historia empieza en `Inicial` (PL-00, 2027-01-02).** Reemplazó a las 32 migraciones de noviembre y diciembre de 2026, que contaban cómo la app pasó de una clínica a varias y dejaban en toda base nueva una clínica `demo` con id fijo. Se comprobó que el esquema es el mismo, salvo los valores por defecto que esas migraciones ponían al agregar columnas a tablas con filas, y que el modelo no declara. Las 32 quedan en el historial de git (hasta el commit `2dc2d85`). Desde aquí, cada cambio del modelo es una migración nueva encima de `Inicial`.

**Las clínicas** se crean con `InstitutionProvisioning`: en desarrollo, `InstitutionSeeder` crea "ClinicApp Odontología" (`demo`) y "Clínica prueba" (`prueba`); en producción, por ahora, la de `Seed:InstitutionSlug`, y desde PL-05, la plataforma.

Para crear o actualizar la base local: `dotnet ef database update --project src/ClinicApp.Api` (desde `back/`). Antes de aplicar una migración nueva, se revisa su SQL con `dotnet ef migrations script <anterior> <nueva> --project src/ClinicApp.Api`.

**Llaves foráneas pendientes:** se agregarán con una migración cuando existan las tablas destino.

| Columna | Tabla destino | Módulo |
|---|---|---|
| `treatment_assignments.source_encounter_id` | `clinical_encounters` | `clinical-history` |

**Módulos sin tablas propias:**
- `reports`: calcula sobre las demás tablas (con `ReportQueries`), sin tablas propias. Lo pendiente de cada módulo está en [`backlog.md`](../backlog.md).

**Varias clínicas:** ver § 3.1. Lo que queda para después (el rol de plataforma, el cobro a las clínicas, las transferencias de stock entre sedes, la agenda del médico en todas sus clínicas y una dirección propia por clínica) está en [`backlog.md`](../backlog.md) § Multi-clínica.

## 16. Configuración

`appsettings.json` solo tiene valores no secretos. Los secretos y lo propio de cada entorno van en variables de entorno, con `__` en lugar de `:` (`Auth:SigningKey` → `Auth__SigningKey`). Si `ASPNETCORE_ENVIRONMENT` no está definida, .NET asume `Production`.

| Clave | Dónde | Valor |
|---|---|---|
| `ConnectionStrings:Default` | Desarrollo: `appsettings.Development.json`. Producción: variable de entorno. | Cadena de conexión de PostgreSQL |
| `Auth:Issuer`, `Auth:Audience` | `appsettings.json` | `clinicapp` |
| `Auth:AccessTokenMinutes`, `Auth:RefreshTokenDays`, `Auth:SessionRefreshHours`, `Auth:PasswordResetMinutes`, `Auth:InvitationHours` | `appsettings.json` | 15, 7 días, 12 horas, 60, 72 |
| `Auth:SigningKey` | Desarrollo: `appsettings.Development.json`. Producción: variable de entorno. | Al menos 32 caracteres. La API no arranca sin ella. |
| `Auth:FrontendBaseUrl` | Igual que la anterior | URL del frontend, para armar el enlace de recuperación de contraseña |
| `Cors:AllowedOrigins` | `appsettings*.json` | Orígenes del frontend (con cookies: `AllowCredentials`). El origen de `Platform:BaseUrl` se suma solo. |
| `Platform:BaseUrl` | Desarrollo: `http://localhost:5174`. Producción: `PLATFORM_URL`. | La dirección de la plataforma (PL-01): sus enlaces, CORS y el único host por el que una petición puede ser de la plataforma. Vacía: no hay plataforma. |
| `Platform:Enabled` | Producción: `PLATFORM_ENABLED` (`true`) | `false` apaga en la API el login, la renovación y los endpoints de la plataforma (`404`) |
| `Platform:DefaultSurface` | `appsettings.json`: `clinicas`; desarrollo: `auto` | Cómo se decide la superficie (ver § 5, `platform_admins`) |
| `Platform:RequireSecondFactor` | `appsettings.json`: `true`; desarrollo: `false` | PL-02: el segundo factor obligatorio. **Fuera de desarrollo es siempre `true`**, aunque la configuración diga otra cosa. |
| `Auth:SecondFactorTokenMinutes` | `appsettings.json` (por defecto 5) | Vida del pase entre la contraseña y el código |
| `Seed:AdminEmail`, `Seed:AdminPassword`, `Seed:AdminName` | Variable de entorno, solo la primera vez | Administrador inicial |
| `Seed:InstitutionName`, `Seed:InstitutionSlug`, `Seed:InstitutionTimeZone` | Variable de entorno | La clínica: se crea si ese código no existe. El administrador inicial queda en ella. |
| `ASPNETCORE_URLS`, `AllowedHosts` | Variable de entorno en producción | `http://127.0.0.1:5000`, el dominio |
| `Clinic:DefaultTimeZone` | `appsettings.json` | Zona horaria IANA por defecto (`America/Guayaquil`): la de las clínicas nuevas y la que se usa sin clínica. Cada clínica tiene la suya (`institutions.time_zone`). Un nombre inválido detiene el arranque. |
| `Attachments:RootPath` | `appsettings.json` (vacío = `App_Data/attachments`); en producción, `Attachments__RootPath=/var/lib/clinicapp/attachments` | Carpeta de los adjuntos. **Debe estar en los respaldos.** |
| `Attachments:OrphanHours`, `Attachments:CleanupIntervalMinutes` | `appsettings.json` | 24 y 60: los adjuntos nunca guardados se borran a las 24 h; la tarea corre cada hora |
| `Attachments:Retention:RemovedDays`, `Attachments:Retention:DryRun` | `appsettings.json` | Vacío y `true`: el protocolo de conservación está apagado. Ver `backlog.md` § `clinical-history`. |
| `Messaging:Email:Provider` | Desarrollo: `log`. Producción: `EMAIL_PROVIDER` del `.env` (vacío o `smtp`). | El **correo de la plataforma** (MC-04): los correos al personal y las clínicas que eligen "correo de la plataforma". Vacío: no hay. `log`: ningún correo sale de verdad, de ninguna clínica (solo su contenido en el log, en desarrollo). `smtp` envía. Un valor desconocido detiene el arranque. |
| `Messaging:Email:Host`, `Port`, `FromAddress`, `FromName` | Producción: `SMTP_HOST`, `SMTP_PORT` (587), `EMAIL_FROM_ADDRESS`, `EMAIL_FROM_NAME` | Servidor SMTP y remitente de la plataforma. Sin `FromName`, el nombre de la clínica de cada mensaje. |
| `Messaging:Email:Username`, `Messaging:Email:Password` | Producción: `SMTP_USERNAME`, `SMTP_PASSWORD` (secretos) | Con `smtp`, la API no arranca si falta alguno de estos, el host o el remitente. |
| `Messaging:ReminderHoursBefore`, `Messaging:DispatchIntervalSeconds`, `Messaging:RetryDelaysMinutes` | `appsettings.json` | 24, 10 y `[1, 5]` (3 intentos) |
| `Messaging:RunDispatcher` | `appsettings.json` | `true`. `false` apaga el despachador en ese proceso, para correrlo en otro contenedor contra la misma base. |
| `Messaging:WhatsApp:Provider` | Desarrollo: `log` | `log`: ningún WhatsApp sale de verdad, de ninguna clínica. Otro valor (`cloud` o vacío): cada clínica envía con su cuenta. |
| `Messaging:WhatsApp:ApiVersion`, `Language` | `appsettings.json` | `v25.0` (la versión por defecto de las clínicas) y `es` |
| `Messaging:WhatsApp:PhoneNumberId`, `BusinessAccountId`, `AccessToken`, `AppSecret`, `VerifyToken` | Obsoletos (`WHATSAPP_*`) | El WhatsApp de antes de MC-04: se copia una vez a la clínica existente, y el secreto y el token sirven para la URL del webhook sin clave mientras estén |
| `DataProtection:KeysPath` | Producción: `/app/data/keys` (volumen `clinicapp-keys`, `docker-compose.yml`) | Las llaves que cifran los secretos de la mensajería. **Debe estar en los respaldos.** Vacía (desarrollo): la carpeta por defecto del usuario. |

Los logs de consola incluyen el `TraceId` de cada petición (formato `simple` con scopes), el mismo que devuelven las respuestas de error.
