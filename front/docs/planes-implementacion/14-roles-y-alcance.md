# Plan 14: roles y alcance en el front (MC-03)

- **Responsable:** Jorge Flores
- **Estado:** 📝 pendiente (2026-12-01).
- **Depende de:** el plan 13 y MC-03, ya implementado en el back (`back/docs/estructura-base.md` § 3.1 y `back/docs/endpoints-api.md` § 1, Clínica y sede).

## Lo que ya está (commit de MC-03)

- `mi_agenda` e `historias_todas` en el catálogo de secciones y en la pantalla de roles.
- "Mi agenda" abre `/citas` de solo lectura (`appointments/lib/agenda-access.ts`).
- El rol `inventario` en los tipos.

## Lo que falta

### 1. El alcance en la ficha del personal

- En el editor de la ficha (`saas/components/staff-editor.tsx` y el diálogo de acceso): "Ve toda la clínica" o "Solo sus sedes" (`scope`: `clinica` o `sedes`), junto a las sedes asignadas.
- Con `sedes`, al menos una sede. Los errores de la API llegan en `scope` ("Asigna al menos una sede", "El administrador siempre ve toda la clínica").
- Para un administrador, el campo no se muestra: siempre ve toda la clínica.
- Un aviso al guardar: el cambio cierra las sesiones de esa persona en la clínica.
- La lista del personal muestra el alcance.

### 2. La historia que no es suya

- Hoy, cuando el médico abre la historia de un paciente que no es suyo, la API responde `404` "Paciente no encontrado" y la pantalla muestra el error genérico.
- Un estado propio: "Solo ves la historia clínica de tus pacientes: los que tienen una cita contigo, los que atendiste o a los que les hiciste un tratamiento." Con un enlace a la ficha del paciente, que sí ve.
- El botón "Abrir historia clínica" del detalle de la cita (`appointment-detail-dialog.tsx`) decide hoy por el rol (`admin` o `medico`). Debe decidir por el módulo `historia_clinica`.

### 3. Los selectores de sede según el alcance

- `GET /branches/mine` trae las sedes activas que la sesión puede usar.
- Los selectores de sede pendientes de MC-02 (agenda, inventario, esterilización y cobros, en `back/backlog.md`) se llenan con esa lista, no con el perfil institucional.
- Con una sola sede, sin selector.

### 4. El Jefe de inventario

- **Inicio (`/`):** no tiene "Pacientes" ni "Citas". Hoy va a la primera pantalla permitida (Inventario); revisar que el Inicio no pida datos que no puede ver.
- **Alertas (`use-global-alerts.ts`):** `canManage` decide por el rol (`admin` o `recepcion`). Debe decidir por los módulos: el filtro de stock, con `inventario`; "Ir a Mensajería", con `mensajeria`.
- **Ids de los roles de sistema:** `serverBuiltinRoleIds` (`access-roles.http.ts`) tiene los ids fijos de la primera clínica. En otra clínica (MC-01) y para el Jefe de inventario no sirven. El rol por defecto de una cuenta nueva debe salir de `GET /access-roles` por su `builtin`.

## Pruebas

- **Unitarias:** el alcance en el formulario (con `sedes`, al menos una; el administrador sin el campo).
- **E2E:**
  - el médico entra a "Mi agenda" sin "Nueva cita";
  - abre la historia de su paciente, y la de otro muestra el aviso;
  - el Jefe de inventario ve solo Inventario;
  - una persona con alcance `sedes` ve solo su sede en los selectores.
