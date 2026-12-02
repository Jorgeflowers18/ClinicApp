# Arquitectura del Frontend — ClinicApp

Este documento describe cómo está construido el frontend (`front/`) del sistema de gestión clínica: stack, estructura de carpetas, convenciones por módulo, manejo de datos remotos, autenticación y el contrato que espera del backend .NET.

## Stack tecnológico

| Capa | Tecnología |
|---|---|
| Framework | React 19 + TypeScript, Vite como bundler |
| Estilos / UI | Tailwind CSS v4 + shadcn/ui (estilo `base-nova`, sobre primitivas de [Base UI](https://base-ui.com), no Radix) |
| Datos remotos | TanStack Query (React Query) v5 |
| Formularios | React Hook Form + Zod (`@hookform/resolvers`) |
| Enrutamiento | React Router v7 (modo declarativo, `BrowserRouter`) |
| Estado global ligero | Zustand (sesión de usuario) |
| Cliente HTTP | Axios con interceptores |
| Gráficas | Recharts |
| Calendario de citas | `react-big-calendar` con localizer de `date-fns` |
| Odontograma / periodontograma | `react-advanced-odontogram` 2.6.0, instalado desde `front/vendor/react-advanced-odontogram-2.6.0.tgz` y ejecutado dentro de un iframe (segunda entrada de Vite: `odontogram.html`) |

**Nota sobre shadcn/ui:** este proyecto usa el estilo `base-nova`, construido sobre `@base-ui/react` en vez de Radix UI. Los componentes generados usan props como `render` (polimorfismo, equivalente a `asChild` de Radix) y `checked`/`onCheckedChange` en switches. Al agregar nuevos componentes con `npx shadcn@latest add <componente>`, revisa el archivo generado antes de usarlo: algunos componentes del registro público (como `form`) no existen en este estilo — en su lugar se usa el primitivo `field` (`src/components/ui/field.tsx`) combinado manualmente con React Hook Form.

## Estructura de carpetas

```
ClinicApp/
  front/            # Esta aplicación (Vite + React)
  back/             # Reservado para la API .NET (ver back/README.md)
  documentacion/     # Este documento y futura documentación del proyecto
```

Dentro de `front/src/`:

```
src/
  app/                    # Shell de la aplicación
    layout/app-layout.tsx # Sidebar + header, envuelve las rutas protegidas
    pages/                 # Páginas que no pertenecen a un dominio (dashboard, 404, 403)
    nav-config.ts          # Definición del menú lateral y roles permitidos por ítem
    providers.tsx           # QueryClientProvider, BrowserRouter, TooltipProvider, Toaster
    routes.tsx               # Árbol de rutas completo

  modules/                # Un directorio por dominio de negocio
    auth/
    patients/
    appointments/
    clinical-history/
    treatments/
    inventory/
    notifications/
    reports/

  shared/                 # Código reutilizable entre módulos (no específico de un dominio)
    components/            # DataTable, PaginationBar, SearchInput, ConfirmDialog, PageHeader...
    hooks/                  # useDebounce, useTableQueryState
    lib/                    # http.ts, query-client.ts, date.ts, number.ts, csv.ts, error-message.ts, env.ts, id.ts, dto.ts, pagination.ts, fit-image.ts
    types/                  # Paginated<T>, ApiError, PageQuery

  components/ui/           # Componentes shadcn/ui (gestionados por el CLI, no editar a mano salvo necesidad)
  lib/utils.ts              # Helper `cn()` de shadcn
```

### Convención de cada módulo

Cada carpeta en `modules/<dominio>/` sigue la misma forma:

```
modules/<dominio>/
  types/<dominio>.types.ts     # Schema de Zod + tipos TS inferidos + entidad completa
  api/
    <dominio>.contract.ts       # Interfaz del recurso: los métodos que usan los hooks
    <dominio>.http.ts           # Implementación con la API: llamadas api* + mapeo DTO → modelo
    <dominio>.api.ts            # El recurso que importan hooks y pantallas
    <dominio>.queries.ts        # Hooks de TanStack Query (useXList, useX, useCreateX, ...)
  components/                    # Componentes específicos del dominio (diálogos, formularios reutilizables)
  pages/                          # Páginas de listado, formulario (crear/editar) y detalle
  lib/                            # (opcional) utilidades puras del dominio, ej. reports/lib/period.ts
  hooks/                          # (opcional) hooks del dominio que no son queries, ej. clinical-history/hooks/use-default-professional.ts
  embed/                          # (opcional) código que corre en otro documento (iframe), ej. clinical-history/embed/odontogram-entry.tsx
```

Esta estructura es intencionalmente repetitiva entre módulos: se prioriza que cualquier desarrollador pueda abrir `modules/inventory` y entender `modules/treatments` por analogía, en vez de introducir una fábrica genérica de CRUD que ocultaría el comportamiento específico de cada dominio (validación de disponibilidad en citas, control de stock en inventario, etc.).

## Módulos implementados

| Módulo | Contenido |
|---|---|
| `auth` | Login, store de sesión (Zustand), rutas protegidas por autenticación y por rol, y la gestión de usuarios (pestaña Usuarios de `/administracion`, solo admin) |
| `patients` | CRUD completo: listado con búsqueda/paginación, formulario, detalle con tabs (citas, tratamientos, historial), baja lógica y reactivación. Ver [Pacientes](#pacientes) |
| `appointments` | Calendario visual (mes/semana/día) con `react-big-calendar`, crear/editar/reprogramar cita, cambio de estado (incluye no-show), validación de disponibilidad de profesional y consultorio, bloqueos puntuales de horario, filtro por profesional |
| `treatments` | Catálogo de tratamientos, consumo de insumos por tratamiento (relación con inventario), tratamientos realizados a pacientes (se registran desde la atención de la historia clínica; el detalle muestra "Pacientes que recibieron este tratamiento") |
| `clinical-history` | Historia clínica odontológica única por paciente: historia editable con guardado confirmado (odontograma y periodontograma, tratamientos propuestos del catálogo, consentimiento de datos, fotos y documentos) más atenciones inmutables, indicadores periodontales y exportación. Lista global de atenciones en `/historial-clinico` e historia del paciente en `/historial-clinico/paciente/:patientId`. Acceso restringido a roles `admin` y `medico`. Ver [Historia clínica odontológica](#historia-clínica-odontológica) |
| `inventory` | CRUD de insumos (consumibles/instrumental), control de vencimientos por lote (FEFO), compras/órdenes de compra, ciclos de esterilización, reporte de stock crítico, historial de movimientos con ajuste de stock |
| `notifications` | Registro (`NotificationLog`) de notificaciones enviadas a pacientes (recordatorio/confirmación/cancelación de cita, por email o SMS). Página `/notificaciones` con editor de la plantilla predeterminada (`NotificationTemplate`, con variables insertables) y reporte del historial con filtro por nombre/identificación del paciente y rango de fechas. Consumido también desde `appointments` para mostrar si el cliente ya fue notificado de una cita puntual. Sin CRUD propio de logs: las notificaciones individuales las genera el backend, el frontend solo lee el historial y edita la plantilla |
| `institution` | Perfil de la clínica (nombre, subtítulo, datos legales y de contacto, logo) y sus sedes. Página `/perfil-institucion` (solo `admin`); la marca se ve en la barra lateral y en el inicio de sesión. Ver [Perfil institucional](#perfil-institucional) |
| `reports` | Reportería derivada (sin datos propios ni CRUD): KPIs de agenda, productividad por profesional, tratamientos e inventario, con selector de periodo global y exportación CSV en navegador. Página `/reportes` (solo `admin`). El dashboard `/` consume los mismos hooks, así portada y reportes nunca se contradicen |

### Pacientes

Conectado a la API con el plan 3 (2026-11-21). Recurso con el estándar: `patients.contract.ts`, `.http.ts` y `.api.ts`.

- **Lista:** `GET /patients?page&pageSize&search&status&gender&registeredFrom&registeredTo`. La búsqueda del servidor cubre nombres, documento, teléfono y N.° de historia (no el correo). Los cuatro contadores piden `pageSize: 1` con su `status` y leen `totalItems`. Las consultas pasan el `signal` de React Query.
- **Ficha:** `GET /patients/:id`, que también devuelve a un paciente dado de baja (`deletedAt`).
- **Alta y edición:** `POST` y `PUT /patients/:id`. El N.° de historia (`HC-000001`…) lo asigna el servidor. Los errores por campo del `400` y el `409` de documento repetido (`errors.documentId`) se marcan en el formulario. El mapeo de `patients.http.ts` convierte `documentType: null` en `undefined`.
- **Desactivar ≠ dar de baja:** "Desactivar paciente" cambia el estado del tratamiento a `inactivo` (sigue en la lista y cuenta en "Inactivos"). "Dar de baja" (`DELETE /patients/:id`, admin y recepción) es la baja lógica: el paciente sale de la lista y se conservan sus citas, historia, tratamientos y pagos.
- **Dado de baja:** la ficha muestra el aviso "Paciente dado de baja" sin Editar, Agendar ni acciones (el servidor respondería `409`). El admin ve "Reactivar paciente" (`POST /patients/:id/restore`).
- **Vista de dados de baja (solo admin):** en Filtros avanzados, "Ver solo pacientes dados de baja" → `GET /patients?deleted=true` con los mismos filtros, del más reciente en darse de baja al más antiguo. Cada fila tiene "Reactivar".

### Perfil institucional

Conectado a la API con el plan 2 (2026-11-21). Recurso con el estándar: `institution.contract.ts`, `.http.ts`, `.api.ts` y `.queries.ts`.

- **Lectura:** `GET /institution/profile` (los tres roles, con sesión) con React Query (`institutionKeys.profile`, 5 min de `staleTime`). `useInstitutionProfile()` conserva su forma (`hooks/use-institution-profile.ts` reexporta desde `institution.queries.ts`) y devuelve los valores por defecto mientras llega; como `placeholderData` usa la marca ya leída en el login.
- **Sin sesión:** el login, recuperar contraseña y solicitar acceso usan `usePublicInstitution()` → `GET /institution/public` (`{ name, subtitle, logoText, logoImage }`).
- **Mensajería:** `useSavedInstitutionName()` y `fetchSavedInstitutionName()` (fuera de React, en `prepare-appointment-message.ts`) leen el `name` del perfil.
- **Guardar:** `useSaveInstitutionProfile()` → `PUT /institution/profile` con el perfil **completo**, sedes incluidas, porque el `PUT` lo reemplaza todo. Con la respuesta, `setQueryData` del perfil y de la marca pública: la barra lateral cambia sin recargar.
- **Pantalla:** `institution-profile-page.tsx` espera el perfil (esqueleto mientras llega) y monta el formulario con él. Los errores del `400` van a su campo (`ruc`, `website`, `email`…); los de sedes y logo, al mensaje general. "Cancelar" vuelve al último perfil confirmado.
- **Sedes:** cada operación (crear, editar, borrar) guarda el perfil confirmado con la lista nueva. Una sede nueva se envía con `id: ""` (`null` en el `PUT`) y el servidor le da su UUID; la lista se reemplaza por la que devuelve. Se muestra `branchLabel(branch)`: el nombre, o el `label` de la API ("Sede N") si no tiene.
- **Logo:** la API acepta PNG, JPG o WebP de hasta ~500 KB, no SVG. `institution.http.ts` lo pasa por `fitImage(logo, logoLimits)` (`shared/lib/fit-image.ts`): si no cumple, lo reduce y lo recodifica en WebP, así un SVG llega como imagen de píxeles.

### Agenda de citas: consultorios, bloqueos y no-show

**Conectada a la API con el plan 4 (2026-11-21).** Recurso con el estándar: `appointments.contract.ts` (dos contratos: `AppointmentsApi` para citas y bloqueos, y `AgendaCatalogsApi` para profesionales y consultorios), `.http.ts` y `.api.ts`. `appointmentsApi` sigue exponiendo `listProfessionals` y `listRooms`, que ya usan otros módulos.

- **Administración (plan 12, puntos 3.2 y 3.3):** página `/administracion` (`app/pages/administration-page.tsx`, solo admin, enlace "Administración" en el menú de usuario) con las pestañas Usuarios (`modules/auth/components/users-admin.tsx`), Profesionales y Consultorios (`components/agenda-catalogs-admin.tsx`).
  - **Usuarios:** recurso `modules/auth/api/users.*` (`GET`/`POST /users`, `PUT /users/:id`, `POST /users/:id/password-link`). Una cuenta nueva no tiene contraseña: la respuesta trae un enlace de un solo uso (72 h) que `password-link-dialog.tsx` muestra una sola vez para copiarlo; la persona elige su contraseña en `/restablecer-contrasena` y en su primer ingreso completa el perfil. Mientras no haya proveedor de correo, "Generar enlace de contraseña" (en el formulario de la cuenta) sirve también para quien la olvidó. El profesional vinculado se elige solo aquí (activos sin otra cuenta, más el actual); la tabla de Profesionales muestra el nombre de la cuenta. Con la cuenta propia, el rol y el activo quedan deshabilitados (el servidor también lo impide). Desactivar o cambiar el rol cierra sus sesiones; el access token que ya tiene vale hasta 15 minutos. Al guardar se refrescan `useUsers` y `useProfessionals`, y si es la cuenta propia, el nombre del encabezado. Las etiquetas de rol (`roleLabels`) están en `auth/types/user-admin.types.ts`.
  - **Profesionales y consultorios:** Los formularios (`professional-form-dialog.tsx`, `room-form-dialog.tsx`) usan `ScheduleFormDialog` con la clase `clinic-catalog-dialog` (más angosto) y las mutaciones `useSaveProfessional` / `useSaveRoom`, que refrescan `useProfessionals` / `useRooms`. No se borran: se desactivan. El `PUT /professionals/:id` reemplaza el usuario vinculado, así que `updateProfessional` manda el `userId` que ya tenía; al desactivar, si la respuesta trae `futureAppointments > 0`, un aviso dice "Tiene N citas futuras". Un consultorio activo con el nombre de otro responde `409` con `errors.name`, que queda en el campo.

- **Por rango:** el calendario pide solo los días visibles: `GET /appointments?from&to` y `GET /schedule-blocks?from&to` (`visibleRange` en `appointments-calendar-page.tsx`: el mes con sus semanas completas, la semana de lunes a domingo o el día). La clave de la consulta incluye el rango y `keepPreviousData` evita el parpadeo al navegar. Sin rango se piden **todas**: queda solo para las alertas globales y la vista previa de mensajería, que reemplaza el plan 8.
- **Hora:** el formulario envía `date`, `startTime` y `endTime` en hora de la clínica y el servidor los convierte a UTC con su zona (`America/Guayaquil`). La respuesta trae `start` y `end` en UTC, y el calendario los muestra en la zona del navegador: un equipo con otra zona vería la agenda corrida.
- **Choques y estados:** los valida el servidor (`409` con `errors.startTime` y los mismos 4 mensajes; transiciones de estado con `409` si no se permiten). `appointments.http.ts` no repite esas reglas.
- **Notificaciones:** al crear o cancelar una cita, el servidor registra la notificación en la misma transacción. El frontend solo refresca el historial (`refreshNotifications` en `appointments.queries.ts`).
- **Nombre del paciente:** cada cita de la API trae `patientName` (agregado al back en este plan), así el calendario no depende de tener cargados a todos los pacientes.
- **Activos e inactivos:** `GET /professionals` y `GET /rooms` traen también los inactivos (`active`), para mostrar el nombre en citas antiguas. Los selectores (cita, bloqueo, motivo de la atención y ciclo de esterilización) usan `selectable(lista, valorActual)`: solo los activos, más el ya elegido.

- **Consultorios:** catálogo simple (`Room { id, name }`), mismo patrón que `Professional` (`GET /rooms`, expuesto vía `useRooms()`; se administran en `/administracion`). `Appointment.roomId` es opcional. Si el negocio necesita más datos del consultorio (equipamiento, sede), coordinar con el ítem 10 del backlog (administración institucional/sedes).
- **Duración estimada:** al elegir un tratamiento en el formulario de cita, la hora de fin se autocompleta sumando `Treatment.durationMinutes` a la hora de inicio (`appointment-form-dialog.tsx`). Sigue siendo editable manualmente después.
- **Bloqueos de horario (`ScheduleBlock`):** bloqueos puntuales (sin recurrencia) de un profesional y/o un consultorio, con motivo obligatorio. Viven en los mismos archivos que `Appointment` (`appointment.types.ts`, `appointments.api.ts`, etc.) porque la validación de choques es bidireccional entre citas y bloqueos. Se crean/eliminan desde el botón "Bloquear horario" en `/citas`; se muestran en el calendario con estilo rayado distintivo y no abren el diálogo de detalle de cita al hacer clic (abren una confirmación de eliminación).
- **Disponibilidad:** `findAppointmentConflict` (en `appointments.api.ts`) valida, al crear/editar una cita, contra otras citas del mismo profesional, otras citas del mismo consultorio, y bloqueos de horario de cualquiera de los dos. `findScheduleBlockConflict` valida en sentido inverso: un bloqueo nuevo no puede crearse sobre una cita ya agendada (pero sí puede superponerse con otro bloqueo).
- **No-show:** nuevo estado `no_asistio` en `AppointmentStatus`, con su propio botón "Marcar inasistencia" en `AppointmentDetailDialog` y su propia clase CSS en el calendario (distinta de "cancelada": borde punteado en vez de tachado).
- **Filtro por profesional:** selector en `/citas` (estado local, no query param — a diferencia del filtro `?pacienteId=` que sí se enlaza desde el detalle de paciente) que filtra tanto citas como bloqueos mostrados en el calendario.

### Tratamientos

Conectado a la API con el plan 5 (2026-11-21). Recurso con el estándar: `treatments.contract.ts`, `.http.ts` y `.api.ts`.

- **Catálogo:** `GET /treatments` (paginado), `GET /treatments?active=true` (todos los activos, sin paginar, para los selectores), `GET`, `POST`, `PUT` y `DELETE /treatments/:id`. El esquema Zod usa los límites del back: duración de 5 a 1440 minutos, precio hasta 99 999 999,99 y hasta 50 insumos.
- **Borrar uno usado:** el `409` ("ya se usó") abre un diálogo que ofrece **desactivarlo** (`useDeactivateTreatment`), en lugar de un error.
- **Realizados:** `GET /treatments/:id/assignments` y `GET /treatment-assignments?patientId=`. `POST /treatment-assignments` sigue en el contrato, pero con la API la historia clínica registra los realizados dentro de `…/encounters/register` (plan 7).
- **Insumos:** el descuento al registrar un realizado lo hace el servidor (FEFO).

### Finanzas

Conectadas a la API con el plan 9 (2026-11-21; etapa A: saldos y pagos, sin cuotas, seguros ni factura). Recurso con el estándar: `finance.contract.ts`, `.http.ts` y `.api.ts`.

- **Cartera:** `GET /finance/portfolio`. **Resumen por tratamiento y paciente:** `GET /finance/treatments/:id/summary?patientId=` (el `patientId` es obligatorio). **Paciente:** `GET /finance/patients/:id/summary`.
- **Sin vencimientos, mora, seguros ni factura (plan 12, punto 2.3):** dependen del tipo de financiamiento de cada clínica (ítem 8 del backlog), así que el front no los tiene: Finanzas muestra lo cobrado y lo pendiente, la cartera tiene Total, Pagado, Pendiente y los estados "Al día" / "Parcial", y la ficha del paciente, sus pagos. La API todavía devuelve `overdue`, `nextDueDate`, `daysLate`, `installments`, `insurance` e `invoice` en 0 o vacíos; `finance.http.ts` arma los tipos solo con lo que se usa. Los datos de seguro del paciente (aseguradora y póliza, en su ficha) son otra cosa y se conservan.
- **Solo admin y recepción:** el médico no ve la pestaña Finanzas del paciente ni la tarjeta del detalle del tratamiento (la API le respondería `403`).
- **Detalle del tratamiento:** `useTreatmentPortfolio` suma las filas de la cartera de ese tratamiento (valor realizado, pagado y pendiente de todos sus pacientes).
- **Pagos:** en la pestaña Finanzas del paciente, cada tratamiento tiene "Registrar pago" (`POST /finance/payments`: fecha no futura, monto de 0,01 hasta el saldo, método, comprobante y observaciones; el `409` llega en `errors.amount`) y cada pago registrado, "Anular" (`POST /finance/payments/:id/void` con un motivo de 3 a 300). Un pago anulado muestra su motivo y no cuenta en el saldo.

### Inventario: lotes, compras y esterilización

**Conectado a la API con el plan 6 (2026-11-21).** Recurso con el estándar: `inventory.contract.ts`, `.http.ts` y `.api.ts`. Lo que sigue describe la pantalla; el stock, los lotes, el FEFO y la recepción de órdenes los calcula el servidor (`inventory.http.ts` no repite esas reglas). `registerConsumption` salió del contrato: el consumo clínico lo descuenta el servidor al registrar el tratamiento realizado. Los formularios marcan los errores del servidor por campo con `applyServerFieldErrors` (`use-inventory-submit.ts`), incluidas las rutas de lista como `lines[0].itemId`. El mapeo usa `withoutNulls` (`shared/lib/dto.ts`) para los campos opcionales que la API devuelve como `null`.

- **Tipo de insumo:** `InventoryItem.kind` distingue `consumible` de `instrumental` (instrumental esterilizable). El listado de insumos muestra un badge "Instrumental" solo para estos últimos.
- **Lotes y vencimiento por lote (`StockLot`):** cada entrada de stock (compra o ajuste manual) crea su propio lote con cantidad restante y vencimiento opcional — un insumo puede tener varios lotes con vencimientos distintos. Las salidas se consumen por **FEFO** (primero en vencer, primero en salir): `consumeFefo` en `inventory.api.ts` recorre los lotes del insumo ordenados por vencimiento ascendente (sin vencimiento al final) y genera un `StockMovement` por cada lote tocado. El consumo automático (ver más abajo) **no bloquea si el stock no alcanza** — consume lo disponible y se detiene, a diferencia del movimiento manual de salida que sí valida no superar el stock disponible antes de ejecutarse.
- **Compras / órdenes de compra (`PurchaseOrder`):** estado pendiente/recibida/cancelada, con líneas de insumo/cantidad/costo/vencimiento esperado. `supplierId` referencia a un `Supplier` del catálogo de proveedores (ver abajo). Al "recibir" una orden se generan automáticamente los lotes y movimientos de entrada de cada línea (`receivePurchaseOrder`), reemplazando el registro manual para compras. Las órdenes son inmutables una vez creadas: al hacer clic en una fila de la pestaña Compras se abre el mismo `PurchaseOrderFormDialog` de "Nueva orden" con la prop `order`, que lo pone en modo solo lectura (campos deshabilitados, sin agregar/quitar líneas, botón "Cerrar") — se reutiliza el formulario en vez de duplicar una vista de detalle.
- **Proveedores (`Supplier`):** CRUD completo (nombre, contacto, teléfono, correo, dirección, notas/condiciones) en la pestaña "Proveedores" de `/inventario` (`suppliers-tab.tsx` + `supplier-form-dialog.tsx`, mismo diálogo para crear y editar vía prop `supplier`). No se puede eliminar un proveedor con órdenes de compra asociadas (`409` del servidor). Las órdenes de compra eligen el proveedor con un `Select` alimentado por `useSuppliersList()`, eliminando el texto libre anterior. `InventoryItem.supplier` (el proveedor habitual de un insumo) sigue siendo texto libre por ahora: migrarlo a `supplierId` es un pendiente menor del ítem 11.
- **Esterilización (`SterilizationCycle`):** registro básico de ciclos (instrumentos incluidos, fecha, resultado aprobado/fallido, profesional responsable — reutiliza `Professional` de `appointments` vía `useProfessionals()`, no se creó un concepto de staff nuevo).
- **Stock crítico:** pestaña de solo lectura en `/inventario` (filtra `stock <= minStock` sobre `useInventoryList`), pensada para que el futuro dashboard (ítem 9 del backlog) la consuma como KPI sin duplicar la lógica.
- **UI:** `/inventario` se organiza en pestañas (Insumos / Compras / Esterilización / Stock crítico) sobre el mismo `Tabs` ya usado en `patient-detail-page.tsx`; no se agregaron rutas nuevas.

### Reportes y dashboard

**Conectados a la API con el plan 10 (2026-11-21).** Recurso con el estándar: `reports.contract.ts`, `.http.ts` (`GET /reports/summary|agenda|productivity|treatments|inventory?from&to`, sin mapeo porque el back usa las formas de `report.types.ts`) y `.api.ts`. Las consultas pasan el `signal`: cambiar de periodo cancela la anterior.

- **Periodo:** `ReportPeriod { from, to }` en `YYYY-MM-DD`, inclusivo, hora local. Presets en `reports/lib/period.ts`: `semana`/`mes`/`año` usan el fin de calendario (incluyen citas futuras ya programadas; la etiqueta es "citas en el periodo", no "realizadas"), `últimos 30 días` es rodante hasta hoy. Campo de fecha que filtra cada entidad: citas → `start`, pacientes nuevos → `createdAt`, asignaciones → `startDate` (fecha pura, se parsea con `parseLocalDate` para evitar el desfase UTC), órdenes de compra y movimientos → `createdAt`, notificaciones → `sentAt`. **Periodo inválido:** `periodError` aplica las reglas del back (fechas obligatorias, la final igual o posterior a la inicial, máximo 366 días) y el selector muestra el mensaje junto a las fechas (`#reportPeriodError`, campo con `aria-invalid`); las pestañas siguen con el último periodo válido, así que nunca se pide uno inválido. Si el servidor igual responde `400` con `errors.from`/`errors.to` (`serverPeriodError`, leído de `useReportsSummary`), se muestra en el mismo lugar.
- **KPIs puntuales vs por periodo:** `patientsTotal` y `criticalStockItems` ignoran el periodo (son el estado actual); el resto filtra. `noShowRate = noShow / (completadas + noShow)`; `completionRate = completadas / (programadas − canceladas)`.
- **Ingreso estimado** en tratamientos = suma del costo cobrado (`assignmentPrice`: `price` de la asignación o, en las anteriores, el precio del catálogo) de las asignaciones completadas. Es provisional y está etiquetado así en la UI: no existe módulo de facturación (ítem 8 del backlog).
- **Recálculo:** los hooks usan `refetchOnMount: "always"` en vez de invalidarse desde las mutaciones de otros módulos — la dependencia queda unidireccional (reports lee, nadie conoce a reports).
- **CSV:** `shared/lib/csv.ts` (`downloadCsv(filename, rows, columns)`) genera el archivo en el navegador con BOM para que Excel abra acentos; cabeceras en español y orden determinista vía `columns`.
- **Fuera de alcance (deliberado):** pagos pendientes / salud financiera (ítem 8) y rendimiento por sede (ítem 10) — no se muestran placeholders. Productividad por sesiones de tratamiento tampoco es posible: `TreatmentAssignment` no registra `professionalId`.

### Notificaciones a pacientes

**Conectadas a la API con el plan 8 (2026-11-21).** Recurso con el estándar: `notifications.contract.ts`, `.http.ts` y `.api.ts`. `logAppointmentEvent` salió del contrato: el servidor crea las notificaciones de las citas.

- **Centro de alertas:** con la API, **una sola petición** cada 5 minutos, `GET /alerts` (`alertsFromSnapshot` en `use-global-alerts.ts`), con los mismos ids de alerta para conservar las leídas.
- **Historial:** cada fila trae `patientName` y `message`; con la API no se leen los pacientes. El servidor pagina y filtra (nombre o cédula, canal, estado, tipo y días de la clínica); los cuatro indicadores salen de `GET /messaging/messages/summary` (todo el historial, sin leerlo). El enlace de una alerta de envío fallido (`?envio=`) pide solo esa notificación (`?id=`).
- **Servicio de mensajería (MSG-01, 2026-11-30):** el historial pasó de `/notifications` a `/messaging/messages` (`notifications.http.ts`). Tipo nuevo `reprogramacion_cita` ("Cambio de horario") y estado `descartada` ("Descartado": la cita se canceló o se reprogramó antes del envío; solo aparece si se filtra por él). En el historial, un mensaje fallido tiene el botón **Reintentar** (`useRetryMessage`, `POST /messaging/messages/:id/retry`; el `409` del servidor sale en un aviso). Pestaña nueva **Estado del servicio** (`messaging-service-status.tsx`, `useMessagingStatus`): por canal, si está activo, el proveedor, el remitente, el último envío, el último error y los pendientes; con el módulo `administracion` (y fuera de la demostración), **Enviar prueba** (`useSendTestMessage`, `POST /messaging/test`). En la demostración el estado sale apagado (`demoNotificationsApi.getStatus`).
- **Enlace para elegir la contraseña por correo (MSG-01):** "Gestionar acceso" (`account-access-dialog.tsx`) tiene la casilla **Enviar también por correo** (marcada por defecto), al crear la cuenta y en las acciones de contraseña: manda `sendEmail` en `POST /users` y `POST /users/:id/password-link`. `PasswordLink` trae `emailQueued`, y `PasswordLinkDialog` dice "Se envió por correo a …" o, si se pidió y el correo no está configurado, que hay que copiar el enlace.
- **Vista previa de mensajería:** con la agenda en la API, pide solo las citas de hoy a 30 días.
- **Plantillas por tipo y canal (MSG-02, 2026-12-01):** la pestaña "Plantillas de mensajes" (`notification-template-editor.tsx`) lista **todas** las plantillas de `GET /messaging/templates` (`useMessageTemplates`), agrupadas en avisos a pacientes y correos al personal, cada una con su canal y las etiquetas "Solo lectura" o "Inactiva". La elegida muestra cuándo se envía, el interruptor **Enviar este mensaje** (`active`), el asunto (en correo) y el mensaje, los botones de las variables que admite su tipo (se insertan en el campo donde estaba el cursor), las **variables que usa** en orden con su origen y su texto de respaldo, y la vista previa. Las del personal se ven sin poder editarse. Cambiar de plantilla con cambios sin guardar pide confirmación. Guarda con `useSaveMessageTemplate` (`PUT /messaging/templates/:id`), que reemplaza la plantilla en la lista; antes de enviar, el editor revisa las variables con las mismas reglas que el servidor (`templateVariableIssue`), y los `400` del servidor salen en su campo.
- **Variables (MSG-02):** en modo real, el catálogo sale de la API; en la demostración, de `lib/message-template-defaults.ts` (los mismos datos iniciales que el servidor), y `demoNotificationsApi` guarda las plantillas por organización (la plantilla única anterior pasa al recordatorio). `lib/message-template.ts` usa las mismas reglas que el servidor: variantes con llaves (se convierten al guardar), textos de respaldo ("la clínica", "por confirmar") y formato de fecha y hora ("12 de septiembre", "10:00 am"), para que la vista previa coincida con lo que se envía. Ya no existen `[sede]` ni las variantes con llaves en el editor. La vista previa con una cita existente (y el enlace manual de WhatsApp) solo aparece en los avisos de citas.
- **WhatsApp (MSG-03, 2026-12-01):**
  - **Tipos:** canal `whatsapp` ("WhatsApp"; `sms` queda solo para el historial viejo), estados `entregada` ("Entregado") y `leida` ("Leído"), y en `NotificationLog` `deliveredAt`, `readAt`, `fallbackOfId` y `contingency` (`contingencyLabels`). `MessageTemplate.provider` trae el nombre, el idioma y el estado en Meta (`providerStatusLabels`).
  - **Historial:** filtros por el canal y los estados nuevos; debajo del estado, cuándo se entregó y se leyó, "Enviado por correo porque …" y el enlace al WhatsApp que falló (`?envio=`). Debajo de los indicadores, los enviados y fallidos por canal, los entregados y leídos de WhatsApp y cuántos salieron por correo en vez de WhatsApp (`GET /messaging/messages/summary`, que ahora trae `delivered`, `read`, `byChannel` y `byContingency`).
  - **Plantillas:** las 4 de WhatsApp salen en la lista con su estado en Meta (insignia). `whatsapp-template-form.tsx`: el texto de Meta es de solo lectura; se editan el nombre en Meta, el idioma y la variable de cada `{{n}}` (`whatsAppTemplateSchema`), y "Enviar este mensaje" solo se puede encender si está aprobada. "Copiar texto" (para crearla en Meta) y "Sincronizar con Meta" (`useSyncWhatsAppTemplates`, `POST /messaging/templates/whatsapp/sync`, módulo `administracion`). La vista previa cambia cada `{{n}}` por su variable (`whatsAppTextWithVariables`) y usa la misma vista previa que el correo.
  - **Estado del servicio:** WhatsApp primero, con el proveedor, el número, el nombre verificado, la calidad y el último evento de Meta; "Enviar prueba" por WhatsApp a un celular (el recordatorio aprobado con datos de ejemplo).
  - **Alertas:** la etiqueta del canal sale de `notificationChannelLabels`, y una plantilla de WhatsApp rechazada o pausada es una alerta (`templateProblems` de `GET /alerts`) que lleva a las plantillas.
  - **Pacientes:** "Notificaciones habilitadas" dice "Acepta recibir confirmaciones y recordatorios de sus citas por WhatsApp o correo.", y si el teléfono no es un celular, el formulario avisa que los avisos irán por correo (`shared/lib/phone.ts`, la misma regla que el servidor; prueba en `tests/unit/phone.test.mjs`). `Patient.notificationsConsentAt` lo pone el servidor.
  - **Demostración:** tiene las 4 plantillas de WhatsApp (`defaultWhatsAppTemplates`), sin conexión con Meta: sincronizar responde que no está conectada.

- **Preferencia por paciente:** `Patient` tiene un campo `notificationsEnabled: boolean`, editable como switch en `modules/patients/pages/patient-form-page.tsx` (crear y editar). El backend debe crear los pacientes con `notificationsEnabled: true` por defecto.
- **Estado de una cita puntual:** `AppointmentDetailDialog` (`modules/appointments/components/appointment-detail-dialog.tsx`) consulta `useAppointmentNotifications(appointmentId)` del módulo `notifications` para mostrar si el paciente ya fue notificado de esa cita (y cuándo). Es un ejemplo del patrón ya usado en `appointments-calendar-page.tsx` de importar hooks de otro módulo de dominio directamente en vez de duplicar lógica.
- **Reporte:** `modules/notifications/pages/notifications-report-page.tsx` lista el historial (`GET /messaging/messages`), paginado en el servidor y filtrable por nombre/identificación del paciente, canal, estado, tipo y rango de fechas (`dateFrom`/`dateTo`). Restringido a los roles `admin` y `recepcion` (mismo criterio de acceso que `inventory`, ajustar si el negocio lo requiere distinto).
- **Plantillas:** `modules/notifications/components/notification-template-editor.tsx` (en la misma página `/notificaciones`) edita las plantillas por tipo y canal (`MessageTemplate`, `GET /messaging/templates` y `PUT /messaging/templates/:id`; ver MSG-02 arriba).

### Historia clínica odontológica

**Conectada a la API con el plan 7 (2026-11-21).** Recursos con el estándar: `clinical-history.contract.ts`, `.http.ts` y `.api.ts`; el archivo clínico, en `archive/archive.contract.ts`, `archive.http.ts` y `archive/api.ts`. No se usa IndexedDB.

- **Registro de la atención:** `clinicalHistoryApi.registerEncounter` → `POST …/patients/:patientId/encounters/register`, una sola transacción (tratamientos realizados con sus insumos, atención, historia y cita). Reintentar con el mismo `encounter.id` no duplica. La "Secuencia de registro" por pasos que se describe más abajo es la de la rama `jf/front-demo-mocks`; aquí la hace el servidor.
- **`references`:** `GET /clinical-history/patients/:id` trae los nombres de tratamientos y profesionales que usa la historia, también los inactivos; `record-workspace.tsx` los usa al imprimir cuando el catálogo cargado no los tiene.
- **Profesional por defecto:** `user.professionalId` (plan 1) y, si no hay, la coincidencia por nombre.
- **Archivo clínico con la API:** cada operación es una llamada que devuelve la historia o el catálogo; el SHA-256, los duplicados (`409` en `errors.file`) y los vínculos los resuelve el servidor. Adjuntar arma un `FormData` (`file`, los campos del borrador y un `tagIds` por etiqueta). Las miniaturas se generan en el navegador desde el original. Un original borrado por el protocolo de conservación (`410`) muestra "El archivo ya no está disponible".

Ítem 6 del backlog. Reemplaza al "historial clínico clásico" (formularios `clinical-history-{form,detail}-page.tsx`, retirados) y homologa el odontograma, que antes guardaba en IndexedDB sin API ni React Query.

**Ítem 13 (completado; los planes por sección se retiraron de [`backlog/`](../backlog/README.md) y quedan en el historial de git):** el modelo de visitas `borrador → cerrada` se reemplazó por una historia editable más atenciones inmutables. Lo que sigue describe el estado actual.

**Ítem 12 (completado; planes retirados de [`backlog/`](../backlog/README.md), quedan en el historial de git):** la historia y la atención incorporan los elementos del formulario en papel "Historia Clínica Odontológica Integral" ([`backlog/backlog_HC.md`](../backlog/backlog_HC.md), que hoy solo lista lo que falta). Decisiones: los datos del cliente se editan en la historia y son el mismo registro del paciente; los textos libres "Antecedentes médicos" y "Alergias" de la ficha se reemplazan por las secciones del formulario; la fase y la fecha prevista van en los propuestos de la historia; "Registrar atención" pasa a una página por pasos; el diagnóstico (CIE-10) es texto libre; cada atención guarda una copia de alertas, alergias y medicación.

- **Antecedentes (`types/background.types.ts` + `components/background-tab.tsx`):** secciones nuevas de `ClinicalRecord`, cada una con su esquema Zod y guardadas con "Guardar cambios":
  - `medicalBackground`: 19 antecedentes con tipo personal / familiar (ambos posibles), detalle obligatorio en hospitalizaciones, cirugías y "Otro" cuando están marcados, y "Niega antecedentes relevantes" excluyente (error de validación si se combina).
  - `allergiesAndMedication`: listas dinámicas de alergias (alergia / reacción obligatoria, sustancia, manifestación) y de medicación (medicamento obligatorio, dosis, indicación), más 8 alertas.
  - `habits`: 6 factores Sí / No (`ChoiceButtons`; la respuesta se puede quitar) con sus características al marcar "Sí"; bruxismo Diurno / Nocturno / Ambos; higiene con calidad, cepillados por día y "Elementos que usa" (lista **provisional**, marcada como tal).
  - `dentalBackground` (14 casillas + texto) y `periodontalBackground` (los 10 elementos nuevos de la sección 18). Los repetidos (movilidad, tratamiento periodontal, tabaco, diabetes, higiene deficiente) se muestran con su valor y "ya registrado en …", que lleva a la sección original.
  - Controles compartidos en `components/form-controls.tsx` (`ChoiceButtons`/`ChoiceField` como `radiogroup`, `CheckboxItem`, `CheckboxListField`, `NumberField` con vacío = `null`, `TextField`), conectados por nombre al formulario del contexto: los usan la historia y la atención.
- **Alertas visibles (`components/medical-alerts.tsx`, `medicalAlertsOf` en `lib/record.ts`):** franja "Alertas médicas" con las alertas marcadas y las alergias ("Alergia: Ibuprofeno (Urticaria)") de la historia **guardada**, en el encabezado de la historia, en "Registrar atención" y en el resumen de la ficha del paciente. No aparece si no hay ninguna.
- **Datos del paciente (`lib/patient-data.ts` + `components/patient-data-tab.tsx`):** pestaña con los 18 "Datos del Cliente". El formulario de la historia es `recordFormSchema.extend({ patient })`; la sección "Datos del paciente" entra en la barra de cambios y en la confirmación. Al guardar, primero `useUpdatePatient` (paciente completo: lo que no se edita en la historia queda como estaba) y luego la historia; si el paciente falla, no se guarda nada y los errores se muestran en `patient.*`. Edad calculada; N.° de historia, fecha de apertura y de actualización de solo lectura.
- **Pacientes:** `patientSchema` suma `maritalStatus`, `occupation`, `company`, `nationality`, `city` y `emergencyContactRelationship`, y quita `medicalHistory` y `allergies`. `Patient.clinicalRecordNumber` (`HC-000123`, `formatClinicalRecordNumber`) lo asigna el servidor en el alta y no se edita. `toPatientFormValues` arma los valores del formulario: el formulario de Pacientes conserva los datos básicos (lo usa recepción) y lleva ocultos los que se editan en la historia, para no borrarlos al guardar. La ficha (`patient-detail-page.tsx`) muestra la tarjeta "Datos del cliente" (N.° de historia, edad, estado civil, ocupación, empresa, nacionalidad), la ciudad y el parentesco del contacto de emergencia; para admin y médico, el aviso "se editan en la historia clínica" con el enlace.
- **Declaración de veracidad (`components/truth-declaration-card.tsx`):** en la pestaña "Consentimiento y declaración", debajo del consentimiento de datos. Texto fijo, aceptación (exige paciente / representante, C.I. y fecha no futura), profesional tratante y su registro profesional (`Professional.registrationNumber`, de solo lectura aquí: se edita en `/administracion`). Las firmas quedan "Pendiente de definir". Mientras no esté aceptada, el encabezado muestra "Declaración de veracidad pendiente".
- **Plan por fases (`lib/plan.ts`, `treatment-plan-tab.tsx`, `plan-item-form.tsx`):** cada propuesto suma `phase` (7 fases del papel o vacío = "Sin fase") y `plannedDate` (opcional; al agregar debe ser hoy o futura). La tabla se agrupa por fase (`groupPlanByPhase`, "Sin fase" al final), con total por fase y total estimado; fase y fecha se editan en cada fila.
- **Exámenes complementarios:** los tipos de archivo pasan a ser los del papel (`examKindItems` + consentimiento + otro documento); los anteriores se convierten al leer (radiografía → periapical, fotografía → fotografías clínicas, documento → otro). Los exámenes solicitados en una atención quedan en `record.examRequests` (`pendiente | recibido`, con la atención que los pidió) y se muestran en "Fotos y documentos" → "Exámenes solicitados" con "Ver atención" y "Subir resultado", que adjunta el archivo con el tipo del examen y lo marca "Recibido" (se guarda con "Guardar cambios"; quitar ese archivo lo devuelve a pendiente). La interconsulta es el examen `interconsulta` (especialista o motivo obligatorio).
- **Registrar atención por pasos (`pages/register-encounter-page.tsx`, `components/register-encounter-form.tsx`, `components/encounter-steps/*`):** ruta `/historial-clinico/paciente/:patientId/atencion/nueva` (admin y médico; `?cita=` precarga la cita). Pasos: Motivo (cita, fecha, profesional, motivo, enfermedad actual) · Signos vitales y riesgo (PA `120/80`, FC, FR, SpO₂, temperatura, peso y talla con rangos, IMC calculado, ASA, riesgos e "Interconsulta requerida", que agrega el examen solicitado) · Examen clínico (extraoral e intraoral Normal / Alterado / No evaluado con hallazgo obligatorio en Alterado y "Marcar todo como normal", dolor EVA, riesgo de caries y periodontal) · Diagnóstico y pronóstico (lista de diagnósticos, al menos uno, con sugerencias de las secciones caries y diagnósticos del resumen del odontograma guardado; pronóstico; diagnóstico periodontal 2017 con factores modificadores y referencia a tabaco y diabetes de la historia; dientes perdidos por periodontitis; intervalo de mantenimiento, que sugiere el próximo control si está vacío) · Tratamientos y evolución (procedimientos, tratamientos realizados con costo editable, materiales / anestesia / lote, exámenes solicitados, hallazgos, evolución, observaciones, próximo control) · Revisión (resumen con "Editar" por sección). "Siguiente" valida solo los campos del paso (`form.trigger`); "Guardar atención" (en todos los pasos) valida todo y lleva al primer paso con errores. "Cancelar" y "Volver a la historia" piden confirmación si hay algo escrito, y el navegador avisa al cerrar o recargar. El encabezado muestra edad, N.° de historia y la franja de alertas.
- **Entrada a la página:** el botón del encabezado y "Registrar atención" de la pestaña Citas navegan a la página; si la historia tiene cambios sin guardar, un diálogo ofrece "Guardar cambios y continuar", "Descartar y continuar" o "Volver", porque la atención copia el odontograma **guardado**. `?cita=` en la historia, sin atención para esa cita, redirige a la página.
- **Modelo de la atención (`types/encounter-assessment.types.ts`):** `encounterFormSchema` suma `presentIllness`, `vitals`, `asa`, `riskAssessment`, `extraoralExam`, `intraoralExam`, `pain`, `cariesRisk`, `periodontalRisk`, `diagnoses` (reemplaza a `diagnosis`), `prognosis`, `periodontalDiagnosis`, `maintenanceInterval`, `materials`, `requestedExams` y `examFindings`; `ClinicalEncounter` y `CreateEncounterInput` suman `clinicalSnapshot` (alertas, alergias y medicación de la historia guardada; `null` en las atenciones anteriores). Valores iniciales en `emptyEncounterValues` (`lib/encounter.ts`). `diagnosisSummary` une los diagnósticos con "·" para la lista global, el resumen del paciente y los documentos; `EncounterListItem` trae `diagnoses`.
- **Resumen de la atención (`lib/encounter-summary.ts` + `components/encounter-summary.tsx`):** `encounterSections` arma las secciones con datos, agrupadas como los pasos (omite lo vacío y lo "No evaluado"). Lo usan la revisión, la tarjeta de la atención (diagnóstico, "Alertas al momento de la atención" y "Detalle de la atención" desplegable) y el PDF de la atención.
- **Índices periodontales (`lib/chart-indicators.ts`):** suma `maxProbingDepth` y `maxAttachmentLoss` (por sitio sondeado, profundidad + margen gingival). La pestaña de evolución los muestra, junto con "Perdidas por periodontitis" (dato de la última atención que lo registró) y las recesiones como defectos mucogingivales, y grafica la evolución de ambos máximos.
- **Exportación:** el documento de la historia suma las alertas destacadas al inicio, los datos del paciente, los antecedentes, el plan por fases con fecha prevista, la declaración de veracidad y los exámenes solicitados. El de la atención sigue el orden del papel con las secciones de `encounterSections`, los tratamientos, las alertas al momento de la atención, el odontograma y las notas.
- **Por confirmar con la clínica:** lista definitiva de "Elementos que usa" (higiene oral); nivel de inserción dentro del periodontograma (requiere modificar la librería); fila "Signo" del periodontograma y firmas; relación del pronóstico por pieza con el odontograma.

- **Modelo (`types/clinical-history.types.ts`):** `ClinicalRecord` es la historia del paciente, siempre editable: `chart` (odontograma y periodontograma actuales, `ChartSnapshot`), `plan` (tratamientos propuestos: tratamiento del catálogo y pieza), `dataConsent` (consentimiento de almacenamiento y tratamiento de datos: estado `pendiente | aceptado | rechazado`, quién firma, nombre, cédula, fecha y documento firmado opcional) y `attachments`. `revision` implementa concurrencia optimista: cada guardado envía la revisión que leyó y un desfase responde `409`. `ClinicalEncounter` es una atención inmutable: fecha (hoy o anterior), profesional, cita opcional, motivo, diagnóstico, procedimientos, evolución, observaciones, próximo control, `performedTreatments` (tratamiento, pieza, costo y asignación), `chartSnapshot` (copia del odontograma al guardarla) y `addenda` (notas aclaratorias). `getRecord` devuelve `PatientClinicalHistory { record, encounters }`. La librería del odontograma solo se importa con `import type` fuera de `embed/`.
- **API (`api/clinical-history.api.ts`):** `listEncounters`, `getRecord`, `saveRecord` (`409` por revisión, `400` con `fieldErrors`), `createEncounter` (idempotente por `id`, `409` si la cita ya está en otra atención), `addEncounterNote`, `uploadAttachment` y `getAttachmentFile`. Queries: `useEncountersList`, `useClinicalHistory`, `useSaveRecord` (actualiza la caché sin refetch), `useRegisterEncounter`, `useAddEncounterNote`, `useUploadAttachment`, `useAttachmentFile`.
- **Rutas:** `/historial-clinico` es la lista global de **atenciones** (búsqueda por paciente, motivo o diagnóstico; filtros de paciente con `?pacienteId=` y profesional; sin filtro ni columna de estado). Clic en una fila → `/historial-clinico/paciente/:patientId?atencion=:id`. `/historial-clinico/paciente/:patientId` es la historia del paciente (carga diferida); `?atencion=` abre la pestaña Atenciones con esa atención resaltada, y `?visita=` (enlaces anteriores) se trata igual, porque las visitas convertidas conservan su id. Las rutas antiguas redirigen (`pages/clinical-history-redirects.tsx`): `/…/paciente/:patientId/odontologia` → historia del paciente, `/historial-clinico/nuevo?pacienteId=` → historia del paciente, `/historial-clinico/:id` y `/:id/editar` → lista. Todas viven dentro de `ProtectedRoute allowedRoles={["admin", "medico"]}`.
- **Página del paciente (`pages/patient-clinical-history-page.tsx` + `components/record-workspace.tsx`):** la historia se edita al abrirla, sin pasos previos. Encabezado (`record-header.tsx`) con "Volver al paciente" y el aviso "Consentimiento de datos pendiente" mientras el consentimiento guardado siga pendiente. KPIs: atenciones registradas, tratamientos realizados, próximo control (de la última atención) y sangrado al sondaje. Un único `useForm` con `recordFormSchema` y `FormProvider`; cada pestaña usa `useFormContext`. Pestañas editables: odontograma (`odontogram-frame.tsx`, siempre montado y, en las otras pestañas, oculto con `invisible` pero con su tamaño real, porque la librería mide el editor para exportar la imagen), plan de tratamiento (`treatment-plan-tab.tsx` + `plan-item-form.tsx`), consentimiento de datos (`data-consent-tab.tsx`) y fotos y documentos (`attachments-tab.tsx`). Pestañas de solo lectura: atenciones (`encounters-tab.tsx`) y evolución periodontal (`periodontal-evolution-tab.tsx`). Debajo, la exportación (`export-card.tsx`).
- **Guardado con confirmación (sin autoguardado):** el último estado guardado se compara por sección (`changedSections` en `lib/record.ts`). Si hay diferencias aparece una barra fija "Tienes cambios sin guardar en …" con "Descartar cambios" y "Guardar cambios". Guardar valida con Zod (errores en línea, punto en la pestaña afectada y salto a la primera) y abre un `ConfirmDialog` que nombra las secciones modificadas. El primer estado que emite el odontograma al cargar se toma como punto de partida, para que abrir la historia no cuente como cambio. Descartar vuelve a montar la historia desde la caché, en la misma pestaña. Un `409` muestra un `Alert` con "Recargar historia". Con cambios pendientes, el navegador avisa al cerrar o recargar (`beforeunload`) y "Volver al paciente" pide confirmación; la app usa `BrowserRouter`, que no soporta `useBlocker`, así que la navegación por el menú lateral no se bloquea. `useClinicalHistory` usa `refetchOnWindowFocus: false` para que un refetch no pise los cambios en edición.
- **Plan de tratamiento:** lista sencilla de tratamientos propuestos (del catálogo de tratamientos activos, con pieza o zona y precio) y su total estimado; sin estados ni sesiones. Los ítems de texto libre de versiones anteriores se conservan con la etiqueta "Texto libre anterior". Al registrar un propuesto en una atención, sale de esta lista.
- **Consentimiento de datos:** uno por paciente. Muestra un texto provisional (`dataConsentText`) hasta que la clínica entregue el texto legal. Si no está pendiente, nombre, cédula y fecha (no futura) son obligatorios. El documento firmado se sube como adjunto de tipo `consentimiento` y queda también en «Fotos y documentos»; si se quita de ahí, el consentimiento deja de apuntarlo. Se retiró la pestaña de consentimientos por procedimiento.
- **Registrar atención:** ver el bloque del ítem 12 (página por pasos). Se retiraron `register-encounter-dialog.tsx` y `encounter-fields.tsx`; los campos del paso 1 están en `encounter-steps/step-reason.tsx`. Valores por defecto: fecha de hoy, profesional del usuario logueado (`use-default-professional.ts`) y, con `?cita=`, la cita con su fecha y su profesional (preseleccionada una sola vez). Solo se ofrecen citas del paciente sin atención y de hoy o antes. El formulario usa `noValidate` para que el `max` de la fecha no bloquee la validación de Zod. La confirmación ("Volver" / "Confirmar y guardar") recuerda que la atención no se podrá modificar y resume tratamientos, propuestos que salen, exámenes que quedan pendientes y la cita que pasará a «Completada».
- **Secuencia de registro (`useRegisterEncounter` en `clinical-history.queries.ts`):** parte de la historia guardada. 1) registra cada tratamiento realizado con `treatmentsApi.createAssignment` (ya completado, una sesión; descuenta insumos y aparece en Finanzas; idempotente por `sourceKey` = atención + tratamiento); 2) crea la atención con las copias del odontograma (`chartSnapshot`, con la fecha de la atención como fecha del examen) y de alertas (`clinicalSnapshot`) y los tratamientos con su `assignmentId`; 3) en la historia, quita los propuestos registrados y agrega los exámenes solicitados como pendientes (no fatal: si falla, aviso); 4) pasa la cita vinculada a "completada" si estaba programada o confirmada (no fatal). El id de la atención se genera en el frontend antes de guardar (`createEncounter` es idempotente por `id`). Un error con campos (por ejemplo, cita ya usada) se muestra en el formulario y lleva a su paso. Al terminar, la página vuelve a la historia en `?atencion=:id`, pestaña Atenciones.
- **Atenciones (`encounters-tab.tsx`):** tarjetas de la más reciente a la más antigua con motivo, diagnóstico, procedimientos, evolución, observaciones, tratamientos realizados con su costo, próximo control y sus notas aclaratorias; sin editar ni eliminar. Botones por atención:
  - **"Ver odontograma"** (`EncounterChartDialog` en `encounter-chart.tsx`): la copia de ese momento en un editor de solo lectura.
  - **"Imprimir / Guardar PDF"**: la ventana se abre dentro del clic; `EncounterPrinter` monta un editor oculto con la copia (con su tamaño real, para que la librería pueda dibujar la imagen), captura el PNG y escribe `encounterDocument` (`lib/dental-export.ts`): datos clínicos, tratamientos realizados con su total, imagen y resumen del odontograma y notas aclaratorias. Si el editor no carga en 30 s, el documento sale sin la imagen.
  - **"Agregar nota aclaratoria"** (`encounter-note-dialog.tsx`): texto de al menos 10 caracteres, autor (usuario logueado) y fecha; se confirma antes de guardarse ("no se podrá modificar ni eliminar") y aparece debajo de la atención.
- **`?cita=`:** si la cita ya tiene atención, se abre esa atención; si no, redirige a "Registrar atención" con la cita preseleccionada. El botón "Abrir historia clínica" del detalle de la cita ya navega así.
- **Pestaña "Citas" (`patient-appointments-tab.tsx`):** citas del paciente de la más reciente a la más antigua (fecha y hora, profesional, tratamiento, consultorio, estado y observaciones = `notes` de la cita), de solo lectura. Si la cita tiene atención: "Ver atención". Si no tiene y está programada, confirmada o completada: "Registrar atención" abre la página con esa cita preseleccionada; si la cita es futura muestra "Próxima cita", porque una atención no puede tener fecha futura. Usa `appointmentsApi.listByPatient` + `useAppointmentsByPatient` (clave `appointmentsKeys.byPatient`, bajo `lists()`: se invalida con la agenda y al completar la cita). `use-patient-appointment-options.ts` también usa este listado. La variante del `Badge` por estado se movió a `appointmentStatusVariants` (`appointment.types.ts`) y la comparten la agenda y la historia.
- **Indicadores (`lib/chart-indicators.ts`):** funciones puras sobre el payload del odontograma (la librería no exporta sus cálculos): piezas presentes, ausentes e implantes, piezas con caries, sitios sondeados, sitios con bolsa ≥ 4 mm, recesiones, % de sangrado al sondaje, índice de placa de O'Leary y piezas con movilidad, furcación y cálculo. La pestaña de evolución periodontal los muestra para el estado actual y grafica su evolución con Recharts (`periodontal-evolution-chart.tsx`): un punto por atención (su `chartSnapshot`) más el punto "Actual" de la historia.
- **Odontograma en iframe:** el editor corre en `/odontogram.html` (`embed/odontogram-entry.tsx`) para aislar sus estilos y dependencias pesadas. Se comunica con la página por `postMessage` en el canal `clinicapp:odontogram` (`ready`, `init`, `initialized`, `change`, `theme`, `theme-change`, `error`, y `capture-image` → `image` para pedir la imagen del odontograma). `odontogram-frame.tsx` recibe `source: { chart, date }` y envía al iframe los tokens reales del tema (`--background`, `--card`, `--foreground`, `--muted-foreground`, `--border`, `--primary`, `--chart-2`), que `embed/odontogram-theme.css` usa como variables `--clinic-*`, así que sigue el modo claro/oscuro de la app.
- **Exportación (`lib/dental-export.ts` + `components/export-card.tsx`):** "Imprimir / Guardar PDF" y "Documento de la historia" generan el mismo documento HTML (todo dato del usuario se escapa): odontograma actual con su **imagen incrustada** como PNG, tratamientos propuestos, consentimiento de datos, archivos y listado de atenciones (fecha, profesional, motivo, diagnóstico y tratamientos realizados con su pieza). La imagen la dibuja el exportador de la propia librería (`exportImage`), que entrega un SVG independiente del tema a un enlace de descarga; al recibir `capture-image`, el iframe intercepta solo ese clic y devuelve el PNG en vez de descargarlo, y reintenta si la librería está ocupada con otra exportación. Durante la captura se oculta el aviso de progreso de la librería y los números de las piezas se fuerzan a un color oscuro, porque el fondo de la imagen siempre es blanco. Si no se obtiene la imagen, el documento sale igual con el aviso "Imagen del odontograma no disponible". La ventana de impresión se abre dentro del mismo clic, para que el navegador no la bloquee, y se imprime cuando la imagen termina de cargar. El menú «Exportar» del editor no cambia: sigue ofreciendo su propio informe PDF, imágenes, SVG y FHIR. "Historia completa JSON" exporta `{ record, encounters }`.
- **Detalle del paciente:** la pestaña "Historial clínico" muestra `components/patient-clinical-summary.tsx` (alertas médicas, "Niega antecedentes" si corresponde, atenciones registradas, última atención con sus diagnósticos, próximo control y tratamientos realizados) con un único botón "Abrir historia clínica".
- **Integración con Tratamientos y Finanzas:** `TreatmentAssignment` tiene `tooth`, `sourceEncounterId` y `sourceKey` opcionales (vacíos en las asignaciones antiguas). `createAssignment` recibe `treatmentId`, `patientId`, `date`, `tooth`, `sourceEncounterId`, `sourceKey` y `price` (costo cobrado en la atención), y crea la asignación completada (una sesión de una). `treatmentsApi` suma `listAssignmentsByPatient`; se quitaron `advanceSession` y `useAdvanceSession`. `TreatmentAssignment.price` es opcional: las asignaciones anteriores no lo tienen y usan el precio del catálogo (`assignmentPrice` en `treatment.types.ts`). Finanzas (`getTreatmentFinancialSummary`: valor total, saldo pendiente y responsabilidad del paciente, con el costo de la asignación más reciente de ese tratamiento y paciente), el detalle del catálogo (columna "Costo") y Reportes usan ese costo.
- **Tratamientos realizados en la atención (`performed-treatments-field.tsx`):** sección del formulario "Registrar atención" (no es un `<form>` propio porque vive dentro del de la atención). Los tratamientos propuestos de la historia (tal como están en pantalla) aparecen como atajos; al agregarse conservan su id, y así la secuencia sabe cuáles quitar de los propuestos. Los propuestos inactivos en el catálogo o de texto libre quedan deshabilitados. También se agregan tratamientos activos del catálogo con pieza o zona. Cada uno parte del precio del catálogo y su costo se puede ajustar en la tabla (`CostInput`: número ≥ 0, obligatorio; si difiere, muestra "Catálogo: $…" debajo; el error se muestra en la fila y se revalida al corregir); la tabla muestra el total de la atención (`sumCosts` en `lib/record.ts`). La confirmación resume cuántos tratamientos se registran, por cuánto y cuántos salen de los propuestos. No se valida deuda.
- **Pestaña "Tratamientos" (`performed-treatments-tab.tsx`):** tratamientos realizados al paciente, tomados de sus atenciones, del más reciente al más antiguo (fecha, tratamiento, pieza, profesional, costo y total), con "Ver atención". Las asignaciones antiguas con varias sesiones muestran su progreso (`usePatientAssignments`).
- **Detalle del catálogo (`treatments/pages/treatment-detail-page.tsx`):** "Pacientes que recibieron este tratamiento", de solo lectura: paciente, fecha, pieza o zona, estado (progreso en las asignaciones antiguas) y "Ver atención" (solo para `admin` y `medico`). Se quitó "+ Sesión".
- **Pruebas (modo demostración, rama `jf/front-demo-mocks`):** `front/tests/dental-history.spec.ts` (Playwright, 8 pruebas; cada una en un contexto nuevo con IndexedDB vacía):
  - **Historia editable:** sin barra al abrir; odontograma y periodontograma en el iframe con el tema de la app; tratamiento propuesto; consentimiento con validación (salto a la pestaña con errores); adjunto con el tipo nuevo por defecto; confirmación que nombra las secciones; recarga; "Descartar cambios"; JSON; documento (con datos del paciente y plan por fases) y "Imprimir / Guardar PDF" con la imagen del odontograma; menú «Exportar» del editor; descarga del adjunto; evolución periodontal con profundidad (5 mm) y pérdida de inserción (7 mm) máximas; aislamiento por paciente.
  - **Antecedentes, alertas, datos del paciente, declaración y plan por fases:** conversión del texto libre a "Otro"; "Niega" excluyente y detalle obligatorio; alergias y medicación con validación; alertas; hábitos y "ya registrado en"; N.° de historia y edad; declaración con validación y registro profesional; plan agrupado con totales y cambio de fase; confirmación con las seis secciones; franja de alertas; la ficha muestra lo editado en la historia y el formulario de Pacientes no lo borra; persistencia tras recargar.
  - **Registrar atención:** "Guardar cambios y continuar" desde la historia; los seis pasos con su validación (motivo, rangos y formato de signos vitales, IMC, interconsulta, hallazgo en Alterado, "Marcar todo como normal", diagnóstico obligatorio, intervalo con próximo control sugerido, costo editable); revisión y confirmación con "Volver"; tarjeta con copia de alertas y detalle; propuesto fuera del plan; exámenes solicitados pendientes y resultado recibido; nota aclaratoria; "Ver odontograma"; PDF en el orden del papel con datos escapados; JSON; la copia de alertas no cambia al editar los antecedentes; detalle del catálogo con el costo cobrado.
  - **Desde la cita (`?cita=`, rol médico):** redirección a la página, profesional y cita precargados, "Guardar atención" lleva al paso con errores, cita completada, pestaña Citas y reapertura en la atención existente.
  - **Conversión de visitas v2:** `?visita=` abre la atención convertida con su diagnóstico en la lista; propuesto "Sin fase"; tipo de archivo convertido; avisos pendientes.
  - **Sin `crypto.randomUUID`** (HTTP): ids UUID v4 del propuesto, del adjunto, de la alergia, de la atención y del diagnóstico; "Cancelar" con confirmación.
  - **Rutas antiguas** y lista global, y **recepción** (`/403` en la historia y en la página de la atención; la ficha muestra los datos del cliente sin alertas ni enlace a la historia).
- **Pendientes y limitaciones conocidas:**
  - La navegación por el menú lateral no se bloquea con cambios sin guardar (`BrowserRouter` no soporta `useBlocker`), ni en la historia ni en "Registrar atención"; solo el aviso del navegador y los botones propios de la página.
  - Una atención registrada sobre una historia sin odontograma guardado no tiene copia del odontograma ("Ver odontograma" no aparece).
  - Con el foco dentro del iframe del odontograma, Escape no cierra el diálogo "Ver odontograma" (se cierra con su botón).
  - Por confirmar con la clínica (ver [`backlog/README.md`](../backlog/README.md)): el texto legal del consentimiento de datos y si ese consentimiento debe registrarse también en la ficha del paciente.

## Autenticación y autorización

Conectada a la API con el plan 1 (2026-11-21). El recurso sigue el estándar de § Patrón de recurso de API: `auth.contract.ts`, `auth.http.ts` y `auth.api.ts`.

- **Login:** `modules/auth/pages/login-page.tsx` usa React Hook Form + Zod. `useLogin` llama a `POST /auth/login` y guarda `{ accessToken, user }` en el store de Zustand (`modules/auth/store/auth-store.ts`). El servidor deja además la cookie `httpOnly` de renovación `clinicapp_refresh`. **Recordarme** (`rememberMe`, sin marcar por defecto): sin marcar la cookie es de sesión (se borra al cerrar el navegador) y la sesión vence tras 12 horas sin uso; marcado dura 7 días desde el último uso. La ayuda junto a la casilla lo explica. Los errores (`401` credenciales, `403` cuenta desactivada, `429` demasiados intentos) se muestran con su mensaje.
- **Token solo en memoria:** el access token (15 min) nunca se guarda en `localStorage` ni `sessionStorage`, para que un XSS no pueda llevárselo.
- **Estado de la sesión:** el store tiene `status`: `checking` (al cargar con la API, mientras se pregunta al servidor), `authenticated` o `anonymous`. Con `checking`, `ProtectedRoute` y el login muestran "Comprobando la sesión…" (`session-checking.tsx`) en lugar de mandar al login antes de tiempo.
- **Arranque y renovación (`modules/auth/lib/session.ts`):** `startSession()` se llama una vez en `main.tsx`. Con la API:
  - instala el manejador de `401` de `http.ts` (`setUnauthorizedHandler`);
  - restaura la sesión con `POST /auth/refresh`: con `200` hay sesión, con `401` no.
- **Ante un `401`** de cualquier endpoint, salvo `/auth/login`, `/auth/refresh` y `/auth/logout`:
  - `renewSession()` llama a `POST /auth/refresh` **una sola vez** aunque fallen varias peticiones a la vez (promesa compartida), y la petición original se reintenta una vez con el token nuevo;
  - si otra petición ya renovó el token mientras esta viajaba, solo se reintenta;
  - si la renovación falla, `clearSession()` y `ProtectedRoute` lleva al login recordando la pantalla (`state.from`).
- **Cerrar sesión:** `useLogout` llama a `POST /auth/logout` (borra la cookie). Si falla, la sesión local se cierra igual. `clearSession` también vacía la caché de React Query.
- **Mi perfil:** `updateUserProfile` es asíncrono y llama a `PUT /auth/me/profile`; el perfil llega en `user.profile` del login y del refresh. La API solo acepta fotos PNG, JPG, WebP o GIF de hasta 400 000 caracteres: `auth.http.ts` pasa la foto por `fitImage(foto, avatarLimits)` (`shared/lib/fit-image.ts`), que la deja igual si cumple o la reduce a 512 px (o 256 px) y la recodifica en WebP. Antes de completar el perfil, guardar solo una foto da el `400` "El nombre completo es obligatorio": primero se guarda el nombre.
- **Usuario o correo (ADM-01, 2026-11-28):** el campo `email` del formulario de login es el identificador. `auth.http.ts` lo manda como `identifier` a `POST /auth/login` y a `POST /auth/password-recovery`, y la API decide por la `@` si busca por correo o por nombre de usuario. Ya no se traduce el usuario a correo con `localStorage` (`identityService.emailForAlias` se eliminó), así que entrar con el usuario funciona en cualquier navegador. El error de credenciales es "Correo, usuario o contraseña incorrectos"; una cuenta bloqueada responde `403` "Tu cuenta está bloqueada".
- **Nombre de usuario de la cuenta:** `AuthUser.username` (o `null`) llega del login, el refresh y `/me`. En "Mi perfil", con la API, se guarda con `PUT /auth/me/username` (`useAuthStore().updateUsername`); un usuario ocupado llega como `409` y se muestra en el campo. El correo es de solo lectura: solo lo cambia el admin. Nombres, apellidos y teléfono siguen en el navegador hasta ADM-05. `UsernameField` (`saas/components/controls.tsx`) consulta `GET /users/username-availability` (con espera de 500 ms) en lugar de revisar el navegador; en la demostración sigue la comprobación local.
- **Recuperar contraseña** (`/recuperar-contrasena`): `POST /auth/password-recovery` con el correo o el usuario (siempre `202`). La pantalla responde lo mismo exista o no la cuenta.
- **Restablecer contraseña** (`/restablecer-contrasena?token=…`, pública): el back arma el enlace con `{Auth:FrontendBaseUrl}/restablecer-contrasena?token=`. Pide la contraseña dos veces (8 a 128 caracteres) y envía `POST /auth/password-reset`. Con `204` lleva al login con el aviso "Contraseña actualizada"; con el `400` de enlace vencido o usado ofrece "Solicitar uno nuevo".
- **Solicitar acceso** (`/solicitar-acceso`): `POST /auth/access-requests` con `{ email, fullName, firstName, lastName, requestedUsername, institution, message }` (`prepareAccessRequest` une nombres y apellidos en `fullName`). Con la API (ADM-02, 2026-11-28) la solicitud solo se guarda en el servidor: ya no se copia al navegador de quien la pide (`identityService.request` queda para la demostración). Si el mismo correo vuelve a pedir acceso, el servidor actualiza su solicitud abierta.
- **Solicitudes de acceso** (`/accesos/solicitudes`, `saas/pages/access-requests-page.tsx`, solo admin): con la API lee `GET /access-requests` (`useAccessRequests`, recurso `auth/api/access-requests.*`). "Aprobar", "Rechazar" y "Volver a revisar" usan `PATCH /access-requests/:id/status`; la persona elegida al aprobar viaja como `suggestedUserId`, o `suggestedProfessionalId` si es un profesional sin cuenta (`professional:<id>` en el directorio). "Crear o vincular cuenta" abre `AccountAccessDialog` con la solicitud: una cuenta nueva se crea con `POST /users` y `accessRequestId` (el servidor la vincula en la misma operación); una cuenta existente se guarda y se vincula con `POST /access-requests/:id/link`. El servidor exige la solicitud aprobada (`409`). El diálogo de revisión muestra el mensaje, el último cambio y la cuenta vinculada.
- **`AuthUser.professionalId`:** el profesional de la agenda que corresponde al usuario, o `null`.
- **Rutas protegidas:** `modules/auth/components/protected-route.tsx` es un layout-route de React Router:
  - Comprobando la sesión → "Comprobando la sesión…".
  - Sin sesión → redirige a `/login`.
  - Sin perfil completo → `/perfil-usuario`.
  - Con sesión pero rol no permitido (`allowedRoles`) → redirige a `/403`.
- **Roles:** `admin`, `recepcion`, `medico` (ver `modules/auth/types/auth.types.ts`) son el **rol base** de la cuenta. Un rol que el front no conoce se rechaza al leer la sesión.
- **Módulos (ADM-03, 2026-11-28):** con la API, lo que cada cuenta puede usar lo deciden sus **roles de acceso**, y lo aplica el servidor en cada endpoint. La sesión trae `user.modules` (ids de la API como `historia_clinica`, calculados en el login y en cada renovación). `saas/lib/api-modules.ts` los traduce a las secciones de la pantalla ("Historia clínica"), que siguen siendo las etiquetas de `navigationSections`.
  - **Menú:** `canViewNavigationItem` (`saas/lib/navigation-visibility.ts`) muestra un ítem si su sección está en `user.modules`; `roles` de `nav-config.ts` solo se usa para rutas sin módulo.
  - **Rutas:** `ProtectedRoute` hace lo mismo con la ruta actual; `allowedRoles` queda para rutas sin módulo. Sin "Panel", el inicio (`/`) lleva a la primera pantalla permitida.
  - **Roles** (`/accesos/roles`, `CatalogManagement kind="role"`): con la API leen `GET /access-roles` (`useAccessRoles`, recurso `auth/api/access-roles.*`) y guardan con `POST`/`PUT /access-roles` (`useSaveAccessRole`, que además renueva la sesión por si el rol es propio). La columna "Usuarios" es `userCount`. Un error del servidor en `modules` se muestra en el selector de secciones.
  - **Gestionar acceso:** los roles elegidos viajan en `accessRoleIds` de `POST`/`PUT /users`; el rol base es el primer rol de sistema elegido. Los roles de sistema tienen ids fijos (`serverBuiltinRoleIds`). El directorio muestra los roles de `user.accessRoleIds` (`useRoleCatalog`, `serverAssignedRoles`).
  - Ya no se usan `serverStaffSettings[...].accessRoleIds` ni los roles del navegador en modo real; siguen para la demostración (`accessRoles`, `assignedRoles`, `defaultGrant`).
  - El servidor es la barrera real: el menú y las guardas solo evitan mostrar lo que igual respondería `403`.

## Comunicación con la API

Todo el tráfico HTTP pasa por `shared/lib/http.ts` (instancia única de Axios). Actualizado el 2026-11-20 con el plan 0 de `front/docs/planes-implementacion/`:

- **`withCredentials: true`:** el navegador manda y guarda la cookie `httpOnly` de renovación (`clinicapp_refresh`, ruta `/api/auth`). El CORS del back permite credenciales.
- **Interceptor de request:** agrega `Authorization: Bearer <token>` desde el store de auth.
- **Interceptor de response:**
  - Las peticiones canceladas (`signal`) se dejan pasar tal cual: no son errores para el usuario.
  - `401` → llama al manejador configurable (`setUnauthorizedHandler`). Por defecto limpia la sesión y redirige a `/login`. Con la API, `auth/lib/session.ts` lo reemplaza para renovar la sesión con `POST /auth/refresh` y reintentar la petición (§ Autenticación y autorización).
  - Cualquier otro error pasa por `normalizeProblem` (`shared/lib/api-problem.ts`) y sale como **un único `ApiError`** (`shared/types/common.ts`):
    - `message`, `status` y `fieldErrors` (lista plana `{ field, message }`), como antes;
    - además, `kind` (`validation`, `conflict`, `authentication`, `communication`, `internal`…), `code` y `traceId`.

    Acepta el `ValidationProblemDetails` de ASP.NET (`errors` como diccionario) y el formato de `back/ClinicApp.ErrorHandling` (`code`, `errors` como lista). Nunca muestra el detalle de un `500`. Un cuerpo de error en `Blob` (descargas) se lee como JSON.
- **`ApiError` local:** una validación del navegador puede lanzar `new ApiError(mensaje, status, fieldErrors?)`; `kind` y `code` se calculan solos a partir del `status`.
- **Helpers:** las implementaciones reales usan `apiGet`, `apiPost`, `apiPut`, `apiPatch`, `apiDelete`, `apiBlob` (descargas) y `apiForm` (multipart). Devuelven directamente los datos y aceptan `{ params, signal, headers }`.
- **Listados completos:** `fetchAllPages(list, signal?, pageSize = 100)` (`shared/lib/pagination.ts`) lee todas las páginas de un recurso, quita repetidos por id y respeta la cancelación. Reemplazó las tres copias que había en `use-treatment-options.ts`, `use-inventory-catalog.ts` y `use-global-alerts.ts` (`collectAlertPages`). Úsalo solo para catálogos que deben estar completos y chicos. Para elegir un paciente, `PatientCombobox` (`modules/patients/components/patient-combobox.tsx`) busca en el servidor; para elegir un insumo, `useInventoryOptions` (`GET /inventory/items/options`, una sola petición).

### Varias clínicas (MC-01, plan 13)

Desde el 2026-12-01 una persona puede trabajar en varias clínicas (`back/docs/estructura-base.md` § 3.1). En el front:

- **Login:** `authApi.login` devuelve un `LoginResult`: `kind: "session"` (una clínica: igual que antes) o `kind: "choose"` con el pase (`selectionToken`, 5 minutos) y las clínicas. La pantalla lleva a `/elegir-clinica` (`select-institution-page.tsx`) con el pase en el `state` del router: nunca en el almacenamiento del navegador. Sin pase, esa ruta vuelve al login; con el pase vencido (`401`), también, con el aviso.
- **Elegir y cambiar:** `useSelectInstitution` (`POST /auth/select-institution`). Sin pase cambia de clínica con la cookie de la sesión: borra las consultas en memoria (`queryClient.clear()`), avisa a las otras pestañas y vuelve al inicio. La lista de clínicas (`InstitutionChoiceList`) la comparten la pantalla y el diálogo "Cambiar de clínica" (`SwitchInstitutionDialog`), que aparece en el menú del usuario solo con más de una clínica.
- **`AuthUser`:** `institution` (la clínica de la sesión) e `institutions` (sus clínicas). `role`, `modules` y `professionalId` son los de la clínica actual, así que las guardas y el menú no cambiaron.
- **Una clínica a la vez por navegador:** la cookie es una sola. La pestaña que cambia de clínica avisa por `BroadcastChannel("clinicapp-session")` (`auth/lib/institution-switch.ts`), y además `renewSession` compara la clínica de la sesión renovada: si es otra, no reintenta la petición. En los dos casos `InstitutionSwitchNotice` (en `AppLayout`) muestra un diálogo que no se cierra y recarga la página.
- **La clínica a la vista:** con más de una clínica, el encabezado muestra la actual (`.clinic-current-institution`; en pantallas angostas, solo el logo) y el menú del usuario la nombra.
- **Solicitar acceso:** el campo "Código de la clínica" (`institutionCode`), opcional mientras haya una sola clínica.
- **Crear una cuenta** con un correo que ya existe en otra clínica crea solo su ficha: `passwordLink` llega `null` y no se muestra el enlace.
- **Pruebas:** `tests/unit/institution-switch.test.mjs`; E2E `tests/multiclinic.spec.ts` (elegir al entrar, cambiar desde el menú, aviso entre pestañas, ruta sin pase, una sola clínica). El `login()` de `tests/helpers/api.ts` y `global-setup.ts` eligen la primera clínica cuando aparece la pantalla.

### Roles y alcance (MC-03)

- **Módulos nuevos:** `mi_agenda` ("Mi agenda") e `historias_todas` ("Todas las historias clínicas") en `saas/lib/api-modules.ts` y en `navigationSections`, en el grupo "Atención clínica" de la pantalla de roles. No tienen pantalla propia.
- **La agenda del médico:** `opensSection` (`api-modules.ts`) hace que "Mi agenda" abra `/citas` (menú y `ProtectedRoute`). Con "Mi agenda" y sin "Citas", `isAgendaReadOnly` (`appointments/lib/agenda-access.ts`) deja la pantalla de solo lectura: título "Mi agenda", sin crear, bloquear, seleccionar horas, cambiar el estado ni reprogramar. La API trae solo sus citas.
- **Permisos por módulo** (`auth/lib/modules.ts`, hook `useHasModule`): las acciones clínicas y de agenda deciden por los módulos de la sesión, no por el rol. "Consultar historia clínica", la pestaña "Historial clínico" de la ficha del paciente, "Abrir historia clínica" en el detalle de la cita y en el tratamiento, con `historia_clinica`; "Agendar cita" en la ficha y en la lista de pacientes, con `citas`; "Ver reportes" en el Inicio, con `reportes`. En el centro de alertas, el stock con `inventario` y los envíos y las plantillas (y "Ir a Mensajería") con `mensajeria`. Sin módulos (la demostración), los del rol de sistema, como hace la API.
- **La historia que no es suya:** el médico abre solo la de sus pacientes; la de otro responde `404`. `useHiddenHistory` (`clinical-history/hooks/use-hidden-history.ts`) lo reconoce (un `404` de la historia para quien tiene `historia_clinica` sin `historias_todas`) y `HistoryAccessNotice` muestra el aviso en lugar del error: en la historia y en "Registrar atención", con "Ver ficha del paciente"; en las secciones "Historial clínico" y "Archivo clínico" de la ficha, sin el enlace.
- **El alcance en la ficha del personal** (`saas/lib/staff-scope.ts`, sección "Sedes y alcance" de "Editar perfil"): "Ve toda la clínica" o "Solo sus sedes asignadas", solo para quien tiene cuenta y no es administrador. Con "Solo sus sedes", al menos una sede (también lo valida la API, en `scope`). Al guardar un cambio que cierra sus sesiones, un aviso. La lista del personal y su perfil muestran el alcance.
- **Selector de sede** (`institution/components/branch-select.tsx`, `useMyBranches`): las sedes de `GET /branches/mine`, la principal primero; con una sola no se muestra. Es el selector para las pantallas de MC-02 (`back/backlog.md` § Multi-clínica).
- **El rol de sistema por defecto** de una cuenta nueva sale del catálogo de roles de la clínica (por su `builtin`), no de ids fijos: cada clínica tiene los suyos.
- **El rol `inventario`** (Jefe de inventario) está en `roles` y en `roleLabels`. `AuthUser` trae `scope` y `branchIds`.
- **Pruebas:** `tests/unit/agenda-access.test.mjs` y `tests/unit/roles-and-scope.test.mjs`; E2E `tests/roles-scope.spec.ts` (la agenda del médico, su historia y la de otro, el Jefe de inventario y el alcance en la ficha). Las cuentas E2E incluyen `bodega@clinica.com`.

### Patrón de recurso de API

Cada módulo expone un recurso con esta forma:

```
modules/patients/api/
  patients.contract.ts   interfaz PatientsApi: los métodos que usan los hooks
  patients.http.ts       implementación: solo llamadas api* + mapeo DTO → modelo
  patients.api.ts        export const patientsApi: PatientsApi = httpPatientsApi
  patients.queries.ts    hooks de React Query: queryFn: ({ signal }) => patientsApi.list(query, signal)
```

Reglas:
1. Pantallas y hooks importan solo `<módulo>Api` o los hooks; nunca `*.http.ts`.
2. `*.http.ts` no repite reglas de negocio (choques de citas, FEFO, saldos): valida el servidor.
3. Las conversiones (`null` → `undefined`, campos calculados) se hacen en el mapeo de `*.http.ts` (`withoutNulls` de `shared/lib/dto.ts` para los campos planos), no en las pantallas.
4. Los efectos que hace el servidor (notificaciones, descuento de stock) no están en el contrato.
5. Las consultas pasan el `signal` de React Query, salvo las lecturas completas compartidas (catálogos de `fetchAllPages`, la plantilla de mensajes): en desarrollo, el doble montaje de StrictMode las cancelaría y repetiría.

No es una fábrica genérica de CRUD: cada módulo escribe sus métodos; se estandariza la forma del archivo y el manejo de la red.

### Modo demostración

El modo demostración (datos de ejemplo en el navegador, sin back) se quitó de esta rama el 2026-11-22 (plan 11, opción B). Se conserva completo en la rama **`jf/front-demo-mocks`**: cada módulo tiene ahí su `*.mock.ts`, sus datos de ejemplo y el conmutador `VITE_USE_MOCK_API` / `VITE_API_MODULES`, junto con las 530 pruebas E2E que corren en ese modo.

### Pruebas E2E contra la API

`npm run test:e2e` corre `front/tests/` (Playwright, 35 pruebas) contra la API real. `front/scripts/run-api-e2e.mjs` crea la base `clinicapp_e2e` con las migraciones, levanta la API (puerto 5100) y un Vite propio (puerto 5185, caché `node_modules/.vite-e2e`), y al terminar (aunque fallen las pruebas o se corte la corrida) apaga todo, borra la base y comprueba que ya no exista. El nombre de la base es fijo y el servidor debe ser local: el script no puede tocar `clinicapp`, `clinicapp_test` ni producción. Detalle en `front/README.md` § "Pruebas E2E".

- **Datos:** cada prueba crea lo que necesita por la API (`tests/helpers/api.ts`: `apiAs(rol)`, `createPatient`, nombres con `unique()`); `tests/global-setup.ts` completa el perfil profesional de las tres cuentas.
- **Qué cubren:** sesión (error del servidor, recarga sin token guardado, renovación ante el `401`, "Recordarme" con cookie de sesión o de 7 días, recuperar contraseña, solicitar acceso), pacientes (búsqueda en el servidor, errores por campo, baja y reactivación, permisos del médico), agenda (choques y bloqueos en el servidor, semana visible), historia (atención en una transacción e idempotente, archivo clínico con duplicados y auditoría), finanzas (pago desde la ficha, sobrepago `409`, anulación, `403` del médico), administración (perfil institucional y login público, alertas en una petición, plantilla, reportes, rutas `403`; `administration.spec.ts`: alta y desactivación de un profesional con el aviso de citas futuras, consultorio repetido en su campo, cuenta nueva que elige su contraseña con el enlace y deja de entrar al desactivarse, el admin no se quita el rol ni se desactiva, y `/administracion` cerrado a recepción) y lecturas que escalan (`scale.spec.ts`: la cita encuentra a un paciente entre más de 100 buscando en el servidor, nombres sin pedir cada paciente, mensajes paginados en el servidor y selectores de insumos con el listado liviano) y `plan12-ui.spec.ts` (Finanzas sin vencimientos ni seguros, "Tratamientos realizados este mes" en Inicio igual al resumen de la API, texto del buscador de pacientes y periodo inválido de Reportes junto al selector).
- **Rutas en Windows:** `vite.config.ts` toma el alias `@` con `realpathSync.native` y el script arranca los procesos desde la ruta real. Si la terminal está en `c:\…` y Vite resuelve la raíz como `C:/…`, el mismo archivo se cargaba como dos módulos (dos copias de React o del store de sesión: "Invalid hook call" o "Comprobando la sesión…" sin fin). El script además borra `node_modules/.vite-e2e` antes de cada corrida.

### Tipado end-to-end con la API .NET

Los DTO de la API se generan desde el OpenAPI del back (solo en desarrollo, `http://localhost:5000/openapi/v1.json`) en `src/shared/api/schema.d.ts`. Con el back levantado:

```bash
npm run api:types
```

- El archivo generado se sube al repositorio, para que el proyecto compile sin el back. Se regenera cada vez que cambia un endpoint: si el back cambia un campo, el frontend deja de compilar en vez de fallar en la pantalla.
- Uso en un `*.http.ts`: `import type { components } from "@/shared/api/schema"` y `type PatientDto = components["schemas"]["PatientDto"]`.
- `openapi-typescript` (versión fija `7.13.0`) se ejecuta con `npx` y **no** es dependencia del proyecto: todas sus versiones piden `typescript@^5` y el proyecto usa TypeScript 6. Instalarlo exigiría `--legacy-peer-deps`.
- **Números:** salen como `number`. El back acepta números escritos como texto (configuración JSON por defecto de ASP.NET), pero su documento OpenAPI los declara solo como números (`back/src/ClinicApp.Api/Common/NumericSchemaTransformer.cs`, commit `024cb45`).

## Endpoints que el backend .NET debe exponer

Extraídos de los comentarios `TODO` en cada `*.api.ts`:

**Auth**
- ✅ Conectado (plan 1): `POST /auth/login`, `/auth/refresh`, `/auth/logout`, `PUT /auth/me/profile`, `POST /auth/password-recovery`, `/auth/password-reset` y `/auth/access-requests`.
- ✅ Conectado (ADM-01, 2026-11-28): `identifier` en el login y la recuperación, `PUT /auth/me/username` y `GET /users/username-availability`. En "Gestionar acceso" (`saas/components/account-access-dialog.tsx`), `POST`/`PUT /users` mandan `username` y `status` (`active`, `inactive` o `blocked`; `pending` se manda como `active` y la API lo calcula hasta que la persona use su enlace). Ya no se guardan `username`, `state` ni `activation` en `serverStaffSettings`, y el "Método de activación" solo aparece en la demostración. "Restablecer acceso" llama a `POST /users/:id/password-link` con `{ revokeSessions: true }`. El estado del directorio sale de `user.status` (`serverAccountState`). Los roles adicionales siguen en el navegador hasta ADM-03.
- ✅ Conectado (ADM-07, 2026-11-29): `PATCH /institution/branches/:id/status` (`institutionApi.setBranchActive`, hook `useSetBranchActive`). `InstitutionBranch` trae `active` y `isBranchActive(branch, branchStates)` decide: con la API, `active`; en la demostración, `branchStates`. Administración → Sedes activa y desactiva con la API; `useStaffInstitution` ofrece solo las activas (en la ficha del personal, una inactiva ya asignada se muestra como "asociación conservada"). Eliminar una sede ya no se bloquea en el navegador: el servidor responde `409` si tiene personal, y el diálogo lo muestra; `branchDeletionReason` con la API solo revisa la principal. Se quitó `hasRemovedKnownBranch`. E2E: `tests/branches.spec.ts`.
- ✅ Conectado (ADM-06, 2026-11-29): `/professionals/:id/absences` y `GET /absences` (recurso `saas/api/absences.*`, con `useAbsencesRange` e `invalidateAbsences`). `Professional` trae `status` (`ACTIVE`, `INACTIVE` o `RETIRED`), `effectiveStatus` (además `VACATION` o `LEAVE` si hoy está de vacaciones o con permiso) y `currentAbsence`. "Editar perfil" (`server-profile-dialog.tsx`) toma el estado de `effectiveStatus`: el estado va en `PUT /staff` (`professional.status`), y vacaciones o permiso con fechas crean o editan el periodo; volver a "Activo" lo borra. Si hay citas dentro del periodo, avisa cuántas (no se cancelan). El directorio muestra `effectiveStatus`. En Citas, el formulario consulta `GET /absences` del día elegido y el `409` llega en el campo del profesional; el calendario pinta las ausencias como eventos de todo el día ("Vacaciones · nombre"), que al hacer clic solo muestran un aviso. La demostración (`professional-status-dialog.tsx`) sigue en el navegador. E2E: `tests/absences.spec.ts`.
- ✅ Conectado (ADM-05, 2026-11-29): `GET`/`POST`/`PUT /staff` (recurso `saas/api/staff.*`) y `PUT /auth/me/identity`. El directorio de "Usuarios y profesionales" lee `GET /staff`: cada fila es un `ServerPerson` cuyo `id` es el de la ficha, con `staff` (nombres, documento, teléfono y sedes). "Editar perfil" y "Registrar profesional" (`server-profile-dialog.tsx`) guardan en una sola llamada la ficha, el perfil profesional y el nombre de la cuenta; si el diálogo recibe un profesional o una cuenta sin su ficha, la busca en el directorio. Vacaciones, permisos y retiro: ver la entrada de ADM-06. "Gestionar acceso" manda `firstName` y `lastName` al crear la cuenta. "Mi perfil" guarda nombres, apellidos y teléfono con `PUT /auth/me/identity` (`useAuthStore().updateIdentity`); `AuthUser` trae `firstName`, `lastName` y `phone`. E2E: `tests/staff.spec.ts`.
- ✅ Conectado (ADM-04, 2026-11-29): `GET`/`POST`/`PUT /professional-types` y `/specialties` (recurso `saas/api/staff-catalogs.*`). Con la API, `useSpecialtyCatalog` y `useProfessionalTypeCatalog` (`saas/lib/specialty-catalog.ts`) leen el servidor; la demostración sigue con el navegador. Las especialidades "pendientes de clasificar" desaparecen: la migración convirtió los textos viejos en catálogo. `Professional` trae `professionalTypeId` y `specialtyIds`; "Editar perfil" los manda en `POST`/`PUT /professionals` (ya sin el límite de 80 caracteres) y el servidor valida que lo nuevo esté activo y sea compatible con el tipo. Las columnas "Profesionales" usan `professionalCount`. E2E: `tests/staff-catalogs.spec.ts`.
- ✅ Conectado (ADM-03, 2026-11-28): `GET /access-roles`, `POST`/`PUT /access-roles`, `accessRoleIds` en `GET`/`POST`/`PUT /users` y `modules` en la sesión. E2E: `tests/access-roles.spec.ts`.
- ✅ Conectado (ADM-02, 2026-11-28): `GET /access-requests`, `PATCH /access-requests/:id/status`, `POST /access-requests/:id/link` y `accessRequestId` en `POST /users`. E2E: `tests/access-requests.spec.ts`.

**Institución**
- ✅ Conectado (plan 2): `GET /institution/public`, `GET /institution/profile` y `PUT /institution/profile`.

**Pacientes**
- ✅ Conectado (plan 3): `GET /patients` (`page`, `pageSize`, `search`, `status`, `gender`, `registeredFrom`, `registeredTo`, `deleted`), `GET /patients/:id`, `POST /patients`, `PUT /patients/:id`, `DELETE /patients/:id` y `POST /patients/:id/restore`.

**Citas**
- ✅ Conectado (plan 4): `GET /appointments?from&to` (o `?patientId=`), `GET /appointments/:id`, `POST /appointments`, `PUT /appointments/:id`, `PATCH /appointments/:id/status`, `GET /professionals`, `GET /rooms`, `GET /schedule-blocks?from&to`, `POST /schedule-blocks` y `DELETE /schedule-blocks/:id`.
- ✅ Conectado (plan 12, punto 3.2): `POST`/`PUT /professionals` y `/rooms` desde `/administracion`.

- ✅ Conectada (plan 7): historia, registro de la atención (`…/encounters/register`), notas, adjuntos y archivo clínico (catálogo, adjuntar, editar, archivar y restaurar).

**Historia clínica odontológica** (solo roles `admin` y `medico`, validado en el backend y no solo en el frontend; las respuestas siguen `modules/clinical-history/types/clinical-history.types.ts`)
- `GET /clinical-history/encounters` (query: `page`, `pageSize`, `search` — paciente, motivo o diagnóstico —, `patientId`, `professionalId`) — lista global paginada de `EncounterListItem`
- `GET /clinical-history/patients/:patientId` — `{ record, encounters }`: historia editable y atenciones del paciente
- `PUT /clinical-history/patients/:patientId` — guarda la historia; el body incluye `revision` y responde `409` si no coincide; valida como `recordFormSchema` (`400` con `fieldErrors`, ej. `dataConsent.signerName`)
- `POST /clinical-history/patients/:patientId/encounters` — crea una atención inmutable (idempotente por `id`; `409` si la cita ya está en otra atención); valida como `encounterFormSchema`
- `POST /clinical-history/encounters/:encounterId/notes` (body: `text`) — nota aclaratoria inmutable; el autor sale de la sesión
- `POST /clinical-history/attachments` (multipart: `file`, `kind`, `patientId`; JPG, PNG, WebP o PDF hasta 20 MB) — devuelve `DentalAttachment`
- `GET /clinical-history/attachments/:attachmentId/file` — archivo original (blob)
- Los endpoints clásicos `GET/POST/PUT /clinical-history` y `GET /clinical-history/:id` ya no se usan.

**Tratamientos**
- ✅ Conectado (plan 5): `GET /treatments` (y `?active=true`), `GET`, `POST`, `PUT` y `DELETE /treatments/:id`, `GET /treatments/:id/assignments`, `GET /treatment-assignments?patientId=` y `POST /treatment-assignments`.
- `GET /treatments`
- `GET /treatments?active=true`
- `GET /treatments/:id`
- `POST /treatments`
- `PUT /treatments/:id`
- `DELETE /treatments/:id`
- `GET /treatments/:id/assignments`
- `GET /treatment-assignments?patientId=` — asignaciones de un paciente, de la más reciente a la más antigua
- `POST /treatment-assignments` (body: `treatmentId`, `patientId`, `date`, `tooth`, `sourceEncounterId`, `sourceKey`) — registra un tratamiento realizado ya completado y descuenta sus insumos; idempotente por `sourceKey`: si ya existe, devuelve la asignación existente; `404` si el tratamiento no existe y `400` si está inactivo

**Inventario**
- ✅ Conectado (plan 6): insumos, movimientos, lotes, proveedores, órdenes de compra (recibir y cancelar) y ciclos de esterilización.
- `GET /inventory/items`
- `GET /inventory/items/:id`
- `POST /inventory/items` (incluye `kind: "consumible" | "instrumental"`)
- `PUT /inventory/items/:id`
- `DELETE /inventory/items/:id`
- `GET /inventory/items/:id/movements`
- `POST /inventory/items/:id/movements` (entrada admite `expirationDate` opcional, crea un lote nuevo)
- `GET /inventory/items/:id/lots` — lotes del insumo con cantidad restante y vencimiento
- `GET /inventory/suppliers`
- `POST /inventory/suppliers`
- `PUT /inventory/suppliers/:id`
- `DELETE /inventory/suppliers/:id` (`409` si tiene órdenes de compra asociadas)
- `GET /inventory/purchase-orders`
- `POST /inventory/purchase-orders` (body con `supplierId`)
- `POST /inventory/purchase-orders/:id/receive` (genera los lotes y movimientos de entrada de cada línea)
- `POST /inventory/purchase-orders/:id/cancel`
- `GET /inventory/sterilization-cycles`
- `POST /inventory/sterilization-cycles`

**Notificaciones y servicio de mensajería**
- ✅ Conectado (plan 8): `GET /alerts`.
- ✅ Conectado (MSG-03, 2026-12-01): `POST /messaging/templates/whatsapp/sync`, `POST /messaging/test` con `whatsapp`, y los campos nuevos del historial, el resumen, el estado y las alertas.
- ✅ Conectado (MSG-02, 2026-12-01): `GET /messaging/templates` y `PUT /messaging/templates/:id` (antes `GET` y `PUT /notifications/template`).
- ✅ Conectado (MSG-01, 2026-11-30): `GET /messaging/messages` (historial y `?appointmentId=`, antes `GET /notifications`), `GET /messaging/messages/summary`, `POST /messaging/messages/:id/retry`, `GET /messaging/status` y `POST /messaging/test`.
- `GET /messaging/messages` (query: `page`, `pageSize`, `search` — nombre o identificación del paciente —, `dateFrom`, `dateTo`, `channel`, `status`, `type`, `id`) — historial de mensajes a pacientes
- `GET /messaging/messages?appointmentId=:id` — mensajes de una cita puntual, usado para mostrar si el paciente ya fue notificado
- `GET /messaging/templates` — todas las plantillas, el catálogo de variables y los canales
- `PUT /messaging/templates/:id` — guarda una plantilla editable (body: `{ subject, body, active }`)

- ✅ Conectado (plan 10): `GET /reports/summary`, `/agenda`, `/productivity`, `/treatments` e `/inventory` con `from` y `to`.

**Reportes** (solo rol `admin`; `from`/`to` en `YYYY-MM-DD`, inclusivos, zona horaria de la clínica; las respuestas siguen las interfaces de `modules/reports/types/report.types.ts`)
- `GET /reports/summary?from&to`
- `GET /reports/agenda?from&to`
- `GET /reports/productivity?from&to`
- `GET /reports/treatments?from&to`
- `GET /reports/inventory?from&to`

**Pacientes (campo adicional)**
- `POST /patients` y `PUT /patients/:id` ahora incluyen `notificationsEnabled: boolean` en el body. El backend debe persistirlo y crear los registros nuevos con `true` por defecto.

### Formato de error esperado (400)

El interceptor de Axios espera el formato estándar de `ValidationProblemDetails` de ASP.NET Core:

```json
{
  "title": "One or more validation errors occurred.",
  "detail": "Mensaje legible opcional",
  "errors": {
    "email": ["El correo ya está registrado."]
  }
}
```

## Estados de carga, error y vacío

`shared/components/data-table.tsx` centraliza los tres estados para cualquier tabla:
- **Cargando:** filas skeleton.
- **Error:** `Alert` destructivo con el mensaje de `ApiError`.
- **Vacío:** ícono + título + descripción configurables por página.

Las páginas de detalle/formulario usan `Skeleton` de shadcn para el estado de carga y `Alert` para errores de carga puntuales.

## Validación de formularios

Todos los formularios comparten el mismo patrón:
1. Schema de Zod en `modules/<dominio>/types/<dominio>.types.ts`.
2. `useForm({ resolver: zodResolver(schema) })`.
3. Inputs nativos (`Input`, `Textarea`) via `register(...)`; componentes controlados (`Select`, `Switch`) via `Controller`.
4. Errores de campo mostrados con `<FieldError errors={errors.campo ? [errors.campo] : undefined} />` (`components/ui/field.tsx`).
5. Errores de servidor (400 con `fieldErrors`) se muestran vía `toast.error(getErrorMessage(error))`; para mapear un error de servidor a un campo específico se usa `form.setError(field, { message })`. `clinical-history` ya lo hace al guardar la historia (`record-workspace.tsx`), incluidos campos anidados como `dataConsent.signerName`.
6. En los `Select` de Base UI se pasa `items` (mapa valor → etiqueta) para que el trigger muestre la etiqueta y no el id, y `onValueChange` puede entregar `null`, así que se normaliza (`value ?? ""`). Para "ninguno" se usa un valor centinela (ej. `NO_APPOINTMENT`) que se traduce a `null` en el modelo.

## Despliegue sin HTTPS e identificadores

El frontend debe funcionar también servido por HTTP (hoy producción corre en la IP de un Droplet, sin dominio ni certificado). Por eso:

- **Nunca llamar `crypto.randomUUID()` directo.** Solo existe en contextos seguros (HTTPS o `localhost`); por HTTP es `undefined` y rompe la pantalla. Usar `createId()` de `shared/lib/id.ts`, que la usa cuando existe y, si no, arma un UUID v4 con `crypto.getRandomValues` (disponible sin HTTPS). Para comprobarlo, este comando solo debe listar `shared/lib/id.ts`:

  ```bash
  grep -rln "randomUUID" front/src
  ```

- **Usos actuales de `createId()`** (todos en `clinical-history`): id del adjunto al subirlo, de la nota aclaratoria, id de los tratamientos propuestos nuevos y de los tratamientos realizados agregados desde el catálogo, id de la atención antes de guardarla, e id de la petición de imagen al iframe del odontograma. Con backend real, los ids de adjunto y nota los genera el servidor (ver `back/backlog.md`, módulo `clinical-history`).
- **Revisión hecha sin HTTPS:** el bundle de producción no usa otras APIs que exijan contexto seguro (`crypto.subtle`, portapapeles, service workers, geolocalización, notificaciones del navegador, etc.). `localStorage`, `sessionStorage` e IndexedDB funcionan por HTTP. Si se agrega alguna de esas APIs, prever un respaldo o servir la app por HTTPS.
- **Verificación:** además de la prueba e2e que simula la falta de `crypto.randomUUID` (rama `jf/front-demo-mocks`), se puede correr la suite contra el build servido por IP: `npx vite preview --host 0.0.0.0` y `CLINIC_TEST_URL=http://<ip>:4173 npx playwright test`.

## Variables de entorno

Ver `front/.env.example`:

```
VITE_API_BASE_URL=http://localhost:5000/api
```

- **`VITE_API_BASE_URL`:** dirección de la API. En producción, la URL pública detrás de nginx.
- **Pruebas locales:** `front/.env` está versionado. Para apuntar a otra API sin cambiarlo, crea `front/.env.local`, que git ignora (`*.local`).

## Decisiones pendientes / próximos pasos sugeridos

- Reemplazar los `Select` simples de paciente/profesional/insumo (alimentados con hasta 100 registros) por un combobox con búsqueda en el servidor: ver `front/docs/planes-implementacion/12-campos-sin-conectar.md` § 1.
- Considerar mover la generación de tipos desde OpenAPI a un paso de CI una vez el backend tenga un contrato estable.
