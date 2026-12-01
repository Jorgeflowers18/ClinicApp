# Pruebas del backend — ClinicApp

Proyecto: `back/tests/ClinicApp.Api.Tests` (xUnit). Hay dos tipos de prueba:

| Carpeta | Tipo | Qué prueba | Necesita la base |
|---|---|---|---|
| `Unit/` | Unitarias | Reglas sueltas sin base de datos: zona horaria, validaciones, cálculos, formatos | No |
| `Integration/` | Integración | La API completa: endpoints, roles, validación, base de datos y concurrencia | Sí |

## Requisitos

1. **SDK de .NET 10** (el mismo que la API).
2. **Para las pruebas de integración, PostgreSQL levantado** con Docker. Desde `back/`:
   ```bash
   docker compose up -d
   ```

## Cómo funcionan las de integración

- Levantan la API en memoria (`WebApplicationFactory`) y le hacen peticiones HTTP reales, con las cuentas de prueba (`admin@clinica.com`, `recepcion@clinica.com`, `medico@clinica.com`).
- **Usan su propia base, `clinicapp_test`,** en el mismo contenedor. **Al empezar la borran y la vuelven a crear** con todas las migraciones. La base de desarrollo (`clinicapp`) no se toca nunca.
- Los adjuntos de prueba van a una carpeta temporal que se borra al terminar.
- Para usar otra base, define la variable `CLINICAPP_TEST_DB` con una cadena de conexión de PostgreSQL antes de ejecutar.

## Comandos

Todos desde la carpeta `back/`.

| Qué | Comando |
|---|---|
| **Todas las pruebas** | `dotnet test` |
| Solo las unitarias (sin base de datos) | `dotnet test --filter "FullyQualifiedName~ClinicApp.Api.Tests.Unit"` |
| Solo las de integración | `dotnet test --filter "FullyQualifiedName~ClinicApp.Api.Tests.Integration"` |
| Las de un módulo (por ejemplo, pacientes) | `dotnet test --filter "FullyQualifiedName~PatientsTests"` |
| Una sola prueba | `dotnet test --filter "FullyQualifiedName~Cedula_repetida_responde_409_con_el_campo"` |
| Ver el nombre de cada prueba al ejecutarse | `dotnet test --logger "console;verbosity=normal"` |
| Listar las pruebas sin ejecutarlas | `dotnet test --list-tests` |

**Resultado esperado:** al final aparece `Correctas! - Con error: 0, Superado: N`. Si alguna falla, el mensaje dice qué petición se hizo, qué código se esperaba y qué respondió la API.

## Pruebas por módulo

| Módulo | Archivo | Qué cubre |
|---|---|---|
| `auth` | `Integration/SessionTests.cs` | "Recordarme": sin marcar (o sin enviarlo) la cookie es de sesión y el token vence en 12 horas; marcado, la cookie y el token duran 7 días; la renovación conserva el modo |
| | `Integration/UsersTests.cs` | Gestión de usuarios: solo admin, crear una cuenta y entrar con el enlace (antes no puede), correo repetido sin distinguir mayúsculas, rol y profesional en su campo, vincular y desvincular un profesional, desactivar o cambiar el rol cierra las sesiones, el admin no se desactiva ni se quita el rol, siempre queda un admin aunque el token de otro no haya vencido, un enlace nuevo invalida el anterior y una cuenta desactivada no usa su enlace |
| | `Integration/AccountIdentityTests.cs` | ADM-01: usuario único (8 altas y 6 ediciones simultáneas con el mismo usuario dejan una sola y las demás reciben `409` en su campo; la base rechaza un usuario en mayúsculas escrito sin la API); iniciar sesión con correo, con usuario y con usuario en mayúsculas (y con el campo `email` de antes); usuario inexistente y contraseña mala con el mismo mensaje; recuperar con el usuario (y uno inexistente no genera nada); usuario repetido sin distinguir mayúsculas, formato inválido o reservado, conservarlo al editar sin enviarlo y quitarlo con vacío; disponibilidad (libre, ocupado, cuenta excluida, formato, quien no es admin); cuenta pendiente hasta usar el enlace; bloquear cierra las sesiones, responde 403 y no genera enlaces; inactiva por estado; el admin no se bloquea; el último admin no se bloquea; "Restablecer acceso" (`revokeSessions`) cierra las sesiones; cambiar mi usuario en Mi perfil |
| | `Unit/UsernamesTests.cs` | Reglas del nombre de usuario con los mensajes del front: largo, primera letra, caracteres, tildes, `@`, reservados sin distinguir mayúsculas, normalización y atributo que acepta vacío |
| | `Integration/AccessRequestsTests.cs` | ADM-02: envío público (queda `pending` con nombres y usuario propuesto en minúsculas; nombres tomados del nombre completo; el mismo correo actualiza la abierta y la vuelve a `pending`; si la anterior tiene cuenta, se crea otra; 10 envíos simultáneos dejan una; usuario propuesto inválido; respuesta igual en todos los casos; límite de intentos); listado (orden por actualización, filtro, búsqueda sin tildes y por usuario, estado desconocido, solo admin); los 8 cambios de estado permitidos y 6 no permitidos; `created` y `pending` no se ponen a mano; quién y cuándo revisó; persona anotada al aprobar; crear la cuenta desde la solicitud (vincula en la misma transacción, sin aprobar no crea nada, si falla la cuenta la solicitud no cambia, 5 altas simultáneas crean una); vincular con una cuenta existente |
| | `Integration/AccessRolesTests.cs` | ADM-03: catálogo de módulos y roles de sistema; crear, editar, desactivar y activar un rol; nombre repetido sin tildes; módulos vacíos o desconocidos; rol Administrador protegido; sin `accesos`, `403`; un rol solo con inventario da inventario y nada más (y los catálogos de apoyo siguen); dos roles suman módulos y la agenda busca pacientes; un módulo da acceso que el rol base no tenía; las restricciones finas siguen con el rol base; al desactivar el rol se pierden sus módulos al renovar (claim vacío ≠ token viejo); un token anterior a ADM-03 usa su rol base; el reporte de Mensajería y las alertas de stock y de envíos fallidos dependen del módulo, no del rol base; módulos en login y `me`; escalada (solo da lo que tiene, el rol Administrador y el rol base admin solo los da un admin, no gestiona cuentas con más permisos); nadie se quita `accesos`; siempre queda quien administre; roles inactivos se conservan pero no se asignan; sin enviar roles se conservan |
| | `Unit/EndpointCoverageTests.cs` | ADM-03: cada endpoint de cada controlador declara su módulo, `[AnyAuthenticated]` o `[AllowAnonymous]`; los módulos pedidos existen; ninguno usa los tres roles fijos como permiso; los roles de sistema reproducen los permisos de antes; nombres de catálogo sin tildes ni mayúsculas |
| `staff` (catálogos) | `Integration/StaffCatalogsTests.cs` | ADM-04: crear, editar, desactivar y activar un tipo; nombres repetidos sin tildes ni mayúsculas (tipos y especialidades); validación; leer con cualquier sesión y escribir con `administracion`; especialidad con tipos compatibles y tipo inactivo que no se agrega; el profesional guarda tipo y especialidades y el texto se calcula en orden alfabético (con los contadores); renombrar una especialidad actualiza el texto de sus profesionales; lo nuevo tiene que estar activo y ser compatible, y lo que tenía se conserva; con el texto de antes se vinculan o se crean las especialidades y el tipo se conserva; los profesionales sembrados tienen sus especialidades en el catálogo |
| | `Unit/CatalogNamesTests.cs` | ADM-04: nombres de catálogo sin tildes ni mayúsculas, separar el texto viejo por "·" y texto calculado en orden alfabético |
| `staff` (ficha) | `Integration/StaffTests.cs` | ADM-05: el directorio junta cuenta y profesional en una fila (también profesional sin cuenta y cuenta sin profesional); sin `accesos`, `403`; registrar profesional crea la persona y su profesional; la ficha cambia todo y los nombres pasan a la cuenta y al profesional; si falla una regla no cambia nada; cédula inválida, teléfono inválido, documento repetido (y el mismo número en otro tipo sí); cédula vieja inválida sin cambios no bloquea; sede inexistente; desactivar con citas futuras avisa cuántas; una cuenta con profesional usa su persona y una sin profesional crea otra con sus nombres; al vincular se juntan las dos personas (con documento y teléfono) y al desvincular se separan; vincular desde el profesional también junta; Mi perfil cambia nombres y teléfono; una sede con personal no se borra (con el mensaje de ADM-07); una sede inactiva no se asigna de nuevo, ni al registrar a alguien, pero la que ya tenía se conserva |
| `absences` (vacaciones y permisos) | `Integration/AbsencesTests.cs` | ADM-06: crear, editar y borrar un periodo; fin antes del inicio, periodos que se cruzan (`409`) y periodos seguidos sin días compartidos (válidos); el estado efectivo sale del periodo de hoy y vuelve a `ACTIVE` al día siguiente del fin (con el reloj simulado); `INACTIVE` y `RETIRED` mandan sobre cualquier periodo; no se agenda en un día de vacaciones ni se mueve una cita a un día de permiso; una cita que queda dentro de un periodo nuevo se cuenta en `conflictingAppointments` y se puede cancelar; un profesional retirado no recibe citas; `GET /absences` por rango, más de 366 días (`400`) y sin módulo (`403`) |
| | `Unit/EcuadorianCedulaTests.cs` | ADM-05: los mismos casos que `front/tests/unit/ecuadorian-cedula.test.mjs`: válidas con código consular, vacío, largo, letras, provincia, tercer dígito, secuencias, dígito verificador y documentos que no son cédula |
| Base | `Unit/ClinicClockTests.cs` | "Hoy" en la zona de la clínica, conversión a UTC, rangos de fechas y zona inválida |
| `patients` | `Unit/PatientRulesTests.cs` | Formato y búsqueda del N.° de historia, fechas, limpieza de textos, escape de comodines, cédula ecuatoriana (verificador) y teléfono opcional |
| | `Integration/PatientsTests.cs` | Roles, validación de cada campo, tipo de documento y teléfono opcional, cédula repetida (también con altas simultáneas), búsqueda sin tildes, filtros (estado, género, fecha de registro), orden y paginación, baja lógica, lista de dados de baja (solo admin) y reactivación |
| `inventory` | `Integration/SterilizationTests.cs` | "No futura" según el día de la clínica |
| | `Integration/InventoryOptionsTests.cs` | Listado para selectores: todos los insumos sin paginar (más de 100), por nombre, solo `id`, `name`, `unit` y `kind`, también para el médico |
| `appointments` (catálogos) | `Integration/ProfessionalsAndRoomsTests.cs` | Semilla de desarrollo y vínculo del médico, roles, desactivar, vincular usuarios sin repetir, nombre único de consultorio, responsable de esterilización existente y activo, FK que impide borrar un profesional con ciclos |
| `appointments` (agenda) | `Unit/AppointmentRulesTests.cs` | Cambios de estado permitidos, citas editables, choque de rangos (citas pegadas), duración y lectura de ids opcionales |
| | `Integration/AppointmentsTests.cs` | Hora de la clínica a UTC, roles, validaciones, paciente dado de baja y profesional inactivo, los 4 mensajes de choque, citas pegadas y canceladas, 10 agendados simultáneos (1 gana), edición, estados, listas por rango y paciente, nombre del paciente en la cita, bloqueos, 409 al borrar un tratamiento con citas y citas futuras del profesional |
| `treatments` (realizados) | `Integration/TreatmentAssignmentsTests.cs` | Registro completado con descuento FEFO y movimientos con asignación y paciente, idempotencia por `sourceKey` (también 10 reintentos simultáneos), `409` con otro paciente, registro sin stock, precio del catálogo, validaciones, roles, listas por paciente y por tratamiento (con `patientName` y `treatmentName`), `409` al borrar un tratamiento realizado |
| `clinical-history` | `Unit/ClinicalHistoryRulesTests.cs` | Reglas de las secciones (niega antecedentes, detalle obligatorio, consentimiento, hallazgos, PA, intervalo, interconsulta, alertas, ids de lista), tipo de archivo por los primeros bytes y limpieza del nombre |
| | `Integration/ClinicalHistoryTests.cs` | Roles, historia vacía, revisiones y versiones, guardados simultáneos, validación por campo, referencias inválidas, `references` y 409 al borrar un tratamiento del plan, atención idempotente, una cita por atención, validación de la atención, orden y notas con autor, lista con búsqueda sin tildes y `patientName` en cada fila, los 4 formatos de adjunto, rechazos, vínculo y quitado, limpieza de huérfanos y protocolo de conservación (simulación y real) |
| | `Integration/ClinicalArchiveTests.cs` | Archivo clínico: catálogo (nombres únicos sin tildes, versión, archivar categoría, etiqueta repetida), adjuntar con metadatos (examen recibido, auditoría, revisión), duplicados por SHA-256 (también de adjuntos sin huella; otro paciente sí puede), validación de cada vínculo, edición de un adjunto anterior (versión 0), vínculo con el examen que no se reasigna, archivar y restaurar con concurrencia, roles |
| | `Integration/EncounterRegistrationTests.cs` | Registro de la atención en una transacción: tratamiento realizado con profesional, costo e insumos; propuesto que sale de la historia, examen pendiente y cita completada; reintento sin duplicar ni descontar; reutiliza un registro previo por pasos; si falla no queda nada; dos registros simultáneos de la misma cita; cita cancelada con aviso; tratamiento realizado ajeno; roles |
| `institution` | `Integration/InstitutionTests.cs` | Perfil creado al arrancar, roles, sedes (el servidor da el UUID, reordenar, quitar, cambiar la principal), "Sede N" para sedes sin nombre, ids inválidos, repetidos o ajenos, validación de RUC, correo, sitio web y logo (sin SVG), dos principales, endpoint público sin sesión y sin datos internos; ADM-07: desactivar y activar una sede (guardar el perfil no cambia su estado), la principal no se desactiva y una inactiva no es principal, `PATCH` sin módulo (`403`), sede inexistente (`404`) y sin `active` (`400`) |
| `messaging` (MSG-01) | `Unit/MessagingRulesTests.cs` | Formato de hora (12 h), fecha en español y vigencia ("60 minutos", "72 horas"); reemplazo de las variables en una sola pasada (un valor no se toma como variable); aviso de cambio con la hora anterior y la nueva; el correo MIME (remitente, nombre de la clínica escapado, asunto, texto con el pie, HTML con el enlace clicable); dirección inválida = error definitivo; `smtp` sin datos no arranca y dice cuáles faltan; proveedor desconocido; valores por defecto (3 intentos, esperas de 1 y 5 minutos) |
| | `Integration/MessagingTests.cs` | Confirmación por correo pendiente al agendar y enviada después (con su id del proveedor); sin correo o sin avisos no se registra nada; error reintentable a 1 y 5 minutos y `fallida` al tercero, con el contenido conservado; error definitivo al primer intento con su código; dos despachadores a la vez no envían dos veces; cita agendada a menos de 24 h solo con la confirmación y un solo recordatorio para la agendada con anticipación; cambio de hora con la hora anterior y la nueva; el profesional avisa y el consultorio o las notas no; reprogramar antes de la confirmación la descarta y envía otra; dos cambios seguidos dejan un solo aviso con la hora que el paciente conocía, y volver a esa hora no avisa; reprogramar a menos de 24 h no crea recordatorio; cancelar descarta sin borrar; recuperación de contraseña por la cola, en el momento y con el texto completo; correo con el enlace vencido no se envía; invitación por correo solo si se pide (al crear y con `password-link`); los correos del personal no salen en el historial, el resumen ni el reenvío; `/api/notifications` ya no existe; historial con búsqueda, fechas y filtros (y `400`); resumen sin pendientes ni descartados; reenviar un fallido (y `409`, `403`, `404`); no se reenvía el aviso de una cita cancelada; estado sin secretos; envío de prueba (`200`, `502`, `409`, `400`, `403`) |
| `notifications` | `Integration/NotificationsTests.cs` | La plantilla única: leer, guardar (sin espacios de más), validar y roles. MSG-02 la reemplaza. |
| | `Integration/AlertsTests.cs` | Alertas del día: citas activas de hoy (sin las canceladas), cumpleaños (sin los dados de baja), stock crítico y envíos fallidos; el médico no ve stock ni envíos; sin sesión, 401 |
| `finance` | `Integration/FinanceTests.cs` | Suma de todas las asignaciones, pago parcial y completo, anulación (sin motivo, dos veces), saldo excedido, tratamiento no realizado, fecha futura, pagos simultáneos que no superan el saldo, redondeo (3 × 33,33), resúmenes de tratamiento y de paciente, 400 con varios pacientes, médico sin acceso y estado de la fila |
| `reports` | `Unit/ReportPeriodTests.cs` | Periodo inclusivo en hora de la clínica, periodos inválidos y etiquetas de los días ("lun 12") |
| | `Integration/ReportsTests.cs` | Datos conocidos en marzo de 2031: resumen (con los tratamientos realizados en el periodo), agenda por día de la clínica (también una cita a las 23:30), estados, ocupación con bloqueo recortado y "Sin consultorio", productividad, tratamientos con ingreso estimado; inventario del día; roles y periodo inválido |
| `openapi` | `Integration/OpenApiTests.cs` | El documento OpenAPI declara los números solo como `integer`/`number` (sin `string` ni `pattern`), para que los tipos generados en el frontend no queden como `number | string` |

## Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| `Failed to connect to 127.0.0.1:5433` | La base no está levantada: `docker compose up -d` |
| `database "clinicapp_test" is being accessed by other users` | Quedó otra ejecución abierta. Ciérrala y vuelve a ejecutar. |
| Error de compilación por un archivo en uso | La API está corriendo (`dotnet run`) y bloquea los archivos. Detenla antes de ejecutar las pruebas. |

**Límite de intentos:** las pruebas suben `RateLimits:AuthPerMinute` a 1000 (`ApiFactory`), porque inician sesión decenas de veces por minuto desde la misma IP.

**Tareas en segundo plano:** en las pruebas, el despachador de mensajes no corre solo (`Messaging:RunDispatcher` = `false`). Las pruebas llaman a `MessageDispatcher.RunOnceAsync` y `AttachmentCleanupService.RunOnceAsync` cuando lo necesitan, para que el resultado no dependa del tiempo. Para no esperar un reintento, adelantan `next_attempt_at` en la base.

**Canal de correo de las pruebas:** `ApiFactory` reemplaza el canal real por `FakeMessageChannel` (`api.Messages`), que guarda lo "enviado" y, con `FailFor(destinatario, excepción)`, falla para un destinatario. La falla es por destinatario para no afectar los mensajes de otras pruebas, que comparten la base.
