# Plan 13: elegir y cambiar de clínica (multi-clínica)

- **Módulo:** `auth`, más el encabezado y el menú del usuario
- **Estado:** 📝 propuesta, pendiente de aprobación (2026-12-01). **No se implementa hasta que lo indiques.**
- **Responsable:** Jorge Flores
- **Depende de:** [MC-01](../../../back/docs/multiclinica/MC-01-clinicas-y-aislamiento.md) en el back. Se implementa y se commitea **junto con MC-01**: sin este plan, quien trabaja en dos clínicas no puede entrar.

## 1. Objetivo y alcance

Con MC-01, una persona puede trabajar en varias clínicas, con un rol distinto en cada una. Este plan agrega al frontend:
1. **La pantalla "¿A qué clínica quieres entrar?"**, después del login, cuando la persona tiene más de una clínica.
2. **"Cambiar de clínica"** en el menú del usuario, sin volver a escribir la contraseña.
3. **El aviso entre pestañas:** si cambia de clínica en una pestaña, las otras recargan, para que nadie registre algo en la clínica equivocada.
4. **La clínica actual siempre a la vista.**

Con una sola clínica, **nada cambia**: el login entra directo y no aparece "Cambiar de clínica".

**Fuera de este plan** (se planifican con su fase del back):
- los selectores de sede (MC-02);
- el alcance en la ficha, "Mis pacientes" y la agenda de solo lectura del médico (MC-03);
- la configuración de la mensajería por clínica (MC-04).

## 2. Diferencias de contrato (MC-01 § 6)

| Endpoint | Hoy | Con MC-01 |
|---|---|---|
| `POST /auth/login` | Siempre `{ accessToken, expiresIn, user }` | Lo mismo con una clínica. Con varias: `{ requiresInstitution: true, selectionToken, institutions }`, sin cookie. Sin ninguna activa: `403`. |
| `POST /auth/select-institution` | No existe | `{ institutionId, selectionToken? }` → `{ accessToken, expiresIn, user }`. `401` si el pase venció; `403` si ya no trabaja ahí. |
| `user` (sesión y `/auth/me`) | Sin clínica | **Nuevos:** `institution: { id, name, logoText, logoImage }` e `institutions: InstitutionChoice[]` |
| `GET /institution/public` | Siempre la clínica | `null` si hay varias clínicas activas: el login muestra solo la marca VALO |
| `POST /auth/access-requests` | Sin clínica | `institutionCode` (MC-01 D4, pendiente de la pregunta P7) |

`InstitutionChoice`: `{ id, name, logoText, logoImage, role, lastSelected }`.

Los tipos salen de `npm run api:types` (`src/shared/api/schema.d.ts`) con la API de MC-01 corriendo.

## 3. Cambios en el frontend

### 3.1 Tipos y contrato (`modules/auth`)

| Archivo | Cambio |
|---|---|
| `types/auth.types.ts` | `InstitutionChoice`; `AuthUser.institution` y `AuthUser.institutions`; `LoginResult` = `{ kind: "session", session }` \| `{ kind: "choose", selectionToken, institutions }` |
| `api/auth.contract.ts` | `login()` devuelve `LoginResult`; nuevo `selectInstitution(institutionId, selectionToken?)` |
| `api/auth.http.ts` | Distingue las dos respuestas del login; mapea `institution` e `institutions` |
| `api/auth.queries.ts` | `useLogin` entrega el `LoginResult`; nuevo `useSelectInstitution` |
| `modules/institution/api/institution.http.ts` | `getPublic()` acepta `null` y devuelve un nombre vacío: `AuthLayout` ya no muestra la clínica cuando el nombre está vacío, así que no cambia |

### 3.2 Pantalla "¿A qué clínica quieres entrar?"

- **Ruta pública** `/elegir-clinica`, dentro de `AuthLayout`, como el login. Archivo nuevo: `modules/auth/pages/select-institution-page.tsx`.
- **Cómo llega:**
  - el login, con `kind: "choose"`, navega a `/elegir-clinica` con el pase y la lista en el `state` del router, y conserva `state.from` para volver a la pantalla que se pedía;
  - **el pase vive solo en memoria**, nunca en `localStorage` ni `sessionStorage`, como el token;
  - si se abre `/elegir-clinica` sin pase (recarga o enlace directo), vuelve al login.
- **Qué muestra:**
  - una tarjeta por clínica, con el logo (o `logoText`), el nombre y el rol en esa clínica (`roleLabels`);
  - la última que usó, primero y marcada "Última usada";
  - un botón "Usar otra cuenta", que vuelve al login.
- **Al elegir:** `selectInstitution(id, selectionToken)`, luego `setSession` y navega a `state.from` o a `/`.
- **Errores:**
  - `401`: vuelve al login con "El tiempo para elegir venció. Inicia sesión de nuevo." (el pase dura 5 minutos);
  - `403`: "Ya no tienes acceso a esa clínica", y la tarjeta se deshabilita.
- **Accesibilidad:** la lista es un grupo de botones con nombre accesible ("Entrar a Clínica Sonrisa, Administrador") y el foco va al título al abrir, como en las demás pantallas de `AuthLayout`.

### 3.3 "Cambiar de clínica" en el menú del usuario

- **`app/layout/header-user-menu.tsx`:**
  - la opción "Cambiar de clínica" (icono `ArrowLeftRight`) aparece solo si `user.institutions.length > 1`;
  - el resumen del menú muestra la clínica actual debajo del rol.
- **Diálogo nuevo** `modules/auth/components/switch-institution-dialog.tsx`:
  - la misma lista de tarjetas, sin la clínica actual;
  - el aviso: "Guarda lo que estés editando: al cambiar de clínica se cierran los formularios abiertos."
- **Al confirmar:**
  - `selectInstitution(id)`, sin pase: usa la cookie de la sesión actual;
  - `setSession`, `queryClient.clear()` y navegar a `/`, porque los permisos pueden ser otros;
  - avisar a las demás pestañas (§ 3.4).
- **La tarjeta de la lista** se comparte entre la pantalla y el diálogo: `modules/auth/components/institution-choice-list.tsx` (nuevo).

### 3.4 Aviso entre pestañas

La cookie de la sesión es una sola por navegador: si una pestaña cambia de clínica, las otras quedan con un token de la clínica anterior y, al renovarlo, recibirían la nueva **sin darse cuenta**.

- **`modules/auth/lib/session.ts`:**
  - **al cambiar de clínica:** la pestaña publica `{ type: "institution-changed", institutionId }` en un `BroadcastChannel("clinicapp-session")`;
  - **las demás pestañas**, al recibirlo, si su clínica es otra, muestran un diálogo bloqueante ("Cambiaste a Clínica Sonrisa en otra pestaña. Esta pestaña se va a recargar.") y recargan;
  - **red de seguridad**, sin `BroadcastChannel` o si el mensaje se pierde: en `renewSession`, si la clínica de la sesión renovada es distinta de la que había, se hace lo mismo antes de reintentar la petición. Así nunca se reintenta un guardado en otra clínica.
- **Función pura** `institutionChanged(previous, next)` en `modules/auth/lib/institution-switch.ts` (nuevo), con su prueba unitaria.

### 3.5 La clínica a la vista

- **La barra lateral** ya muestra el nombre y el logo de la clínica (`InstitutionSidebarBrand`, con el perfil institucional). Después de cambiar de clínica, se actualiza solo, porque `queryClient.clear()` vuelve a pedir el perfil.
- **El encabezado,** solo con más de una clínica, muestra un indicador compacto con el nombre de la clínica actual al lado del menú del usuario. En pantallas angostas, solo el logo o las iniciales.

### 3.6 Solicitar acceso

- **`modules/auth/pages/request-access-page.tsx`** suma el campo "Código de la clínica" (`institutionCode`), con la ayuda "Te lo da el administrador de tu clínica."
- Es opcional mientras haya una sola clínica (MC-01 D4).
- **Pendiente de la pregunta P7** de MC-00: si se decide otra cosa, este punto cambia.

### 3.7 Rutas

`app/routes.tsx`: `/elegir-clinica` junto a `/login`, fuera de `ProtectedRoute`.

### 3.8 Lo que no cambia

- **Las guardas y el menú:** siguen leyendo `user.role` y `user.modules`, que ahora son los de la clínica actual.
- **El modo de demostración** (`modules/saas`, `OrganizationSelector`): no se toca.

## 4. Cambios necesarios en el back

Ninguno fuera de MC-01.

## 5. Verificación

- **`tsc`, lint y unitarias:** `tests/unit/institution-switch.test.mjs` (nueva).
- **E2E:** la base E2E se crea con las semillas de desarrollo, y con MC-01 `medico@clinica.com` trabaja en dos clínicas.
  - **`tests/helpers/api.ts` → `login()`:** si aparece "¿A qué clínica quieres entrar?", elige "ClinicApp Odontología". Así las pruebas que ya existen no cambian.
  - **`tests/multiclinic.spec.ts` (nueva), con `medico@clinica.com`:**
    - el login lleva a la pantalla de elección, con las dos clínicas y su rol en cada una;
    - entrar a "Clínica prueba" da el menú de administrador, y no ve los pacientes de la otra clínica;
    - "Cambiar de clínica" lleva a la otra clínica, con su rol;
    - con dos pestañas, cambiar en una recarga la otra con el aviso;
    - abrir `/elegir-clinica` sin pase vuelve al login.
  - **Con `admin@clinica.com`** (una sola clínica): entra directo y no ve "Cambiar de clínica".
- **A mano:**
  - en pantallas angostas (360 px), la lista de clínicas y el indicador del encabezado;
  - los dos temas;
  - la navegación con el teclado.

## 6. Criterio de terminado

- Con una clínica, el login y el menú se ven y funcionan como antes.
- Con varias, se elige al entrar, se cambia desde el menú y las otras pestañas recargan.
- `tsc`, lint, unitarias y E2E pasan (salvo las fallas que ya se conocían).
- `documentacion/arquitectura-frontend.md` registra el cambio; el plan se borra y el README de esta carpeta se actualiza.
