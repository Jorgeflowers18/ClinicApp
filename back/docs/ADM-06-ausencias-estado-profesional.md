# ADM-06 — Estado del profesional, vacaciones y permisos en la agenda

- **Responsable:** Jorge Flores
- **Orden:** 6 de [`ADM-00-indice.md`](./ADM-00-indice.md).
- **Estado:** ✅ aprobado e implementado el 2026-11-29 (back y front). Ver § 9.
- **Depende de:** ADM-05 (`PUT /staff` y su respuesta).
- **Sección del front:** "Estado profesional" en el perfil (`server-profile-dialog.tsx`, `professional-status-dialog.tsx`), las insignias del directorio, y Citas (`appointment-form-dialog.tsx`, calendario).

## 1. Qué se resuelve

El front maneja cinco estados de profesional: `ACTIVE`, `INACTIVE`, `VACATION`, `LEAVE` y `RETIRED`. Las vacaciones y los permisos llevan fecha de inicio y de fin. Todo se guarda en el navegador (`absences` y `professionalState` en `serverStaffSettings`). La API solo sabe si el profesional está activo o no.

**Consecuencia:** se pueden agendar citas con un profesional que está de vacaciones. El propio front lo advierte: *"No se cancelan citas ni se modifican atenciones históricas"*.

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| A1 | Estado guardado | `professionals.status`: `ACTIVE`, `INACTIVE` o `RETIRED` (valores del front). `active` se conserva calculado (`status = 'ACTIVE'`), para no romper a quienes lo usan. Retirado es inactivo para todo, con otra etiqueta. Se puede revertir: el front ya pide confirmar el retiro. |
| A2 | Vacaciones y permisos | **No son un estado guardado: son periodos.** Tabla `professional_absences` con tipo (`VACATION` o `LEAVE`), desde y hasta (fechas inclusivas, en hora de la clínica) y nota. El estado "de vacaciones hoy" **se calcula** (`effectiveStatus`) con `ClinicClock`, igual que `effectiveProfessionalState` del front. Así no hace falta una tarea que cambie estados cuando termina el periodo. |
| A3 | Periodos que se cruzan | No se permiten para el mismo profesional (`409`). Se valida en el código, no con una restricción `EXCLUDE`, para no depender de la extensión `btree_gist`. |
| A4 | Regla en la agenda | `AvailabilityService` rechaza **crear o mover** una cita de un profesional en una fecha dentro de un periodo, con `409` y el mensaje del front: *"El profesional estará de vacaciones en la fecha seleccionada."* o *"…tendrá un permiso…"*. Cambiar el estado de una cita existente (cancelar, completar) no se bloquea. |
| A5 | Citas ya agendadas dentro de un periodo nuevo | **No se cancelan solas.** Al crear o ampliar el periodo, la respuesta trae `conflictingAppointments` (cuántas citas no canceladas caen dentro), y el front avisa para revisarlas en Citas. Es el mismo patrón de `futureAppointments`. |
| A6 | Inactivo y retirado en la agenda | Ya existe la regla "El profesional está inactivo" en `AppointmentsController`. Se extiende a `RETIRED` sin cambiar el mensaje. |
| A7 | Ver las ausencias en el calendario | `GET /absences?from&to` para pintarlas en Citas, como los bloqueos de agenda. |

## 3. Modelo de datos

**`professionals`:** columna nueva `status` `varchar(10)` not null, default `'ACTIVE'`, con check de los 3 valores. La migración llena `status` desde `active` (`true` → `ACTIVE`, `false` → `INACTIVE`). Después, `active` pasa a ser una **columna generada** (`GENERATED ALWAYS AS (status = 'ACTIVE') STORED`), así las consultas que ya filtran por `Active` (agenda, selectores, reportes) siguen funcionando sin cambios.

**`professional_absences`:**

| Columna | Tipo | Regla |
|---|---|---|
| `id` | `uuid` | UUID v7 |
| `professional_id` | `uuid` | FK, `CASCADE` |
| `type` | `varchar(10)` | `VACATION` o `LEAVE` |
| `start_date`, `end_date` | `date` | `end_date >= start_date` (check) |
| `note` | `varchar(300)` | |
| `created_at` | `timestamptz` | |
| `created_by_user_id` | `uuid` null | FK, `SET NULL` |

Índice por `(professional_id, start_date)`.

**Migración:** `AusenciasProfesionales`.

## 4. Endpoints

| Método y ruta | Módulo | Qué hace |
|---|---|---|
| `GET /api/professionals/{id}/absences` | `accesos` | 🆕 Periodos del profesional, del más reciente al más antiguo |
| `POST /api/professionals/{id}/absences` | `accesos` | 🆕 `{ type, from, to, note }` → `201 { absence, conflictingAppointments }` |
| `PUT /api/professionals/{id}/absences/{absenceId}` | `accesos` | 🆕 Igual que `POST` → `{ absence, conflictingAppointments }` |
| `DELETE /api/professionals/{id}/absences/{absenceId}` | `accesos` | 🆕 `204` |
| `GET /api/absences?from=YYYY-MM-DD&to=YYYY-MM-DD` | `citas` o `accesos` | 🆕 Periodos que tocan el rango, con el nombre del profesional, para el calendario. Máximo 366 días. |
| `PUT /api/staff/{id}` | `accesos` | 🔧 `professional.status` reemplaza a `professional.active` (se sigue aceptando `active` por compatibilidad) |
| `GET /api/staff`, `GET /api/professionals` | | 🔧 + `status`, `effectiveStatus` (`ACTIVE`, `INACTIVE`, `VACATION`, `LEAVE` o `RETIRED`) y `currentAbsence` (`{ id, type, from, to }` o `null`) |
| `POST` y `PUT /api/appointments` | `citas` | 🔧 Regla A4 |

**Errores:**
- `400`: `to < from`, o fechas con otro formato que `YYYY-MM-DD`;
- `409` en `from`: el periodo se cruza con otro;
- `409` en la cita: el profesional está ausente en esa fecha.

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Staff/
├── AbsenceEntities.cs            ← ProfessionalAbsence y su configuración
├── AbsenceDtos.cs
└── AbsencesController.cs         ← /api/professionals/{id}/absences y /api/absences
back/src/ClinicApp.Api/Data/Migrations/…_AusenciasProfesionales.cs
back/tests/ClinicApp.Api.Tests/Integration/AbsencesTests.cs
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Appointments/Professional.cs`, `CatalogConfiguration.cs`, `CatalogDtos.cs` | `Status`; `Active` calculado; DTO con el estado efectivo |
| `Appointments/AvailabilityService.cs` | Regla A4 (una consulta más, como la de los bloqueos) |
| `Appointments/AppointmentsController.cs` | `RETIRED` en la regla de profesional inactivo (A6) |
| `Staff/StaffController.cs`, `StaffDtos.cs` | `status`, `effectiveStatus` y `currentAbsence` |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación |

## 6. Pruebas

- **Periodos:**
  - crear, editar y borrar;
  - `to < from` → `400`;
  - se cruza con otro → `409`;
  - los bordes son inclusivos: dos periodos seguidos sin días compartidos son válidos.
- **Estado efectivo:**
  - con `TimeProvider` simulado: hoy dentro de las vacaciones → `VACATION`; al día siguiente del fin → `ACTIVE`;
  - `INACTIVE` y `RETIRED` mandan sobre cualquier periodo.
- **Agenda:**
  - crear una cita en un día de vacaciones → `409` con el mensaje;
  - mover una cita a un día de permiso → `409`;
  - cancelar una cita que ya estaba dentro de un periodo → se permite;
  - profesional `RETIRED` → "El profesional está inactivo".
- **`conflictingAppointments`:** cuenta solo las citas no canceladas dentro del periodo.
- **`GET /absences`:** rango; más de 366 días → `400`; sin el módulo → `403`.

## 7. Cambios en el front

- `server-profile-dialog.tsx` y `professional-status-dialog.tsx`:
  - el estado `ACTIVE`, `INACTIVE` o `RETIRED` va en `PUT /staff`;
  - elegir `VACATION` o `LEAVE` con fechas crea el periodo con `POST /absences`;
  - volver a `ACTIVE` borra el periodo actual;
  - muestra el aviso de `conflictingAppointments`;
  - se quita el aviso "Los períodos … se guardan en el frontend".
- `professional-policy.ts`: en modo real, el estado sale de `effectiveStatus`.
- Citas: el formulario muestra el `409` en el campo del profesional, y el calendario pinta `GET /absences`.

## 8. Fuera de alcance

- **Horario de cada profesional por sede** (días y horas): existe en la demostración (`SiteAssignment.days/start/end`), pero el modo real no lo usa. Si se quiere, va en un plan propio junto con la agenda por sede.
- **Agenda por sede:** las citas no tienen sede. Se decide con el ítem de sedes del backlog de producto.

## 9. Implementación

**Commit:** el mismo que agrega este plan, "ausencias y estado del profesional (ADM-06)".

**Cambios respecto de lo aprobado:**
- **A4 está en `AppointmentsController`, no en `AvailabilityService`.** La regla vive en `Staff/AbsenceEntities.cs` (`Absences.AgendaConflictAsync`), y se llama después de los choques de horario, con `409` en `errors.professionalId` (el campo que marca el formulario). Al editar, solo se revisa si la cita **se mueve** (otro profesional u otro día). Así, una cita que ya estaba dentro de un periodo nuevo se puede seguir editando (notas, hora del mismo día), cancelando o completando.
- **A6 sin código propio:** `active` es la columna generada `status = 'ACTIVE'`, así que `RETIRED` ya es inactivo en la regla existente "El profesional está inactivo".
- **Migración:** PostgreSQL no convierte una columna en generada con `ALTER`. La migración llena `status` desde `active`, borra `active` y la vuelve a crear como `GENERATED ALWAYS AS (status = 'ACTIVE') STORED`. En EF, `Active` tiene `HasComputedColumnSql` y un `set` privado.
- **A3, periodos que se cruzan:** además de la validación en el código, un candado de PostgreSQL (`pg_advisory_xact_lock`) por profesional evita que dos altas simultáneas se crucen.
- **Sin `AbsenceDtos.cs`:** los DTO (`AbsenceDto`, `AbsenceSavedDto`, `AbsenceRequest`) están en `AbsencesController.cs`. `currentAbsence` usa `AbsenceSummaryDto` (`CatalogDtos.cs`).
- **`status` también en `POST`/`PUT /professionals`**, no solo en `/staff`. En los dos se sigue aceptando `active` cuando no llega `status`.
- **`effectiveStatus` y `currentAbsence`** se calculan en `ProfessionalQueries.ListAsync` con una consulta de los periodos de hoy, y la usan `/professionals` y `/staff`.

**Front:**
- `server-profile-dialog.tsx`: el estado sale de `effectiveStatus` y el periodo de `currentAbsence`. Al guardar, crea, edita o borra el periodo (`absencesApi`) después de `PUT /staff`. Si hay `conflictingAppointments`, avisa cuántas citas revisar. Se quitó el aviso "se guardan en el frontend".
- `professional-policy.ts` no cambió: en modo real, el directorio y el perfil leen `effectiveStatus` directamente.
- **Formulario de cita:** con `GET /absences` del día elegido, no ofrece a los profesionales ausentes (como hacía la demostración), y el servidor responde el mismo mensaje si llega la cita.
- **Calendario:** las ausencias se pintan como eventos de todo el día ("Vacaciones · nombre" o "Permiso · nombre"), con el estilo de los bloqueos; al hacer clic, un aviso, porque no son citas.
- **Demostración:** `professional-status-dialog.tsx` sigue guardando en el navegador.

**Detalle vigente:** [`endpoints-api.md` § 8](./endpoints-api.md#8-professionals-y-rooms) ("Vacaciones y permisos") y § 9 (regla de la agenda), y [`pruebas.md`](./pruebas.md). E2E: `front/tests/absences.spec.ts`.
