# ADM-05 — Ficha del personal: una persona con su cuenta y su profesional

- **Responsable:** Jorge Flores
- **Orden:** 5 de [`ADM-00-indice.md`](./ADM-00-indice.md).
- **Estado:** ✅ aprobado e implementado el 2026-11-29 (back y front). Ver § 8.
- **Depende de:** ADM-04 (tipos y especialidades). ADM-07 completa la protección de las sedes asignadas.
- **Sección del front:** Accesos → Usuarios y profesionales:
  - directorio: `saas/pages/unified-access-page.tsx` y `staff-directory.tsx`;
  - Registrar profesional / Editar perfil: `server-profile-dialog.tsx`;
  - Ver perfil;
  - Mi perfil (nombres y teléfono).

## 1. Qué se resuelve

**El directorio se arma en el navegador:** junta `GET /users` y `GET /professionals` por id (`server-people.ts`), y les suma datos guardados en el navegador (`serverStaffSettings`).

**Editar perfil hace tres operaciones seguidas:**
1. `PUT /professionals`;
2. `PUT /users`, si cambió el nombre;
3. guardar en el navegador: nombres, documento, teléfono, tipo, especialidades, sedes, estado y ausencias.

Si falla una a mitad de camino, los datos quedan a medias.

En la base no existen la **cédula**, el **teléfono**, los **nombres y apellidos por separado** ni las **sedes asignadas** a cada persona.

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| F1 | Dónde viven los datos de la persona | Tabla nueva **`staff_members`**, con una fila por persona. Se vincula con su cuenta (`user_id`, 0..1) y con su profesional (`professional_id`, 0..1), y tiene al menos uno de los dos. Es la "persona" que el front ya muestra en el directorio, y la base de "una persona, varias clínicas" de `plan-multiclinica.md`. **Alternativa descartada:** poner las columnas en `users` y en `professionals`, porque cuando están vinculados no se sabría cuál manda. |
| F2 | Nombres | `first_name` y `last_name` en `staff_members`. `users.name` y `professionals.name` siguen como **nombre para mostrar**. Al cambiar los nombres en la ficha, los dos pasan a "nombres apellidos", que es lo que hace hoy el front. El título ("Dra.") va en Mi perfil. |
| F3 | Documento | `document_type` (los mismos valores del front: `cedula`, `pasaporte`, `extranjero`, `ruc` u `otro`) y `document_number`. La **cédula se valida en el servidor** con el mismo algoritmo del front (`ecuadorian-cedula.ts`: provincia, tercer dígito, código 30 consular, secuencias y dígito verificador), en `Common/EcuadorianCedula.cs`. Es **único** por tipo cuando no está vacío: dos personas con la misma cédula → `409`. Igual que el front, solo se valida si el documento cambió, para no bloquear datos viejos. |
| F4 | Sedes asignadas | Tabla `staff_branch_assignments` (persona, sede), con FK `RESTRICT` hacia `institution_branches`. Sirve para cuentas y para profesionales. Sin horario por sede: el modo real del front solo manda las sedes (`siteIds`). Una sede inactiva no se puede asignar de nuevo, pero la que ya estaba se conserva (regla del front). |
| F5 | Una sola operación | `PUT /staff/{id}` guarda en **una transacción** los datos personales, los del profesional (registro, tipo, especialidades y activo), el nombre de la cuenta y las sedes. Reemplaza las tres operaciones del front. |
| F6 | Directorio | `GET /staff` devuelve las filas ya unidas, con todo lo que muestran la tabla y los filtros. **Sin paginar:** una clínica tiene decenas de personas. El front sigue filtrando en el navegador. Si algún día pasan de 500, se agrega paginación. |
| F7 | Crear | "Registrar profesional": `POST /staff` crea la persona y su profesional. "Nuevo usuario": sigue siendo `POST /users`, que ahora crea también la persona (con `firstName` y `lastName`) o la vincula con la del profesional si llega `professionalId`. `POST /professionals` también crea su persona, para no romper la regla F1. |
| F8 | Especialidades al asignar | Reglas de ADM-04 (E4 y E5): compatibles con el tipo, y activas si son nuevas. Al menos una especialidad para un profesional, como exige hoy el front. |
| F9 | Mi perfil | `GET /auth/me` trae `firstName`, `lastName` y `phone` de la persona. `PUT /auth/me/identity` los cambia. El documento y las sedes solo los cambia el admin. |

## 3. Modelo de datos

**`staff_members`:**

| Columna | Tipo | Regla |
|---|---|---|
| `id` | `uuid` | UUID v7 |
| `user_id` | `uuid` null | Índice único parcial. FK a `users`, `RESTRICT`. |
| `professional_id` | `uuid` null | Índice único parcial. FK a `professionals`, `RESTRICT`. |
| `first_name`, `last_name` | `varchar(80)` | Obligatorios |
| `document_type` | `varchar(12)` | Check con los 5 valores. Default `otro`. |
| `document_number` | `varchar(20)` | Índice único parcial `(document_type, document_number) WHERE document_number <> ''` |
| `phone` | `varchar(20)` | Mismo formato que el front: `^\+?[\d ()-]{7,20}$` |
| `created_at`, `updated_at` | `timestamptz` | |

Además, el check `user_id IS NOT NULL OR professional_id IS NOT NULL`.

**`staff_branch_assignments`:** `(staff_member_id, branch_id)` como PK. `CASCADE` con la persona y `RESTRICT` con la sede.

**Migración `FichaPersonal`:**
- una persona por cada cuenta, y una por cada profesional sin cuenta vinculada (por `users.professional_id`);
- nombres separados por el primer espacio, igual que `initialPersonNames` del front: primera palabra como nombre, el resto como apellido;
- documento `otro`, vacío.

## 4. Endpoints

| Método y ruta | Módulo | Qué hace |
|---|---|---|
| `GET /api/staff` | `accesos` | 🆕 Directorio (F6) |
| `GET /api/staff/{id}` | `accesos` | 🆕 Una persona |
| `POST /api/staff` | `accesos` | 🆕 Registrar profesional (F7). `201` con la persona. |
| `PUT /api/staff/{id}` | `accesos` | 🆕 Ficha completa (F5). Responde la persona y `futureAppointments` si se desactivó un profesional con citas futuras (aviso que ya da el front). |
| `PUT /api/auth/me/identity` | Con sesión | 🆕 `{ firstName, lastName, phone }` (F9) |
| `GET /api/auth/me` | Con sesión | 🔧 + `firstName`, `lastName` y `phone` |
| `POST /api/users` | `accesos` | 🔧 + `firstName` y `lastName` (F7) |

**`StaffMemberDto` (una fila del directorio):**

```jsonc
{
  "id": "…", "firstName": "Carla", "lastName": "Ríos", "displayName": "Dra. Carla Ríos",
  "documentType": "cedula", "documentNumber": "…", "phone": "+593…",
  "branchIds": ["…"],
  "user": { "id": "…", "email": "…", "username": "crios", "role": "medico",
            "status": "active", "accessRoleIds": ["…"], "lastLoginAt": "…" },   // null sin cuenta
  "professional": { "id": "…", "name": "Dra. Carla Ríos", "registrationNumber": "…",
                    "professionalTypeId": "…", "specialtyIds": ["…"], "active": true }  // null si no es profesional
}
```

ADM-06 le agrega a `professional` los campos `status`, `effectiveStatus` y `currentAbsence`.

**`StaffMemberRequest` (`POST` y `PUT`):** `firstName`, `lastName`, `documentType`, `documentNumber`, `phone` y `branchIds`. Si es profesional, además `professional: { registrationNumber, professionalTypeId, specialtyIds, active }`.

**Errores:**
- `400`: cédula inválida, con el mismo mensaje del front; teléfono con formato inválido;
- `409`: documento repetido (`documentNumber`), especialidad incompatible o inactiva (`specialtyIds`), tipo inactivo (`professionalTypeId`), sede inactiva o inexistente (`branchIds`);
- `404`: la persona no existe.

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Common/EcuadorianCedula.cs          ← F3; Pacientes también puede usarlo después
back/src/ClinicApp.Api/Modules/Staff/
├── StaffEntities.cs              ← StaffMember, StaffBranchAssignment y su configuración
├── StaffDtos.cs
├── StaffController.cs            ← /api/staff
└── StaffRules.cs                 ← reglas F3, F4 y F8, compartidas con UsersController
back/src/ClinicApp.Api/Data/Migrations/…_FichaPersonal.cs
back/tests/ClinicApp.Api.Tests/Integration/StaffTests.cs
back/tests/ClinicApp.Api.Tests/Unit/EcuadorianCedulaTests.cs   ← los mismos casos de front/tests/unit/ecuadorian-cedula.test.mjs
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Auth/UsersController.cs`, `Auth/UserDtos.cs` | Crear o vincular la persona (F7) |
| `Auth/AuthController.cs`, `Auth/AuthDtos.cs` | `me` + identidad, y `PUT me/identity` |
| `Appointments/ProfessionalsController.cs` | `POST` crea la persona (F7) |
| `Data/AppDbContext.cs` | `DbSet` nuevos |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación |

## 6. Pruebas

- **Cédula (unitarias):** válidas, provincia 30 con tercer dígito 4 y 5, secuencias, largo, letras y dígito verificador malo.
- **Directorio:** cuenta con profesional en una sola fila; profesional sin cuenta; cuenta sin profesional; roles, sedes y especialidades incluidos.
- **`PUT /staff`:**
  - cambia todo en una transacción; si falla una regla, no cambia nada;
  - nombres → actualiza `users.name` y `professionals.name`;
  - cédula repetida → `409`;
  - cédula vieja inválida sin cambios → se acepta;
  - especialidad incompatible → `409`;
  - sede inactiva nueva → `409`, y la que ya estaba se conserva;
  - desactivar un profesional con citas futuras → `futureAppointments`.
- **`POST /staff`:** crea la persona y el profesional.
- **`POST /users`:** con `professionalId` se vincula a la persona existente; sin él, crea una persona nueva.
- **Mi perfil:** `PUT me/identity`; teléfono con formato inválido → `400`.
- **Migración:** una persona por cada cuenta o profesional, y las parejas vinculadas quedan en una sola.

## 7. Cambios en el front

- `unified-access-page.tsx`, en modo real: lee `GET /staff`, en vez de juntar `useUsers` y `useProfessionals` con `serverPersonSettings`. Los ids del directorio pasan a ser los de la persona.
- `server-profile-dialog.tsx`: una sola llamada, `POST` o `PUT /staff`, en vez de `saveProfessional`, `updateUser` y `catalogService.saveServerSettings`.
- `account-access-dialog.tsx`: manda `firstName` y `lastName` al crear la cuenta.
- `user-profile-page.tsx`: nombres y teléfono con `PUT /auth/me/identity`.
- `server-people.ts` y `server-person-settings.ts`: quedan sin uso en modo real.

## 8. Implementación

**Commit:** el mismo que agrega este plan, "ficha del personal (ADM-05)".

**Cambios respecto de lo aprobado:**
- **Juntar y separar personas (F1, F7):** el plan no decía qué pasa al cambiar el vínculo entre una cuenta y un profesional. `StaffPeople.ReconcileAsync` lo resuelve cada vez que cambia, desde `/users`, `/professionals` o los seeders:
  - **al vincular** dos que tenían cada uno su ficha, queda la de la cuenta, con lo que le faltaba (documento y teléfono) y las sedes de las dos;
  - **al desvincular**, la cuenta conserva su ficha y el profesional recibe una nueva con los mismos nombres. El documento no se copia, porque es único.
- **F8 ya estaba en ADM-04:** las especialidades y el tipo del profesional se guardan desde ADM-04. `PUT /staff` usa esas mismas reglas.
- **`PUT /staff` con `professional` para una persona sin profesional** lo crea y lo vincula con su cuenta.
- **Respuesta de `PUT /staff`:** `{ person, futureAppointments }`. **`branchIds`** es opcional: sin enviarlo, las sedes se conservan.
- **`StaffMemberDto`:** `user` y `professional` traen la forma completa de `GET /users` y `GET /professionals`, no un resumen. Así el front reutiliza sus tipos.
- **F4, sede inactiva:** todavía no existe `active` en las sedes (es ADM-07). Por ahora solo se valida que la sede exista (`409`).
- **Sede con personal (B4 de ADM-07, adelantado):** `PUT /institution/profile` responde `409` si se quita una sede con personas asignadas. Sin esto, la llave foránea `RESTRICT` daba `500`. El mensaje pide quitar primero la sede de la ficha, porque desactivar sedes llega con ADM-07.
- **Teléfono:** columna de 25 caracteres (`+` y hasta 20).
- **Cédula:** `Common/EcuadorianCedula.cs` con los mensajes del front. La validación de pacientes (`Patient.IsEcuadorianId`) no se tocó.
- **Front:** vacaciones, permisos y retiro siguen en el navegador hasta ADM-06. Los ids del directorio pasan a ser los de la ficha. "Editar perfil" busca la ficha si recibe solo un profesional o una cuenta (por ejemplo, desde Administración), para no registrar otra persona.

**Detalle vigente:** [`endpoints-api.md` § 8](./endpoints-api.md#8-professionals-y-rooms) ("Ficha del personal") y [`pruebas.md`](./pruebas.md).
