# ADM-07 — Sedes: activar, desactivar y proteger al borrar

- **Responsable:** Jorge Flores
- **Orden:** 7 de [`ADM-00-indice.md`](./ADM-00-indice.md). Es independiente y pequeño: se puede adelantar.
- **Estado:** ✅ aprobado e implementado el 2026-11-29 (back y front), con los ajustes de abajo. Ver § 8.
- **Depende de:** nada. La regla B4 se activa cuando exista ADM-05 (sedes asignadas).
- **Sección del front:** Administración → Sedes (`institution/components/institution-branches-admin.tsx`, `institution-branches.tsx`, `branch-hours-editor.tsx`) y el aviso de horario en Citas (`branch-hours-hint.tsx`).

## 1. Qué se resuelve

**Lo que ya funciona con la API:** crear, editar y borrar sedes, y guardar su horario, con `PUT /institution/profile`. El editor nuevo de horarios guarda el horario como **texto** en `hours`, siete líneas con el formato "Lunes: 08:00–13:00, 14:00–18:00" (`formatBranchHours`). Ese texto entra sin problema en la columna actual (500 caracteres).

**Lo que falta:**
- **Activar o desactivar una sede** se guarda en el navegador (`catalogService.setBranchActive` → `branchStates`). La API y los demás navegadores la siguen viendo activa.
- **Borrar una sede**: `PUT /institution/profile` borra las que no vienen en la lista. El front avisa *"la eliminación requiere validación del backend"*, porque cuando existan personas asignadas (ADM-05) no se debe poder borrar.

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| B1 | Estado | Columna `institution_branches.active` (default `true`). Una sede inactiva no se ofrece para asignaciones nuevas (ADM-05, F4), pero sus asignaciones e historial se conservan. |
| B2 | Sede principal | **No se puede desactivar la sede principal.** Primero hay que marcar otra como principal: `409` con *"Establece otra sede como principal antes de desactivarla."* Tampoco se puede marcar como principal una sede inactiva. |
| B3 | Qué ve el público | `GET /institution/public` (login) muestra solo las sedes activas. `GET /institution/profile` las muestra todas, con `active`. |
| B4 | Borrar una sede con personal | `PUT /institution/profile` responde `409` en `branches[i]` si una sede que se quita tiene personas asignadas: *"Esta sede tiene personal asignado. Desactívala para conservar su historial."* Es la regla `branchDeletionReason` del front. Hasta que exista ADM-05 no hay referencias, así que la regla no cambia nada. |
| B5 | Horario | **Sin cambios en el servidor:** sigue siendo texto. El servidor no exige el formato de siete líneas, porque hay horarios viejos en texto libre, que el editor muestra como "sin formato". Validarlo queda para cuando la agenda use el horario de la sede. |
| B6 | Activar o desactivar por separado | Endpoint propio, en vez de ir dentro del `PUT /institution/profile`. Es lo que hace el front (un botón por sede, con confirmación) y no obliga a reenviar todo el perfil. `PUT /institution/profile` conserva el `active` de cada sede: no lo cambia. |

## 3. Modelo de datos

- **`institution_branches`:** columna nueva `active` (`bool` not null, default `true`).
- **Migración:** `SedesActivas`.

## 4. Endpoints

| Método y ruta | Módulo | Qué hace |
|---|---|---|
| `PATCH /api/institution/branches/{id}/status` | `administracion` (hasta ADM-03, admin) | 🆕 `{ active }` → la sede actualizada. `404` si no existe; `409` por B2. |
| `GET /api/institution/profile` | Con sesión | 🔧 Cada sede + `active` |
| `GET /api/institution/public` | Público | 🔧 Solo sedes activas (B3) |
| `PUT /api/institution/profile` | `perfil_institucional` o `administracion` | 🔧 B2 (principal activa), B4 y B6 |

## 5. Archivos

### Modificados

| Archivo | Cambio |
|---|---|
| `Institution/InstitutionEntities.cs` | `InstitutionBranch.Active` |
| `Institution/InstitutionDtos.cs` | `active` en `InstitutionBranchDto`; `BranchStatusRequest` |
| `Institution/InstitutionController.cs` | `PATCH`, filtro de B3, B2 y B4 en `SyncBranches` |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación |

### Nuevos

```text
back/src/ClinicApp.Api/Data/Migrations/…_SedesActivas.cs
```

Las pruebas se agregan a `InstitutionTests.cs`.

## 6. Pruebas

- Desactivar y activar una sede; desactivar la principal → `409`; marcar como principal una inactiva → `409`.
- `public` sin la sede inactiva; `profile` con ella y `active: false`.
- `PUT /institution/profile` conserva el `active` de cada sede.
- Con ADM-05: quitar una sede con personal asignado → `409` en `branches[i]` y no se borra nada; sin personal, se borra.
- `PATCH` sin el módulo → `403`.

## 7. Cambios en el front

- `institution-branches-admin.tsx`: en modo real, el botón usa `PATCH /institution/branches/{id}/status`, en vez de `catalogService.setBranchActive`.
- `institution-scope.ts` (`useStaffInstitution`), `context-selector.tsx` e `institution-branches.tsx`: en modo real, el estado sale de `branch.active` y no de `branchStates`.
- `branch-hours.ts`, `branchDeletionReason`: con `server: true` muestra el `409` de la API, en vez del aviso "requiere validación del backend".

## 8. Implementación

**Commit:** el mismo que agrega este plan, "sedes activas e inactivas (ADM-07)".

**Ajustes aprobados al revisar el plan (2026-11-29):**
1. **Módulo:** el `PATCH` pide `administracion` (ADM-03 ya estaba hecho).
2. **B4 ya existía desde ADM-05**, con otro mensaje ("Quítala primero de la ficha de esas personas"). Ahora es el del plan: *"La sede «…» tiene personal asignado. Desactívala para conservar su historial."*
3. **F4 de ADM-05:** en `/staff`, una sede inactiva que la persona no tenía responde `409` `errors.branchIds` "La sede «…» está inactiva. Elige una sede activa."; la que ya tenía se conserva. Vale también para "Registrar profesional".

**Cambios respecto de lo aprobado:**
- **B4 en `errors.branches`, no en `branches[i]`:** la sede que se quita no viene en la lista del `PUT`, así que no tiene índice. El mensaje la nombra.
- **B3 no cambió nada:** `GET /institution/public` no devuelve sedes (solo nombre y logo).
- **B2 también en la base:** check `ck_institution_branches_main_active` (`active OR NOT is_main`). Si otro admin la marca como principal mientras se desactiva, el `PATCH` responde el mismo `409`, no un `500`. Marcar como principal una inactiva responde `409` en `errors["branches[i].isMain"]` con el mensaje del front: "Activa la sede antes de establecerla como principal.".
- **Migración:** EF generó la columna con `false` por defecto, lo que habría dejado inactivas las sedes existentes (y el check fallaría con la principal). Se cambió a `true`. Se comprobó en una copia de la base de desarrollo (`clinicapp_migcheck`, borrada después) con una principal y otra sede: las dos quedan activas.
- **`PATCH`:** devuelve la sede (`InstitutionBranchDto`, con su "Sede N") y actualiza `updatedAt` del perfil.

**Front:**
- `institutionApi.setBranchActive` y `useSetBranchActive`. En la demostración sigue con `catalogService.setBranchActive` (import diferido, para no crear un ciclo).
- `isBranchActive(branch, branchStates)` en `institution.types.ts`: con la API, `branch.active`; en la demostración, `branchStates`. Lo usan `institution-branches-admin.tsx`, `institution-branches.tsx` y `institution-scope.ts`. `context-selector.tsx` es solo de la demostración y no cambió.
- **Eliminar:** `useSaveInstitutionProfile` ya no bloquea en el navegador que se quite una sede conocida (se borró `hasRemovedKnownBranch` y sus dos pruebas unitarias). `branchDeletionReason` con la API revisa solo la regla de la principal; el personal lo revisa el servidor, y el diálogo muestra su `409`.

**Detalle vigente:** [`endpoints-api.md` § 11](./endpoints-api.md#11-institution) y [`pruebas.md`](./pruebas.md). E2E: `front/tests/branches.spec.ts`.
