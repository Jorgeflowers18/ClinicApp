# ADM-04 — Catálogos de tipos de profesionales y especialidades

- **Responsable:** Jorge Flores
- **Orden:** 4 de [`ADM-00-indice.md`](./ADM-00-indice.md).
- **Estado:** ✅ aprobado e implementado el 2026-11-29 (back y front). Ver § 8.
- **Depende de:** nada. La asignación a cada profesional se hace en ADM-05.
- **Sección del front:** Administración → Especialidades (`saas/components/specialties.tsx`) y Tipos de profesionales (`access-catalog-management.tsx`, `kind="type"`). También el selector de especialidades del perfil profesional (`specialty-selection.tsx`).

## 1. Qué se resuelve

- **Los dos catálogos viven en el navegador** (`demoStaffAdapter.saveSpecialty`, `catalogService.saveType`).
- **En la API, la especialidad es un texto libre** en `professionals.specialty` (hasta 80 caracteres). Para varias especialidades, el front las une con " · " en ese texto y avisa *"La API actual admite hasta 80 caracteres"*.
- Las especialidades que ya existen como texto aparecen en el front como "Especialidad existente en la API; pendiente de clasificar" (`specialty-catalog.ts`).

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| E1 | Especialidad del profesional | Pasa a ser una **relación de muchos a muchos** (`professional_specialties`). La columna `professionals.specialty` **se conserva como texto calculado**: los nombres unidos con " · ", recalculados al guardar. Así `ProfessionalDto.specialty`, la agenda, los reportes y la historia siguen funcionando sin cambios. Su largo sube a 250. |
| E2 | Textos existentes | La migración separa cada `professionals.specialty` por " · ", crea una especialidad por nombre distinto (sin distinguir mayúsculas ni acentos) y la vincula. Quedan **sin clasificar**, sin tipos compatibles. |
| E3 | Nombres únicos | Sin distinguir mayúsculas ni acentos. Columna `normalized_name` con índice único, calculada en C# igual que `normalizedCatalogName` del front. No hace falta la extensión `unaccent`. |
| E4 | Tipos compatibles | Una especialidad puede indicar qué tipos de profesional la usan (`specialty_professional_types`). Sin tipos, sirve para cualquiera. Lo valida ADM-05 al asignar: es la regla `specialtySelectionError` del front. |
| E5 | Borrar | **No se borra: se desactiva.** Un elemento inactivo no se ofrece para asignaciones nuevas, pero los profesionales que ya lo tienen lo conservan. |
| E6 | Tipo de profesional | Columna `professionals.professional_type_id` (opcional, FK `RESTRICT`). Se asigna en ADM-05. |
| E7 | Quién | Ver: cualquier sesión (los usa el perfil profesional y los filtros del directorio). Crear y editar: módulo `administracion` (ADM-03; hasta entonces, admin). |

## 3. Modelo de datos

**`professional_types`:** `id` (UUID v7), `name` `varchar(80)`, `normalized_name` (índice único), `description` `varchar(300)`, `active`, `created_at`, `updated_at`.

**`specialties`:** las mismas columnas.

**`specialty_professional_types`:** `(specialty_id, professional_type_id)` como PK, `CASCADE` con la especialidad y `RESTRICT` con el tipo.

**`professional_specialties`:** `(professional_id, specialty_id)` como PK, `CASCADE` con el profesional y `RESTRICT` con la especialidad.

**`professionals`:**
- columna nueva `professional_type_id` (`uuid` null);
- `specialty` pasa a `varchar(250)`.

**Migración `CatalogosProfesionales`:** las tablas y la conversión de E2.

## 4. Endpoints

| Método y ruta | Quién | Qué hace |
|---|---|---|
| `GET /api/professional-types` | Con sesión | 🆕 `[{ id, name, description, active, professionalCount }]`, ordenados por nombre |
| `POST /api/professional-types` | `administracion` | 🆕 `{ name, description, active }` |
| `PUT /api/professional-types/{id}` | `administracion` | 🆕 Igual. Activar y desactivar es este `PUT`. |
| `GET /api/specialties` | Con sesión | 🆕 `[{ id, name, description, active, professionalTypeIds, professionalCount }]` |
| `POST /api/specialties` | `administracion` | 🆕 `{ name, description, active, professionalTypeIds }` |
| `PUT /api/specialties/{id}` | `administracion` | 🆕 Igual |
| `GET /api/professionals` | Con sesión | 🔧 `ProfessionalDto` + `professionalTypeId` y `specialtyIds`. `specialty` sigue siendo el texto (E1). |

**Validación:** nombre obligatorio, hasta 80 caracteres; descripción hasta 300.

**Errores:**
- `409` en `name`: "Ya existe un tipo profesional con ese nombre" / "Ya existe esta especialidad";
- `400` en `professionalTypeIds`: un tipo que no existe;
- `404` si el elemento no existe.

`professionalCount` cuenta profesionales activos e inactivos, igual que la columna "Profesionales" del front.

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Staff/
├── CatalogEntities.cs            ← ProfessionalType, Specialty y sus tablas de relación, con su configuración
├── CatalogNames.cs               ← normalización de nombres (E3)
├── StaffCatalogDtos.cs
├── ProfessionalTypesController.cs  ← /api/professional-types
└── SpecialtiesController.cs        ← /api/specialties
back/src/ClinicApp.Api/Data/Migrations/…_CatalogosProfesionales.cs
back/tests/ClinicApp.Api.Tests/Integration/StaffCatalogsTests.cs
back/tests/ClinicApp.Api.Tests/Unit/CatalogNamesTests.cs
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Appointments/Professional.cs` | `ProfessionalTypeId`, navegación a especialidades |
| `Appointments/CatalogConfiguration.cs` | Largo de `specialty` y FK del tipo |
| `Appointments/CatalogDtos.cs`, `ProfessionalsController.cs` | `professionalTypeId` y `specialtyIds` en la respuesta. `POST` y `PUT /professionals` siguen aceptando el texto `specialty` por compatibilidad; si llega texto sin ids, se vincula o se crea la especialidad como en la migración. |
| `Data/AppDbContext.cs` | `DbSet` nuevos |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación |

## 6. Pruebas

- **Tipos y especialidades:**
  - crear, editar, desactivar y activar;
  - nombre duplicado con otra mayúscula o sin tilde → `409`;
  - tipo compatible inexistente → `400`;
  - `professionalCount` correcto;
  - escritura sin el módulo `administracion` → `403`.
- **Migración (E2):** "Ortodoncia · Endodoncia" crea dos especialidades vinculadas; "ortodoncia" y "Ortodoncia" quedan como una sola; un texto vacío no crea nada.
- **Compatibilidad:** `POST /professionals` con texto `specialty` sigue funcionando y vincula la especialidad; `ProfessionalDto.specialty` se recalcula.

## 7. Cambios en el front

- `specialties.tsx` y `access-catalog-management.tsx` (`kind="type"`), en modo real: leen y escriben en estos endpoints, en vez de `demoStaffAdapter.saveSpecialty` y `catalogService.saveType`.
- `specialty-catalog.ts`: en modo real, el catálogo sale de `GET /specialties`. Desaparecen las "legacy-specialty" (E2) y el límite de 80 caracteres en `server-profile-dialog.tsx`.
- Los contadores de las tablas usan `professionalCount`.

## 8. Implementación

**Commit:** el mismo que agrega este plan, "catalogos de tipos de profesionales y especialidades (ADM-04)". La corrección de ADM-03 de abajo va en `cd5fb53`.

**Cambios respecto de lo aprobado:**
- **Asignar tipo y especialidades ya en este plan** (estaba previsto para ADM-05, F8): `POST` y `PUT /professionals` aceptan `specialtyIds` y `professionalTypeId`, y "Editar perfil" los manda. Sin esto, los catálogos quedaban sin uso y los contadores en 0. Se validan con las reglas del front (`specialtySelectionError`): ids que existen, lo nuevo activo y compatible con el tipo, y lo que el profesional ya tenía se conserva. El texto `specialty` sigue aceptándose solo, por compatibilidad (E1, E2).
- **Texto calculado en orden alfabético** ("Endodoncia · Ortodoncia"), y no en el orden elegido: así se puede recalcular al **renombrar** una especialidad, que actualiza el texto de sus profesionales. Si al renombrar pasa de 250 caracteres, se acorta (solo se muestra).
- **Compatibilidad de tipos (E4):** un tipo inactivo no se agrega como compatible de una especialidad (`409`); los que ya tenía se conservan.
- **Concurrencia:** dos guardados con el texto viejo que crean la misma especialidad nueva a la vez dejan una sola (`INSERT … ON CONFLICT DO NOTHING`). Los nombres repetidos por dos altas simultáneas en los catálogos responden `409`.
- **Normalización (E3):** `Common/CatalogNames.cs`, creado en ADM-03 para los roles, en vez de `Staff/CatalogNames.cs`. La migración usa `unaccent` (la extensión ya existe) solo para convertir los datos viejos; en tiempo de ejecución se compara con `normalized_name`.
- **Migración `CatalogosProfesionales`:** además de separar los textos, el texto de cada profesional pasa a ser el calculado con los nombres del catálogo. El seeder de desarrollo vincula las especialidades de los profesionales sembrados.
- **Módulos (ADM-03):** leer, cualquier sesión; crear y editar, `administracion`.
- **Front:** "Editar perfil" ya no guarda tipo ni especialidades en el navegador; el directorio los lee del profesional.

**Corrección de ADM-03 encontrada al documentar:** el reporte de Mensajería (`GET /notifications` sin `appointmentId`) y las alertas de stock y de envíos fallidos todavía pedían el rol base admin o recepción. Ahora piden los módulos `mensajeria` e `inventario` (`cd5fb53`).

**Detalle vigente:** [`endpoints-api.md` § 8](./endpoints-api.md#8-professionals-y-rooms) ("Catálogos de profesionales") y [`pruebas.md`](./pruebas.md).
