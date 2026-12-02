# MC-00: multi-clínica con sedes (índice y diseño general)

- **Responsable:** Jorge Flores
- **Estado:** **propuesta en espera**, replanteada el 2026-12-01. Reemplaza la versión del 2026-11-16 (`plan-multiclinica.md`), que no tenía sedes ni alcance por sede. **No se implementa hasta que lo indiques.**
  - Las decisiones marcadas ✅ son las que ya tomaste.
  - Las marcadas 🔍 son propuestas que faltan aprobar; sus preguntas están en § 3.
  - Por ahora el backend sigue para una sola clínica.
- **Por qué:** el sistema se venderá a varias clínicas. **Ninguna clínica puede ver los datos de otra**, aunque tengan el mismo dueño. Dentro de una clínica, el personal ve todas las sedes o solo las suyas, según su rol y su alcance.
- **Este documento** es el diseño general. Lo que se implementa, archivo por archivo, está en los planes de cada fase.

## Planes

| Plan | Qué hace | Front | Depende de |
|---|---|---|---|
| [MC-01](./MC-01-clinicas-y-aislamiento.md) | Clínicas, la ficha como vínculo persona–clínica, elegir la clínica al entrar y el aislamiento automático | [Plan 13](../../../front/docs/planes-implementacion/13-multiclinica-eleccion-de-clinica.md): elegir y cambiar de clínica | — |
| [MC-02](./MC-02-sedes-en-los-datos.md) | La sede en consultorios, citas, atenciones, stock, órdenes, esterilización y cobros | Se planifica al retomar MC-02 | MC-01 |
| [MC-03](./MC-03-roles-y-alcance.md) | El alcance por sede, las historias y la agenda del médico, y el Jefe de inventario | Se planifica al retomar MC-03 | MC-01 (el filtro de sede, también MC-02) |
| [MC-04](./MC-04-mensajeria-por-clinica.md) | Cada clínica con su WhatsApp y su correo | Se planifica al retomar MC-04 | MC-01 |

Al terminar cada plan se hace su commit. Al terminar los cuatro, lo vigente pasa a `estructura-base.md` y `endpoints-api.md`, lo pendiente a `backlog.md`, y se borra esta carpeta.

## 1. La idea en simple

| Nivel | Qué es | Ejemplo |
|---|---|---|
| **Persona** | Una cuenta: correo, contraseña y "Mi perfil". Puede trabajar en varias clínicas. | Dra. Torres |
| **Clínica** (institución) | Un negocio con su propia razón social y RUC. Tiene sus pacientes, su personal, su catálogo de tratamientos y sus reportes. Contable, legal y organizacionalmente es independiente. | Clínica Sonrisa (RUC 179…) |
| **Sede** | Un local de la clínica. Tiene sus consultorios, su bodega con su stock y su esterilización. | Sonrisa Norte, Sonrisa Sur |

Cómo funciona:

1. **Al entrar, se elige la clínica.** Quien trabaja en una sola clínica entra directo. Quien trabaja en varias, médico o administrador, elige en una pantalla y puede cambiar desde el menú.
2. **Dentro de la clínica, el alcance decide las sedes.** Cada persona ve **toda la clínica** o **solo sus sedes asignadas**.
   - Ejemplo: el jefe de inventario con alcance "toda la clínica" ve el stock de todas las sedes.
   - Ejemplo: el encargado de la bodega de Sonrisa Norte, con alcance "sus sedes", ve solo el stock de esa sede.
3. **Los pacientes son de la clínica, no de la sede.** El mismo paciente se atiende un día en la sede Norte con un médico y otro día en la sede Sur con otro. Su historia clínica es una sola.
4. **Un médico no puede tener dos citas a la misma hora**, en ninguna sede de la clínica.

Ejemplo de aislamiento: la Dra. Torres trabaja en Clínica Sonrisa y en Clínica Dental Sur. Si entra a Sonrisa, solo ve los pacientes de Sonrisa. Si pide por su `id` un paciente de Dental Sur, recibe `404`, como si no existiera. Para verlo tiene que cambiar de clínica.

## 2. Decisiones

| # | Decisión | Estado |
|---|---|---|
| C1 | **Una sola base de datos, con la columna `institution_id`** en las tablas de datos de cada clínica | ✅ Aprobada (2026-11-16) |
| C2 | **Clínica y sede.** Una clínica es una razón social distinta. Entre clínicas **nunca** hay datos ni reportes juntos, aunque tengan el mismo dueño. | ✅ Aprobada (2026-12-01) |
| C3 | **Elegir la clínica al entrar.** Todos lo hacen si tienen más de una, también el administrador. Se cambia desde el menú, sin volver a escribir la contraseña. | ✅ Aprobada (2026-12-01) |
| C4 | **Aislamiento automático:** la clínica viaja en el token, con un filtro global de EF Core y asignación automática al guardar | ✅ Aprobada (2026-11-16) |
| C5 | **El vínculo persona–clínica es la ficha del personal** (`staff_members`), sin una tabla nueva | 🔍 Propuesta |
| C6 | **Qué es de la clínica y qué de la sede** (§ 5) | 🔍 Propuesta |
| C7 | **Alcance por persona:** "toda la clínica" o "sus sedes asignadas". El administrador siempre tiene toda la clínica. | ✅ Aprobada la idea (2026-12-01); el detalle 🔍 |
| C8 | **Roles de sistema:** Administrador, Recepción, Personal médico y el nuevo **Jefe de inventario** (§ 2.2) | ✅ Aprobada la lista (2026-12-01); los módulos de cada uno 🔍 |
| C9 | **El médico ve a todos los pacientes de la clínica, pero solo la historia clínica de los suyos.** Ve sus citas, sin poder agendar, y no ve el inventario. **Su paciente** es aquel al que le hizo una práctica, una atención o una cita (§ 2.3). Lo delicado es la historia: la lista y los datos del paciente no se limitan. | ✅ Aprobada (2026-12-01, ajustada ese mismo día) |
| C10 | **Un tratamiento cuesta lo mismo en todas las sedes** | ✅ Aprobada (2026-12-01) |
| C11 | **Stock por sede.** El catálogo de insumos es de la clínica; el stock, los lotes y los movimientos, de cada sede. Las transferencias entre sedes no se hacen ahora, pero el diseño las permite. | ✅ Aprobada la idea (2026-12-01); el detalle 🔍 |
| C12 | **Zona horaria por clínica** (`institutions.time_zone`) | ✅ Aprobada (2026-11-16) |
| C13 | **Clínica desactivada:** nadie entra a ella y sus datos no se borran | ✅ Aprobada (2026-11-16) |
| C14 | **Datos existentes:** la institución de hoy pasa a ser la primera clínica, y su sede principal recibe los consultorios, el stock y las citas | 🔍 Propuesta |
| C15 | **Crear clínicas:** por configuración al arrancar, sin pantalla. El rol de plataforma (dueño de ClinicApp) queda a futuro. | ✅ Provisional (2026-11-16) |
| C16 | **Mensajería por clínica:** cada clínica administra, desde la app, sus medios de contacto con los pacientes: su número de WhatsApp y su remitente de correo (§ 9, MC-04) | ✅ Aprobada (2026-12-01) |

### 2.1 El vínculo persona–clínica (C5)

`staff_members` ya es "la persona del personal" y ya tiene las sedes asignadas (`staff_branch_assignments`). Con multi-clínica pasa a ser **la ficha de la persona en una clínica**:

| Tabla | Qué guarda | Ejemplo |
|---|---|---|
| `users` (la persona) | Correo, usuario, contraseña, "Mi perfil" y el bloqueo de seguridad. **Una fila por persona.** | Dra. Torres, `mtorres@gmail.com` |
| `staff_members` (su ficha en una clínica) | Clínica, rol base, roles de acceso, profesional, sedes, alcance y estado en esa clínica. **Una fila por persona y clínica.** | Torres en Sonrisa: médico, sedes Norte y Sur · Torres en Dental Sur: administradora |

- **De `users` pasan a la ficha:** `role` (rol base), `professional_id` y los roles de acceso (`user_access_roles` → `staff_member_access_roles`).
- **El estado se separa:**
  - `users.status = blocked` bloquea a la persona en todas sus clínicas: es de seguridad, por ejemplo una cuenta robada;
  - `staff_members.status = inactive` la da de baja solo en esa clínica: deja de ver esa clínica y sigue entrando a las otras.
- **"Mi perfil" es de la persona:** el mismo nombre, título y foto en todas sus clínicas. Su profesional sí es de cada clínica, porque cada una tiene su catálogo.
- **Una contraseña para todo:** recuperarla la cambia en todas sus clínicas.
- **Un administrador no ve las otras clínicas** de su personal. Si agrega a alguien que ya tiene cuenta, solo se crea la ficha en su clínica: no ve ni cambia la contraseña de esa persona.

### 2.2 Roles de sistema y alcance (C7, C8, C9)

Se mantienen los roles de acceso por módulos (ADM-03). Cada clínica tiene los suyos: los de sistema se siembran al crear la clínica, y el administrador puede crear roles propios. Se agrega:

- **El alcance**, en la ficha (`staff_members.scope`): `clinica` (toda la clínica) o `sedes` (solo sus sedes asignadas). Solo limita lo que es de una sede (§ 5): stock, bodega, esterilización, agenda y cobros. **Los pacientes y su historia nunca se limitan por sede.**
- **Dos módulos nuevos:**
  - `mi_agenda`: ver solo sus propias citas, en todas las sedes, sin crearlas ni moverlas;
  - `historias_todas` ("Todas las historias clínicas"): con `historia_clinica`, ver la historia de **cualquier** paciente de la clínica. Sin él, `historia_clinica` da solo la historia de sus pacientes (§ 2.3).

  La lista de pacientes y sus datos no se limitan: quien tiene `pacientes` ve a todos.
- **El rol de sistema Jefe de inventario** (`builtin = 'inventario'`), con su **rol base** `inventario`.
  - Hoy las escrituras del inventario piden, además del módulo, el rol base `admin` o `recepcion`.
  - Esa regla pasa a aceptar también `inventario`: sin eso, el jefe de inventario no podría registrar entradas ni salidas.

| Rol de sistema | Módulos | Alcance |
|---|---|---|
| **Administrador** | Todos | Siempre `clinica` |
| **Recepción** | `panel`, `pacientes`, `citas`, `tratamientos`, `inventario`, `mensajeria`, `finanzas` | `clinica` por defecto: ve todas las citas de la clínica. Con `sedes`, solo las de sus sedes. |
| **Personal médico** | `panel`, `pacientes`, `mi_agenda`, `historia_clinica`, `tratamientos` | No aplica: ve sus citas en todas las sedes |
| **Jefe de inventario** | `panel`, `inventario` | `clinica`: todas las sedes. Con `sedes`: solo su bodega (el encargado de una bodega). |

Respecto de hoy cambia lo siguiente:
- **Recepción** conserva el inventario por ahora (aprobado el 2026-12-01).
- **Personal médico** deja `citas` y recibe `mi_agenda`. Conserva `pacientes`. Como no tiene `historias_todas`, su historia clínica se limita a sus pacientes.
- **Administrador** recibe `historias_todas`, como todos los módulos. Una clínica puede dárselo también a otro rol, por ejemplo un director médico.

**Quitarle el inventario a recepción** tiene que poder hacerse. **Hoy ya se puede,** porque solo el rol Administrador está protegido, y con multi-clínica cada clínica lo decide para sus roles:
- **A toda recepción:** en *Personal y accesos → Roles*, se le quita el módulo Inventario al rol Recepción.
- **A una sola persona:** se crea un rol propio sin Inventario (por ejemplo, "Recepción sin bodega") y se le asigna a ella en lugar de Recepción.

Las cuentas que hoy tienen esos roles se migran así (§ 6).

### 2.3 Las historias del médico (C9)

**El médico ve a todos los pacientes** de la clínica: la lista, la ficha y los datos de contacto. **La historia clínica,** en cambio, solo la de sus pacientes, salvo que tenga `historias_todas`. La historia es:
- los antecedentes (`clinical_records` y sus versiones);
- las atenciones, con sus notas (`clinical_encounters`, `encounter_notes`);
- los adjuntos, como las radiografías (`clinical_attachments`).

Los tratamientos realizados **no** se limitan: también los usan finanzas y la ficha del paciente.

**Un paciente es del médico** si tiene, con el profesional vinculado a su ficha en esa clínica, al menos una de estas:

| Qué | Dónde está | Columna |
|---|---|---|
| **Una cita** | `appointments` | `professional_id` |
| **Una atención** | `clinical_encounters` | `professional_id` |
| **Una práctica** (tratamiento realizado) | `treatment_assignments` | `professional_id` |

- **Citas que cuentan:** también las futuras, así el médico puede revisar la historia antes de atender al paciente. Las canceladas no cuentan, porque nunca se atendió.
- **Se calcula al consultar, sin asignarlo a mano.** Cuando recepción agenda a un paciente con un médico, el médico ya puede abrir su historia. Hace falta un índice por profesional en las tres tablas: citas y atenciones ya lo tienen; los tratamientos realizados, no.
- **De su paciente ve la historia completa,** también las atenciones de otros médicos de la clínica, porque la historia es una sola.
- **Atender a alguien sin cita:** recepción le agenda la cita, aunque sea para ese momento. Desde ahí es su paciente.
- **No hay registro sin médico:**
  - una cuenta limitada sin profesional vinculado no ve ninguna historia;
  - los tratamientos realizados por pasos, que hoy quedan sin profesional, no cuentan.
- **La historia de un paciente que no es suyo** responde `404`, igual que una de otra clínica (§ 7). El paciente sí aparece en la lista y en su ficha.

## 3. Preguntas

Todas respondidas (2026-12-01).

| # | Pregunta | Respuesta |
|---|---|---|
| P1 | ¿Qué es un "paciente asignado" al médico? | El paciente al que le hizo una práctica, una atención o una cita. Detalle en § 2.3. |
| P2 | Recepción, ¿deja el inventario? | No, por ahora lo conserva. Debe poder quitársele: ya se puede editando sus roles (§ 2.2). |
| P3 | El encargado de una bodega, ¿es el mismo rol Jefe de inventario con alcance `sedes`, o un rol aparte? | El mismo rol: el alcance hace la diferencia. Si la clínica quiere otro nombre ("Bodega"), crea un rol propio con el módulo `inventario`. |
| P4 | ¿Un médico se ofrece en la agenda de cualquier sede o solo en las suyas? | **De cualquier sede de la clínica**, tenga o no sedes asignadas, para no sumar trámites. Lo único que se revisa es que no tenga otra cita a la misma hora. Las sedes asignadas del médico no limitan su agenda. |
| P5 | ¿Cada sede tiene su propio stock mínimo de un insumo? | Sí: una sede pequeña necesita menos. El mínimo pasa del insumo al stock de cada sede. |
| P6 | Mensajería: ¿cada clínica con su número y su remitente? | Sí: cada clínica administra sus medios de contacto con los pacientes (C16, MC-04). |
| P7 | Solicitudes de acceso (`access_requests`): sin sesión no se sabe a qué clínica van | El formulario pide el **código de la clínica** (`slug`, por ejemplo `sonrisa`), que la clínica le da a su personal. La solicitud la ve el admin de esa clínica. |
| P8 | Con la clínica elegida, ¿las demás pestañas del navegador cambian también? | Sí: una clínica a la vez por navegador, con un aviso y una recarga en las otras pestañas. Para trabajar en dos clínicas a la vez se usan dos navegadores. |

## 4. Entrar y cambiar de clínica (C3)

1. **Escribe su correo y contraseña** (`POST /auth/login`). La API busca sus fichas activas en clínicas activas.
2. **Con una sola clínica,** entra directo, igual que hoy.
3. **Con varias,** la API todavía no entrega la sesión. Responde:
   - la lista de clínicas, con su nombre, su logo y su rol en cada una, con la última que usó marcada;
   - un **pase de selección**: un código firmado que dura 5 minutos y solo sirve para elegir.
4. **Elige una** (`POST /auth/select-institution`, con el pase). La API verifica la ficha y entrega la sesión de esa clínica.
5. **Cambiar de clínica:** en el menú del usuario. Usa el mismo endpoint con la sesión actual, cierra la sesión de la clínica anterior y el frontend recarga los datos.
6. **Siempre se ve dónde está:** el nombre y el logo de la clínica actual van en el encabezado.

Sin ninguna clínica activa, el login responde `403`: "No tienes una clínica activa. Comunícate con el administrador de tu clínica."

**El token** trae la clínica (`institution_id`), el rol base y los módulos de esa clínica, el alcance y, con alcance `sedes`, las sedes. Como hoy con los módulos, un cambio se aplica en la siguiente renovación (15 minutos como máximo).

**La API nunca acepta la clínica desde el cuerpo, la URL ni un encabezado.** La única excepción es `select-institution`, que verifica la ficha antes de emitir el token.

## 5. Qué es de la clínica y qué de la sede (C6, C11)

**Regla:** llevan `institution_id` las tablas que se consultan solas. Las hijas que solo se leen por su padre la heredan de él, y la API verifica que lo que referencian sea de la misma clínica.

| Tabla | `institution_id` | `branch_id` (sede) | Nota |
|---|:-:|:-:|---|
| `users`, `password_reset_tokens` | — | — | Son de la persona |
| `refresh_tokens` | ✅ sin filtro | — | La clínica de esa sesión; se lee por su token |
| `staff_members` | ✅ | (sus sedes en `staff_branch_assignments`) | La ficha en esa clínica (C5). El documento no se repite **dentro** de la clínica: el índice único `ix_staff_members_document` pasa de `(document_type, document_number)` a `(institution_id, document_type, document_number)`. |
| `access_roles` | ✅ | — | Roles por clínica; el nombre no se repite **dentro** de la clínica |
| `access_requests` | ✅ | — | Por el código de la clínica (P7) |
| `institution_branches` | ✅ (ya la tiene) | — | |
| `professionals`, `professional_absences` | ✅ | — | Un profesional atiende en varias sedes |
| `professional_types`, `specialties`, `archive_categories`, `archive_tags` | ✅ | — | Cada clínica arma sus catálogos; se siembran al crearla |
| `patients` | ✅ | — | **De la clínica.** La cédula repetida se revisa dentro de la clínica: la revisión de la API ya pasa por el filtro global, y la base no tiene un índice único. El candado por cédula (`patient-document:…`) agrega la clínica, para que dos clínicas no se esperen entre sí. El mismo paciente en dos clínicas son **dos registros independientes**, cada uno con su número de historia, su consentimiento y su historia, sin enlace entre ellos (C2). |
| Historia clínica: `clinical_records`, `clinical_encounters`, `clinical_attachments` | ✅ | atención: ✅ | La atención guarda la sede donde se atendió: la de la cita o, sin cita, la que se elige |
| `treatments` | ✅ | — | Un precio para todas las sedes (C10) |
| `treatment_assignments` | ✅ | ✅ | La de su atención o, en el registro por pasos, la que se elige. Los insumos salen de esa sede. |
| `rooms` | ✅ | ✅ obligatoria | El nombre no se repite dentro de la sede |
| `appointments` | ✅ | ✅ obligatoria | Hace falta aunque la cita no tenga consultorio. Si tiene, el consultorio debe ser de esa sede. |
| `schedule_blocks` | ✅ | la del consultorio | Un bloqueo de un profesional vale en todas las sedes |
| `inventory_items` | ✅ | — | **Catálogo** de la clínica: nombre, unidad y costo |
| `inventory_stock` (nueva) | ✅ | ✅ | Stock y mínimo de cada insumo en cada sede (P5) |
| `stock_lots`, `stock_movements` | ✅ | ✅ | |
| `suppliers` | ✅ | — | |
| `purchase_orders` | ✅ | ✅ | La sede que recibe la mercadería |
| `sterilization_cycles` | ✅ | ✅ | |
| `financial_payments` | ✅ | ✅ | Sede donde se cobró, para la caja de cada sede |
| `outbound_messages`, `message_templates` | ✅ | — | Por clínica (C16) |
| `message_channels`, `message_variables`, `message_contingency_rules` | — | — | Catálogos del sistema, iguales para todas |
| Hijas (`treatment_consumptions`, `purchase_order_lines`, `sterilization_cycle_items`, `encounter_notes`, `clinical_record_versions`, etiquetas y auditoría de adjuntos, `staff_member_access_roles`) | — | — | Se leen por su padre |

Más adelante, **toda tabla nueva de datos de una clínica lleva `institution_id`**, y `branch_id` si es de una sede.

**Stock por sede (C11):**
- La regla central de hoy (el stock es la suma de los lotes) pasa a ser **por insumo y sede**. `StockService` bloquea la fila de `inventory_stock` de esa sede.
- `inventory_items.stock` y `min_stock` pasan a `inventory_stock`.
- **Total de la clínica:** con alcance `clinica` se ve también la suma de las sedes; con alcance `sedes`, solo las suyas.
- **Recibir una orden de compra** crea los lotes en su sede.
- **Un tratamiento realizado** descuenta de la sede de la atención.
- **Transferencias, a futuro:** serán una salida en una sede y una entrada en otra, con un tipo de movimiento nuevo. No hace falta cambiar ninguna tabla.

**Agenda entre sedes:**
- `AvailabilityService` ya revisa que el profesional no tenga otra cita en ese horario en toda la base. Con multi-clínica, esa revisión es de **toda la clínica**, nunca por sede.
- El choque de consultorio sigue siendo por consultorio.
- **Lo que no se puede evitar:** que un médico tenga citas a la misma hora en **dos clínicas distintas**. Cada clínica tiene su propio registro de profesional y no ve la agenda de la otra. Queda para "Mi agenda en todas mis clínicas" (§ 10).

**Numeración de historias:** el N.° de historia (`HC-000123`) pasa a ser por clínica: cada clínica empieza en 1. Se cambia la secuencia global `patient_record_number_seq` por un contador por clínica.

**Archivos adjuntos:** la ruta pasa a ser `{institutionId}/{patientId}/{id}.{ext}`.

## 6. Datos existentes (C14)

- **La clínica:** la fila de `institutions` de hoy (`id` fijo `…0000c1`) es la primera clínica. Recibe `slug`, `time_zone` (`America/Guayaquil`) y `active`.
- **Sus datos:** todas las filas existentes reciben su `institution_id`, y lo que es de sede recibe la **sede principal**. Si no hay ninguna sede, la migración crea "Sede principal".
- **Las cuentas:**
  - cada cuenta pasa a su ficha (`staff_members`, que ya existe para casi todas), con su rol base, su profesional y sus roles de acceso;
  - el alcance queda `clinica` para todas, así nadie pierde lo que hoy ve.
- **Los roles de sistema:**
  - Recepción no cambia;
  - Personal médico cambia `citas` por `mi_agenda`;
  - Administrador recibe `mi_agenda` e `historias_todas`;
  - se siembra Jefe de inventario, sin asignárselo a nadie.
- **El stock:** el de cada insumo pasa a `inventory_stock` de la sede principal, con su mínimo.
- **Semillas de desarrollo** (solo en `Development`):
  - "Clínica demo", con dos sedes;
  - una segunda clínica, "Clínica prueba";
  - `medico@clinica.com` también trabaja en "Clínica prueba", como administrador, para probar la elección y el cambio de clínica;
  - un jefe de inventario con alcance `sedes`.

La migración se revisa con `dotnet ef migrations script` y se prueba en `clinicapp_migcheck` (copia de la base de desarrollo, borrada después).

## 7. Aislamiento automático (C4)

| Pieza | Qué hace |
|---|---|
| `TenantContext` | La clínica, el alcance y las sedes de la petición, leídos del token. Sin sesión, la clínica es "ninguna". |
| Filtro global (`HasQueryFilter`) | Toda entidad `ITenantEntity` se filtra por la clínica de la sesión, también en `Include`, `Count` y `Any`. **Sin sesión no devuelve nada.** |
| Filtro de sede | Las entidades `IBranchEntity` se filtran además por las sedes de la sesión cuando el alcance es `sedes`. |
| Filtro del médico | Con `historia_clinica` y sin `historias_todas`, la historia clínica se limita a la de sus pacientes (§ 2.3). Con `mi_agenda` y sin `citas`, las citas se limitan a las suyas. |
| Al guardar | Las filas nuevas reciben la clínica de la sesión. Si alguna trae otra clínica, o una sede fuera de su alcance, la API no guarda nada. |
| SQL escrito a mano | Los `FOR UPDATE` del stock y los candados de la agenda agregan la clínica |
| Lo que corre sin sesión | El login, la renovación, la recuperación de contraseña y las tareas en segundo plano (mensajería, limpieza de adjuntos) usan `IgnoreQueryFilters()` **a propósito**, con un comentario de por qué. Lo que hacen, lo hacen clínica por clínica. |
| `id` de otra clínica o de una sede fuera del alcance | `404`, nunca `403`, para no revelar que existe. Dentro de un cuerpo, `400` ("El insumo no existe"). |

## 8. Endpoints

- **`POST /auth/login`:**
  - con una sola clínica, igual que hoy;
  - con varias, `200` sin sesión ni cookie: `{ requiresInstitution: true, selectionToken, institutions: [{ id, name, logoText, logoImage, role, lastSelected }] }`;
  - sin ninguna activa, `403`.
- **`POST /auth/select-institution`** (nuevo), `{ institutionId, selectionToken? }`:
  - con el pase, después del login; con la sesión, para cambiar de clínica;
  - responde `{ accessToken, expiresIn, user }` con la cookie de la clínica elegida;
  - `401` si el pase no vale o venció; `403` si no trabaja ahí o su ficha o la clínica están desactivadas.
- **`user`** (en las respuestas de sesión y en `GET /auth/me`): el rol, los módulos y el profesional son los de la clínica actual. Se agregan:
  - `institution`: la clínica actual;
  - `institutions`: sus clínicas, para el menú;
  - `scope`: el alcance;
  - `branchIds`: las sedes de su alcance.
- **`POST /auth/refresh`:** mantiene la clínica de la sesión. `401` si la clínica o la ficha se desactivaron.
- **Sede en los endpoints que la usan:**
  - las listas de stock, citas, órdenes, ciclos y pagos aceptan `?branchId=` para filtrar, siempre dentro del alcance;
  - al crear, la sede va en el cuerpo y se valida contra el alcance.
- **Nuevo:** `GET /branches/mine` devuelve las sedes que la persona puede usar, para los selectores del frontend.

## 9. Fases

Cada fase es un plan de esta carpeta, con su lista exacta de archivos y entidades, y un commit (§ Planes).

| Fase | Qué incluye | Back | Front |
|---|---|---|---|
| **MC-01: clínicas y aislamiento** | `institution_id` en las tablas de § 5; la ficha como vínculo (C5); login con elección de clínica; token; filtro global; zona horaria por clínica; numeración por clínica; semillas; migración de los datos existentes | `Common/Tenancy/` (nuevo), `AppDbContext`, `Auth/*`, `Staff/*`, `Institution/*`, las configuraciones de todos los módulos, `Program.cs` | Pantalla "¿A qué clínica quieres entrar?", "Cambiar de clínica" en el menú, aviso entre pestañas, clínica en el encabezado |
| **MC-02: sedes en los datos** | `branch_id` en consultorios, citas, atenciones, stock, órdenes, ciclos y pagos; `inventory_stock`; `StockService` por sede; la agenda valida que el consultorio sea de la sede | `Appointments/*`, `Inventory/*`, `ClinicalHistory/*`, `Finance/*`, `Reports/*` | Selector de sede en agenda, inventario, esterilización y cobros; consultorios por sede en Administración |
| **MC-03: roles y alcance** | Alcance en la ficha; filtro de sede; módulos `mi_agenda` e `historias_todas`; rol de sistema y rol base Jefe de inventario (las escrituras del inventario lo aceptan); filtro de la historia del médico (§ 2.3) con el índice por profesional en `treatment_assignments`; migración de los roles | `Auth/AccessModules.cs`, `Auth/Roles.cs`, `AccessRoles*`, `Inventory/*` (la regla del rol base), `Staff/*`, `ClinicalHistory/*`, `Common/Tenancy/` | Alcance en la ficha del personal; agenda de solo lectura del médico; aviso cuando abre la historia de un paciente que no es suyo; menú según los módulos nuevos |
| **MC-04: mensajería por clínica** | Cada clínica administra sus medios de contacto con los pacientes (C16): <ul><li>la configuración de correo y WhatsApp pasa del `.env` del servidor a la base, por clínica, con los secretos cifrados (ASP.NET Data Protection);</li><li>cada clínica tiene su URL de webhook;</li><li>el despachador procesa clínica por clínica;</li><li>plantillas, historial e indicadores por clínica;</li><li>los correos al personal salen con el correo de la plataforma (VALO), que sigue en el servidor.</li></ul> | `Messaging/*` | En Administración, una pantalla para configurar los canales de la clínica (datos de Meta y del proveedor de correo) y probarlos |

**El orden importa:**
- MC-01 va primero;
- MC-02 y MC-03 pueden ir en cualquier orden;
- MC-04 es obligatoria antes de que una segunda clínica use la mensajería.

## 10. Pruebas

Con **dos clínicas** (A = demo, B = prueba), y la A con dos sedes (Norte y Sur):

- **Aislamiento entre clínicas:**
  - en las listas, A no ve pacientes, citas, historias, tratamientos, insumos, proveedores, órdenes, ciclos, pagos ni mensajes de B;
  - por `id`, `GET`, `PUT` y `DELETE` de un registro de B desde A responden `404`, y el registro de B no cambia;
  - con referencias de B dentro de un cuerpo (una orden con un insumo de B, una cita con un paciente de B), `400`;
  - la misma cédula se registra en A y en B, como paciente y como ficha del personal; repetida dentro de la misma clínica, `409`.
- **Alcance de sede:**
  - el jefe de inventario de Norte con alcance `sedes` no ve el stock ni las órdenes de Sur, y una salida en Norte no toca el stock de Sur;
  - con alcance `clinica`, ve las dos sedes y el total.
- **Agenda:**
  - un médico con una cita en Norte no puede tener otra a la misma hora en Sur (`409`);
  - un consultorio de Sur no se usa en una cita de Norte (`400`);
  - recepción con alcance `clinica` ve las citas de las dos sedes.
- **Médico:**
  - ve la lista de todos los pacientes y sus fichas;
  - abre la historia de sus pacientes (§ 2.3): con una cita (también futura), una atención o una práctica con él. La de uno con solo una cita cancelada, o de otro médico, responde `404`;
  - de sus pacientes ve la historia completa, también las atenciones de otros médicos;
  - sus citas en las dos sedes, sin poder crear, mover ni cancelar (`403`);
  - el inventario responde `403`.
- **Jefe de inventario:** registra entradas y salidas. Una recepcionista con un rol sin `inventario` recibe `403`.
- **Una persona, varias clínicas** (`medico@clinica.com`, médico en A y admin en B):
  - el login responde la lista y el pase; con una sola clínica entra directo;
  - elegir B da el rol admin de B; una clínica donde no trabaja, `403`; un pase vencido o usado como token, `401`;
  - cambiar de A a B revoca la sesión de A; la renovación mantiene la clínica.
- **Desactivados:**
  - con B desactivada, no aparece en la lista y renovar una sesión de B da `401`;
  - con la ficha desactivada en A, la persona sigue entrando a B.
- **Zona horaria:** con A en `America/Guayaquil` y B en `Asia/Tokyo`, "hoy" es distinto para cada una.
- **Migración:** los datos existentes quedan en la primera clínica y su sede principal, y nadie pierde lo que veía.
- **Regresión:** todas las pruebas actuales del back siguen pasando, con la clínica demo.

## 11. Al terminar (pendientes para `backlog.md`)

- El rol de plataforma (dueño de ClinicApp), con su pantalla para crear y desactivar clínicas (C15).
- El cobro a las clínicas por usar ClinicApp (suscripción, suspender el acceso por falta de pago). Es distinto de los pagos de los pacientes.
- Transferencias de stock entre sedes (C11).
- "Mi agenda en todas mis clínicas": una vista del médico solo con sus citas de todas sus clínicas (hora, clínica y nombre del paciente), sin acceso a las historias. Evitaría que tenga citas a la misma hora en dos clínicas (§ 5).
- Una dirección web propia por clínica (`slug`), con su logo en el login.
- Actualizar `estructura-base.md`, `endpoints-api.md` y `documentacion/arquitectura-frontend.md`, y borrar este plan.
