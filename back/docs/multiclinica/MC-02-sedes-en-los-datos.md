# MC-02: la sede en los datos

- **Responsable:** Jorge Flores
- **Estado:** ✅ aprobado e implementado el 2026-12-01 (back), con los cambios de § 8. El front no cambió: sin `branchId` todo va a la sede principal.
- **Depende de:** [MC-01](./MC-01-clinicas-y-aislamiento.md). Diseño general en [MC-00](./MC-00-indice.md) § 5.
- **Front:** los selectores de sede (agenda, inventario, esterilización y cobros) quedan pendientes en `back/backlog.md`. Mientras tanto, lo que crea el front va a la sede principal (D1, § 8).

## Objetivo

Que lo que pasa en un local quede en **su sede**:
- los consultorios, las citas, las atenciones y los tratamientos realizados;
- el stock, los lotes, los movimientos, las órdenes de compra y la esterilización;
- los cobros.

Los pacientes, su historia, el catálogo de tratamientos y el de insumos siguen siendo **de la clínica**.

**Fuera de este plan:**
- quién ve qué sede (el alcance) y `GET /branches/mine`: MC-03;
- las transferencias de stock entre sedes: a futuro (MC-00 § 11).

En este plan, quien tiene el módulo ve **todas** las sedes de su clínica y filtra con `?branchId=`.

## 1. Decisiones

| # | Decisión | Propuesta | Estado |
|---|---|---|---|
| D1 | La sede por defecto | Si la clínica tiene **una sola sede activa**, `branchId` es opcional en todos los cuerpos y se usa esa. Con varias, es obligatorio (`400` "Elige la sede"). Así una clínica de un solo local no ve ningún cambio. | ✅ Aprobada (2026-12-01) |
| D2 | Una sede inactiva | No recibe citas, consultorios, entradas de stock, órdenes, ciclos ni cobros nuevos (`409` "La sede está inactiva"). Lo que ya tiene se conserva y se puede consultar. | 🔍 |
| D3 | Borrar una sede | Hoy una sede con personal no se borra. Además, no se borra si tiene consultorios, citas, stock, órdenes, ciclos, atenciones o cobros: `409`, y se pide desactivarla. | 🔍 |
| D4 | La sede de la cita | La cita guarda su sede, **también sin consultorio**. Si tiene consultorio, debe ser de esa sede (`400` "El consultorio no es de esa sede"). | 🔍 |
| D5 | Un médico en varias sedes (MC-00 P4) | Se le puede dar una cita en **cualquier sede** de la clínica, tenga o no sedes asignadas en su ficha: así no se suman trámites. Las sedes asignadas no limitan su agenda. | ✅ Aprobada (2026-12-01) |
| D6 | El choque de horario | El del profesional se revisa en **toda la clínica**, nunca por sede (como hoy). El del consultorio, por consultorio. | ✅ (MC-00) |
| D7 | La sede de la atención y del tratamiento realizado | La atención guarda su sede: la de su cita o, sin cita, la que se envía (D1). El tratamiento realizado guarda la de su atención o, en el registro por pasos, la que se envía. Los insumos se descuentan de esa sede. | ✅ Aprobada (2026-12-01) |
| D8 | El stock por sede | Tabla nueva `inventory_stock` (insumo + sede). `inventory_items` queda como catálogo, sin `stock` ni `min_stock`. La regla central pasa a ser: el stock de un insumo en una sede es la suma de sus lotes en esa sede. | 🔍 |
| D9 | El stock mínimo (MC-00 P5) | Por sede, en `inventory_stock`. El de hoy pasa a la sede principal. Una sede sin mínimo configurado tiene 0. | ✅ Aprobada (2026-12-01) |
| D10 | Lo que muestra un insumo | `stock` es la suma de las sedes, o la de una sede con `?branchId=`. Además trae `branches: [{ branchId, branchName, stock, minStock, critical }]`. Es "crítico" si **alguna** sede está en su mínimo o por debajo. | 🔍 |
| D11 | Los cobros | El pago guarda la sede donde se cobró, para la caja de cada sede. La cartera sigue siendo por paciente y tratamiento, sin sede. | 🔍 |
| D12 | Los mensajes a pacientes | Dos variables nuevas para las plantillas: `[sede]` (nombre) y `[direccion_sede]`, de la sede de la cita. Para el consultorio ya existe `[consultorio]`. | 🔍 |

## 2. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Institution/BranchRules.cs           ← sede por defecto (D1), sede activa (D2) y de la clínica
back/src/ClinicApp.Api/Modules/Inventory/InventoryStock.cs          ← entidad y configuración de inventory_stock (D8)
back/src/ClinicApp.Api/Data/Migrations/<fecha>_SedesEnLosDatos.cs (+ .Designer.cs)
back/tests/ClinicApp.Api.Tests/Integration/BranchDataTests.cs       ← sede por defecto, sede inactiva, borrar sede, agenda entre sedes
back/tests/ClinicApp.Api.Tests/Integration/BranchStockTests.cs      ← stock, lotes, FEFO, órdenes y consumos por sede
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Modules/Institution/InstitutionController.cs` | Borrar y desactivar una sede con las reglas de D2 y D3 |
| `Modules/Appointments/Professional.cs` (`Room`), `CatalogConfiguration.cs`, `CatalogDtos.cs`, `RoomsController.cs` | `Room.BranchId`; nombre único por sede; `GET /rooms?branchId=` |
| `Modules/Appointments/AppointmentEntities.cs`, `AppointmentConfiguration.cs`, `AppointmentDtos.cs`, `AppointmentsController.cs` | `Appointment.BranchId` y `ScheduleBlock.BranchId`; `?branchId=`; `branchId` y `branchName` en la respuesta |
| `Modules/Appointments/AvailabilityService.cs` | El consultorio debe ser de la sede (D4). El profesional puede atender en cualquier sede (D5): solo se revisa su choque de horario en toda la clínica (D6) |
| `Modules/Appointments/ScheduleBlocksController.cs` | El bloqueo de un consultorio toma su sede; el de un profesional vale en todas |
| `Modules/Appointments/CatalogSeeder.cs` | Consultorios de desarrollo repartidos en dos sedes |
| `Modules/ClinicalHistory/ClinicalHistoryEntities.cs`, `ClinicalHistoryConfiguration.cs`, `ClinicalHistoryDtos.cs`, `EncountersController.cs` | `ClinicalEncounter.BranchId` (D7); el registro de la atención descuenta de su sede |
| `Modules/Treatments/TreatmentAssignment.cs`, `TreatmentAssignmentDtos.cs`, `TreatmentAssignmentsController.cs` | `TreatmentAssignment.BranchId` (D7) |
| `Modules/Inventory/InventoryEntities.cs`, `InventoryConfiguration.cs` | `InventoryItem` sin `Stock` ni `MinStock`; `BranchId` en `StockLot`, `StockMovement`, `PurchaseOrder` y `SterilizationCycle`; índice FEFO `(item_id, branch_id, expiration_date)` |
| `Modules/Inventory/StockService.cs` | Bloquea la fila de `inventory_stock` de la sede (la crea con 0 si no existe). `AddEntry` y `ConsumeAsync` reciben la sede. FEFO dentro de la sede. |
| `Modules/Inventory/InventoryItemDtos.cs`, `InventoryItemsController.cs` | Stock por sede en la respuesta (D10); `?branchId=` en la lista, los movimientos y los lotes; `branchId` en un movimiento manual; mínimo por sede (§ 5) |
| `Modules/Inventory/PurchaseOrderDtos.cs`, `PurchaseOrdersController.cs` | `branchId` en la orden; recibirla crea los lotes en su sede |
| `Modules/Inventory/SterilizationDtos.cs`, `SterilizationCyclesController.cs` | `branchId` en el ciclo |
| `Modules/Finance/FinancialPayment.cs`, `FinanceDtos.cs`, `FinanceController.cs` | `branchId` en el pago (D11) |
| `Modules/Reports/ReportDtos.cs`, `ReportQueries.cs`, `ReportsController.cs` | `?branchId=` en todos los reportes; la ocupación de consultorios, por sede; el inventario, por sede |
| `Modules/Notifications/AlertsController.cs` | El stock crítico dice en qué sede ("Guantes: 2 en Sede Norte") |
| `Modules/Messaging/MessageTemplates.cs`, `TemplateRenderer.cs`, `MessagingService.cs` | Variables `[sede]` y `[direccion_sede]` (D12) |
| `ClinicApp.Api.http` | Peticiones con sede |
| `tests/.../Infrastructure/TestData.cs` | Crear sedes y consultorios por sede |
| `tests/.../Integration/AppointmentsTests.cs`, `ProfessionalsAndRoomsTests.cs`, `InventoryOptionsTests.cs`, `SterilizationTests.cs`, `FinanceTests.cs`, `ReportsTests.cs`, `AlertsTests.cs`, `EncounterRegistrationTests.cs`, `TreatmentAssignmentsTests.cs`, `MessageTemplatesTests.cs`, `InstitutionTests.cs` | Adaptadas a la sede. Con una sede, sin cambios (D1). |
| `docs/pruebas.md` | Las pruebas nuevas |

## 3. Entidades

### La columna `branch_id`

| Tabla | Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|---|
| `rooms` | `BranchId` | `Guid` | `uuid` FK → `institution_branches` (restrict) | Obligatoria. El nombre no se repite entre los activos de la sede: `(branch_id, name) WHERE active` (antes, por clínica). |
| `appointments` | `BranchId` | `Guid` | `uuid` FK (restrict) | Obligatoria (D4). Índice `(branch_id, start)`. |
| `schedule_blocks` | `BranchId` | `Guid?` | `uuid` FK (restrict) null | La del consultorio. `null` en el bloqueo de un profesional: vale en todas las sedes. |
| `clinical_encounters` | `BranchId` | `Guid` | `uuid` FK (restrict) | Obligatoria (D7). Las existentes, la sede principal. |
| `treatment_assignments` | `BranchId` | `Guid` | `uuid` FK (restrict) | Obligatoria (D7) |
| `stock_lots` | `BranchId` | `Guid` | `uuid` FK (restrict) | Obligatoria. Índice FEFO `(item_id, branch_id, expiration_date)`. |
| `stock_movements` | `BranchId` | `Guid` | `uuid` FK (restrict) | Obligatoria. Índice `(item_id, branch_id, created_at)`. |
| `purchase_orders` | `BranchId` | `Guid` | `uuid` FK (restrict) | La sede que recibe |
| `sterilization_cycles` | `BranchId` | `Guid` | `uuid` FK (restrict) | |
| `financial_payments` | `BranchId` | `Guid` | `uuid` FK (restrict) | Donde se cobró (D11) |

La sede siempre es de la misma clínica: lo garantiza el filtro de MC-01, porque una sede de otra clínica no se encuentra (`400` "La sede no existe").

### `InventoryStock` → tabla `inventory_stock` (nueva, D8)

| Atributo | Tipo C# | Columna | Reglas |
|---|---|---|---|
| `ItemId` | `Guid` | `uuid` FK → `inventory_items` (cascade) | PK compuesta `(item_id, branch_id)` |
| `BranchId` | `Guid` | `uuid` FK → `institution_branches` (restrict) | |
| `InstitutionId` | `Guid` | `uuid` FK → `institutions` (restrict) | `ITenantEntity` |
| `Stock` | `int` | `integer` | ≥ 0 (`CHECK`). Solo lo cambia `StockService`: suma de `stock_lots.quantity` del insumo en la sede. |
| `MinStock` | `int` | `integer` | ≥ 0 (`CHECK`). Crítico si `stock <= min_stock` (D9). |
| `UpdatedAt` | `DateTime` | `timestamptz` | |

### `InventoryItem` → tabla `inventory_items`

Se quitan `stock` y `min_stock`: pasan a `inventory_stock`. Quedan el nombre, la categoría, la unidad, el tipo, el costo y el proveedor.

## 4. Migración `SedesEnLosDatos`

1. Cada clínica sin sede recibe "Sede principal" (`is_main`, activa).
2. Agrega `branch_id` **nulable** a las tablas de § 3, la llena con la sede principal de su clínica y la vuelve obligatoria (salvo `schedule_blocks`: solo los bloqueos de consultorio reciben la sede de su consultorio).
3. Crea `inventory_stock` con una fila por insumo en la sede principal, con su `stock` y su `min_stock` de hoy.
4. Quita `inventory_items.stock` y `min_stock`.
5. Rehace el índice único de consultorios y el índice FEFO.

**`Down`:** suma el stock de las sedes en el insumo. No se puede revertir si hay datos en más de una sede.

**Se prueba** en `clinicapp_migcheck`: el stock de cada insumo y la suma de sus lotes coinciden antes y después.

## 5. Endpoints

`branchId` en un cuerpo sigue D1: opcional con una sola sede activa. Un `?branchId=` de una sede que no existe da `400`.

| Endpoint | Cambio |
|---|---|
| `GET /rooms` | `?branchId=`; cada consultorio trae `branchId` |
| `POST`, `PUT /rooms` | `branchId` |
| `GET /appointments` | `?branchId=`; cada cita trae `branchId` y `branchName` |
| `POST`, `PUT /appointments` | `branchId`; regla D4 |
| `GET /schedule-blocks` | `?branchId=`: los de consultorios de esa sede y los de profesionales |
| `POST /clinical-history/patients/:id/encounters` y `…/register` | `branchId`, que se ignora si la atención tiene cita (va la de la cita) |
| `POST /treatment-assignments` | `branchId` (D7) |
| `GET /inventory/items`, `GET /inventory/items/:id` | `stock` y `branches` (D10); `?branchId=` |
| `PUT /inventory/items/:id/branches/:branchId` (nuevo) | `{ minStock }`: el mínimo del insumo en esa sede. Mismo permiso que editar el insumo. |
| `GET /inventory/items/:id/movements`, `…/lots` | `?branchId=`; cada fila trae su sede |
| `POST /inventory/items/:id/movements` | `branchId`. Una salida sin stock suficiente **en esa sede**: `409`, como hoy. |
| `GET`, `POST /inventory/purchase-orders` | `?branchId=`; `branchId` |
| `GET`, `POST /inventory/sterilization-cycles` | `?branchId=`; `branchId` |
| `POST /finance/payments` | `branchId` (D11) |
| `GET /reports/*` | `?branchId=`; sin él, toda la clínica |
| `GET /alerts` | El stock crítico, por sede |
| `GET /messaging/templates` | `variables` trae `sede` y `direccion_sede` (D12) |

## 6. Pruebas

Con la clínica A con dos sedes (Norte y Sur):

- **Sede por defecto (D1):** con una sola sede, crear una cita, un ciclo, una orden y un pago sin `branchId` funciona; con dos, `400` "Elige la sede".
- **Sede inactiva (D2):** no recibe citas ni entradas de stock (`409`), y su historial se sigue leyendo.
- **Borrar una sede (D3):** con citas o stock, `409`.
- **Agenda:**
  - un consultorio de Sur en una cita de Norte, `400`;
  - un médico con una cita en Norte no puede tener otra a la misma hora en Sur (`409`);
  - un médico con sedes asignadas solo en Norte puede recibir una cita en Sur (D5);
  - `?branchId=` devuelve solo las citas de esa sede.
- **Stock (`BranchStockTests`):**
  - una entrada en Norte no cambia el stock de Sur;
  - una salida en Norte con stock solo en Sur, `409`;
  - FEFO dentro de la sede: sale primero el lote que vence antes **en esa sede**;
  - recibir una orden de Sur crea los lotes en Sur;
  - una atención en Sur descuenta los insumos de su tratamiento de Sur;
  - la suma de las sedes es el `stock` del insumo, y el mínimo de cada sede marca su crítico.
- **Reportes y alertas:** `?branchId=` limita cada reporte; la alerta de stock crítico nombra la sede.
- **Mensajes:** una plantilla con `[sede]` y `[direccion_sede]` sale con los datos de la sede de la cita.
- **Migración:** en `clinicapp_migcheck`, el stock y los lotes coinciden, y todo queda en la sede principal.
- **Regresión:** las pruebas de MC-01 y las anteriores pasan, con una sola sede.

## 7. Al terminar

- Commit "sedes en los datos (MC-02)", con el plan del front de los selectores de sede.
- `docs/pruebas.md` con las pruebas nuevas.
- Marcar este plan como implementado, con lo que cambió respecto de lo aprobado.

## 8. Implementación

**Commit:** "sedes en los datos (MC-02)". Migración `SedesEnLosDatos`.

**Cambios respecto de lo aprobado:**
- **D1, la sede por defecto:** sin `branchId` va la **sede principal** (o, si no hubiera, la primera activa), también con varias sedes. Lo aprobado pedía `400` "Elige la sede" con varias. Se cambió porque el perfil institucional ya permite registrar varias sedes y el front todavía no tiene selector: con la regla aprobada, cada cita, movimiento o cobro del front habría fallado en una clínica con dos sedes. "Elige la sede" queda solo para una clínica sin ninguna sede activa.
- **D8, el stock:** `inventory_items.stock` **se conserva** como el total de la clínica (la suma de las sedes, que mantiene `StockService`), y `min_stock` como el **mínimo por defecto**. Así todas las lecturas que ya usaban el total siguen igual. Cada sede tiene su stock y su mínimo en `inventory_stock`.
- **D9, el mínimo:** al crear un insumo, cada sede recibe una fila con el mínimo por defecto; al cambiar el mínimo del insumo, se aplica a todas las sedes. El de una sede se cambia con `PUT /inventory/items/{id}/branches/{branchId}`. Cada sede nueva (al guardar el perfil) recibe una fila por insumo.
- **Bloqueo del stock:** `StockService` sigue bloqueando la fila del insumo (no la de la sede). Las salidas de dos sedes del mismo insumo se atienden de a una, que es más simple y evita bloqueos cruzados.
- **D3, borrar una sede:** las filas de stock en cero se borran con la sede; con stock, consultorios, citas, bloqueos, lotes, movimientos, órdenes, ciclos, atenciones, tratamientos o cobros, `409`.
- **La cita:** sin `branchId`, la sede del consultorio; al editar, la que tenía. `AppointmentDto` trae `branchId` (sin `branchName`: el front lo toma del perfil).
- **D12, las variables:** `[sede]` y `[dirección de la sede]` (con las variantes `{sede}` y `{direccion_sede}`), con respaldo vacío.
- **Reportes:** `?branchId=` en los 5. La productividad cuenta las citas de la sede.
- **Semillas de desarrollo:** una sola sede por ahora (la principal, con los consultorios). La segunda sede de prueba se agrega cuando el front tenga el selector.
- **Pruebas que cambian las sedes:** `InstitutionTests` usa una clínica nueva por prueba (`ClinicKit.NewClinicAdminAsync`): la sede principal de la primera clínica tiene consultorios y stock, y ya no se puede borrar.

**Migración:** se comprobó en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después): la clínica sin sedes recibió "Sede principal"; consultorios, citas, lotes y movimientos quedaron en ella; el stock por sede (65) coincide con el de los insumos y con los lotes; al revertir y volver a aplicar se conserva. `Down` no se puede aplicar si una clínica tiene lotes o citas en más de una sede.

**Pruebas:** back 583 (`BranchDataTests` y `BranchStockTests` nuevas; ajustadas las de variables, alertas, reportes e institución). Front: `tsc` y lint sin cambios.
