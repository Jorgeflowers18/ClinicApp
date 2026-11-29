# ADM-01 — Cuentas: nombre de usuario, inicio de sesión y estados de cuenta

- **Responsable:** Jorge Flores
- **Orden:** 1 de [`ADM-00-indice.md`](./ADM-00-indice.md).
- **Estado:** ✅ aprobado e implementado el 2026-11-28 (back y front). Commits `f94f423` y `d85a1f0`. Ver § 9.
- **Depende de:** nada.
- **Sección del front:** Login (`login-page.tsx`), Recuperar contraseña, Mi perfil (`user-profile-page.tsx`) y el diálogo Gestionar acceso (`saas/components/account-access-dialog.tsx`).

## 1. Qué se resuelve

| Hoy, en el frontend | Problema |
|---|---|
| El nombre de usuario se guarda en el navegador: `identityService.save` y `serverStaffSettings[...].username`. | No existe en la base. |
| El login traduce usuario → correo con `identityService.emailForAlias`, leyendo el navegador (`auth.queries.ts`). | En otro equipo, entrar con el usuario falla sin llegar a la API. |
| La recuperación de contraseña hace lo mismo. | Con el usuario, en otro equipo, no se envía nada. |
| Estados `pending` y `blocked`, y el método de activación, guardados en el navegador (`serverAccountState`). | La API solo conoce `active` (sí o no). |
| `assertUsernameAvailable` comprueba los duplicados contra el navegador. | Dos navegadores pueden repetir el mismo usuario. |

## 2. Decisiones

| # | Decisión | Propuesta |
|---|---|---|
| C1 | Nombre de usuario | Columna `users.username`, **opcional** (las cuentas actuales no tienen) y **única sin distinguir mayúsculas**: se guarda en minúsculas. Reglas iguales a `usernameSchema` del front: 3 a 30 caracteres, empieza con letra, solo letras, números, `.`, `_` y `-`. Palabras reservadas: `root`, `system`, `support`, `api`, `null`, `undefined`, `clinicapp`. No puede contener `@`, así nunca se confunde con un correo. |
| C2 | Iniciar sesión con usuario o correo | `LoginRequest` recibe **`identifier`**. Si tiene `@` se busca por correo; si no, por usuario. Mientras se adapta el front se sigue aceptando `email` (uno de los dos es obligatorio). El error es el mismo en los dos casos ("Correo, usuario o contraseña incorrectos"), para no revelar qué usuarios existen. El límite de intentos no cambia. |
| C3 | Recuperar contraseña | La misma regla: `identifier` o `email`. La respuesta sigue siendo siempre la misma, exista o no la cuenta. |
| C4 | Estado de la cuenta | `users.status` reemplaza a `active`, con los valores `active`, `inactive` y `blocked`. **`pending` no se guarda: se calcula** cuando la persona todavía no eligió su contraseña (columna nueva `password_set_at`, que es `null` hasta usar el enlace). `UserDto` sigue trayendo `active` (`status == active`) para no romper el front actual. |
| C5 | Inactiva y bloqueada | Ninguna de las dos puede iniciar sesión ni renovar la sesión, y al cambiar a cualquiera de ellas se cierran sus sesiones. Solo cambia el mensaje: *"Tu cuenta está bloqueada. Comunícate con el administrador de la clínica."* o el actual de cuenta desactivada. Bloquear es temporal (seguridad); desactivar es que la persona ya no trabaja allí. |
| C6 | Método de activación (`invitation` / `temporary` / `active`) | **No se guarda.** La API solo tiene el enlace de un solo uso (decisión ya aprobada en el plan 12). En modo real, el front oculta "Credencial temporal" y "Cuenta activa". |
| C7 | Acciones de contraseña | Las tres del diálogo usan `POST /users/{id}/password-link`. "Reenviar invitación" y "Solicitar cambio de contraseña" generan el enlace. "Restablecer acceso" lo genera **y cierra las sesiones** (`revokeSessions: true`). No hace falta un campo "debe cambiar la contraseña". |
| C8 | Quién cambia el nombre de usuario | El admin, en Gestionar acceso. La propia persona, en Mi perfil (`PUT /auth/me/username`). |
| C9 | Quién cambia el correo | **Solo el admin.** Es el dato de inicio de sesión y el canal de recuperación. En Mi perfil, el correo pasa a ser de solo lectura. |

## 3. Modelo de datos

**Tabla `users`, columnas nuevas:**

| Columna | Tipo | Regla |
|---|---|---|
| `username` | `varchar(30)` null | Índice único parcial: `WHERE username IS NOT NULL`. Siempre en minúsculas. |
| `status` | `varchar(10)` not null, default `'active'` | Check: `IN ('active','inactive','blocked')` |
| `password_set_at` | `timestamptz` null | La llena `password-reset` al usar el enlace. |

**Columna `active`:** pasa a ser **generada** desde `status` (`GENERATED ALWAYS AS (status = 'active') STORED`, con `HasComputedColumnSql` en EF). Las consultas actuales que filtran por `Active` siguen funcionando sin cambios, y solo se escribe `status`.

**Migración `CuentasUsuarioEstado`:**
- `status` se llena desde `active`: `true` → `active`, `false` → `inactive`.
- `password_set_at = created_at` para todas las cuentas existentes, porque se asume que ya tienen su contraseña. Las sembradas también.

## 4. Endpoints

| Método y ruta | Quién | Cambio |
|---|---|---|
| `POST /api/auth/login` | Público | 🔧 `identifier` (C2). Responde `403` con el mensaje de bloqueada o inactiva (C5). |
| `POST /api/auth/password-recovery` | Público | 🔧 `identifier` (C3). |
| `POST /api/auth/password-reset` | Público | 🔧 Además llena `password_set_at`. |
| `GET /api/auth/me` | Con sesión | 🔧 `AuthUserDto` + `username`. |
| `PUT /api/auth/me/username` | Con sesión | 🆕 `{ username }` → `AuthUserDto`. `409` si el usuario ya existe. |
| `GET /api/users/username-availability?username=…&excludeUserId=…` | Con sesión | 🆕 `{ available, message }`. Valida el formato (C1) y que no esté ocupado. |
| `GET /api/users` | admin | 🔧 `UserDto` + `username`, `status` (`active`, `inactive`, `blocked` o `pending`) y `passwordSetAt`. |
| `POST /api/users` | admin | 🔧 + `username` (opcional). |
| `PUT /api/users/{id}` | admin | 🔧 + `username` y `status`. Si no llega `status`, se usa `active` como hoy, para compatibilidad. |
| `POST /api/users/{id}/password-link` | admin | 🔧 Body opcional `{ revokeSessions }` (C7). Con `blocked` o `inactive`: `409`, como hoy. |

**Reglas que siguen:** no puedes bloquearte ni desactivarte, y siempre queda al menos un admin activo (`UsersController`). Ahora `blocked` cuenta igual que `inactive`.

## 5. Archivos

### Nuevos

```text
back/src/ClinicApp.Api/Modules/Auth/Usernames.cs   ← normalizar, validar (C1) y reservados
back/src/ClinicApp.Api/Data/Migrations/…_CuentasUsuarioEstado.cs
back/tests/ClinicApp.Api.Tests/Integration/AccountIdentityTests.cs
back/tests/ClinicApp.Api.Tests/Unit/UsernamesTests.cs
```

### Modificados

| Archivo | Cambio |
|---|---|
| `Auth/AuthEntities.cs` | `User.Username`, `Status`, `PasswordSetAt`; `AccountStatuses` (constantes) |
| `Auth/AuthConfiguration.cs` | Índice único y check de `status` |
| `Auth/AuthDtos.cs` | `LoginRequest.Identifier`, `PasswordRecoveryRequest.Identifier`, `AuthUserDto.Username`, `UsernameRequest` |
| `Auth/UserDtos.cs` | `UserDto` + `Username`, `Status`, `PasswordSetAt`; requests + `Username` y `Status`; `PasswordLinkRequest` |
| `Auth/AuthController.cs` | Login y recuperación con identificador, mensajes de C5, `me/username` |
| `Auth/UsersController.cs` | Usuario único, estado, disponibilidad y `revokeSessions` |
| `Auth/AccountTokens.cs` | `password_set_at` al restablecer |
| `Auth/UserSeeder.cs` | Nombre de usuario para las cuentas sembradas de desarrollo, para poder probar el login con usuario |
| `docs/endpoints-api.md`, `docs/pruebas.md`, `ClinicApp.Api.http` | Documentación |

## 6. Pruebas

- **Login:**
  - con correo, con usuario y con usuario en mayúsculas;
  - usuario inexistente o contraseña mala: mismo mensaje en los dos casos;
  - `email` sigue funcionando (compatibilidad);
  - cuenta bloqueada e inactiva → `403` con su mensaje.
- **Recuperación:** con usuario genera el enlace; con un usuario que no existe responde igual y no genera nada.
- **Crear y editar:**
  - usuario duplicado sin distinguir mayúsculas → `409`;
  - formato inválido o reservado → `400`;
  - quitar el usuario (null).
- **Disponibilidad:** libre; ocupado; ocupado por el mismo `excludeUserId` (libre); formato inválido.
- **Estados:**
  - `pending` mientras no se usa el enlace y `active` después;
  - bloquear cierra las sesiones;
  - no puedes bloquearte;
  - el último admin no se puede bloquear;
  - enlace para una cuenta bloqueada → `409`.
- **`revokeSessions`:** el refresh anterior deja de valer.
- **Mi perfil:** cambiar mi usuario; usuario ocupado → `409`.
- **Migración:** las cuentas existentes quedan `active` (o `inactive`) y con `password_set_at`.

## 7. Cambios en el front

- `auth.queries.ts`:
  - `useLogin` y `usePasswordRecovery` mandan `identifier` y dejan de usar `identityService.emailForAlias`;
  - `useAccessRequest` no cambia aquí (ver ADM-02).
- `account-access-dialog.tsx`, en modo real:
  - manda `username` y `status` a `POST` o `PUT /users`;
  - deja de guardar `username`, `state` y `activation` con `catalogService.saveServerSettings`;
  - oculta las opciones de activación que no sean invitación (C6);
  - "Restablecer acceso" manda `revokeSessions: true`.
- `UsernameField` y `assertUsernameAvailable`: en modo real usan `GET /users/username-availability`.
- `user-profile-page.tsx`: el usuario se guarda con `PUT /auth/me/username`; el correo queda de solo lectura (C9).
- `server-person-settings.ts`: `serverAccountState` usa `status` de la API.

## 8. Fuera de alcance

- Enviar el enlace por correo: depende del proveedor de correo (análisis del 2026-11-28).
- Nombres, apellidos y teléfono en Mi perfil: van en ADM-05.

## 9. Implementación

**Commits:**
- `f94f423` — back, front, pruebas y documentación.
- `d85a1f0` — garantía de usuario único (ver abajo).

**Cambios respecto de lo aprobado:**
- **Editar sin enviar el usuario lo conserva; `""` lo quita** (en el plan, `null` lo quitaba). Editar perfil llama a `PUT /users` sin el usuario, y lo habría borrado.
- **Usuario único también con concurrencia:** dos guardados simultáneos del mismo usuario (o correo, o profesional) responden `409` en su campo, no `500`. La restricción `ck_users_username_lowercase` (migración `UsuarioEnMinusculas`) impide que `CRios` y `crios` convivan aunque se escriba en la tabla sin la API.
- **Cuentas sembradas de desarrollo:** usuarios `admin`, `recepcion` y `medico`, solo si se crean con la base vacía.
- **Pruebas:** `ApiFactory` sube `RateLimits:AuthPerMinute` a 1000, porque la suite inicia sesión más de 20 veces por minuto.
- **E2E:** `auth.spec.ts` agrega el login con usuario, y se corrigió un texto desactualizado de "Recuperar contraseña" (venía de `ad2b313`).

**Detalle vigente:** [`endpoints-api.md` § 4](./endpoints-api.md#4-auth) y [`pruebas.md`](./pruebas.md).
