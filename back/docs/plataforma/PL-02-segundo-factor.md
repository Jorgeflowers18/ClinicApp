# PL-02: el segundo factor de las cuentas de plataforma

- **Estado:** ✅ Hecha el 2027-01-02 (migración `SegundoFactor`). Lo vigente ya está en `estructura-base.md` (§ 5: `users`, `user_recovery_codes` y "El segundo factor"), `endpoints-api.md` § 4 y § 15, `pruebas.md` y las guías de despliegue; este archivo queda como registro hasta cerrar la carpeta. Decisión P8 aprobada el 2026-12-28.
- **Distinto de lo escrito abajo:**
  - **Sin librerías:** el TOTP (RFC 6238) y el Base32 están en `Modules/Platform/Totp.cs`, probados con los vectores del RFC. La del QR se elige en el front (plan 16).
  - **El pase se guarda en la cuenta** (`users.second_factor_pass_id` y `second_factor_failures`): solo vale el último, y las 5 equivocaciones se cuentan en la base, no en memoria.
  - **En desarrollo,** una cuenta que configuró el segundo factor lo usa igual aunque no sea obligatorio.
  - **Las equivocaciones con la sesión abierta** (códigos nuevos, cambiar de teléfono) no se cuentan: las frena el límite de intentos `Auth`.
  - **`platform_audit`** (restablecer el segundo factor de otra cuenta) se conecta en PL-05.
- **Responsable:** Jorge Flores.
- **Depende de:** PL-01.
- **Requisito para salir a producción.**

## Objetivo

Una cuenta de plataforma puede crear y desactivar clínicas, así que una contraseña robada no debe alcanzar para entrar. Se pide además un código de 6 dígitos de una app de autenticación (TOTP, RFC 6238), como Google Authenticator, Microsoft Authenticator o 1Password. Si se pierde el teléfono, sirven los códigos de respaldo.

**No usa correo, ni un inicio de sesión de Google ni ningún servicio externo.** La app del teléfono solo guarda el secreto que muestra el QR; el teléfono y el servidor calculan el mismo código cada 30 segundos con ese secreto y la hora, y el teléfono ni siquiera necesita internet. El QR se dibuja en el navegador con una librería local (nunca con un sitio web de QR, que vería el secreto). Las librerías, por ejemplo `Otp.NET` en el back y `qrcode` en el front, se eligen al implementarlo.

Solo para las cuentas de plataforma. El personal de las clínicas sigue igual.

## 1. Datos

**En `users`:**
- `totp_secret`: el secreto, cifrado con `SecretProtector` (Data Protection, el mismo de los secretos de MC-04). Nunca se devuelve.
- `totp_enabled_at`: `null` mientras no lo configuró.

**`user_recovery_codes`:** `id`, `user_id`, `code_hash` (SHA-256), `created_at` y `used_at`. Son 10 códigos por cuenta, de un solo uso. Al generar otros, los anteriores se borran.

## 2. El login con el segundo factor

1. **`POST /api/auth/login`** por la superficie `plataforma`, con la contraseña correcta:
   - **si ya configuró el segundo factor:** `200` `{ requiresSecondFactor: true, secondFactorToken }`. Es un pase de 5 minutos que solo sirve para el paso 2.
   - **si todavía no lo configuró:** `200` `{ requiresSecondFactorSetup: true, secondFactorToken }`.
2. **`POST /api/auth/login/second-factor`:** `{ secondFactorToken, code }` (6 dígitos) o `{ secondFactorToken, recoveryCode }`. Si vale, abre la sesión como un login normal. Si no, `401` "El código no es válido".
3. **La configuración la primera vez:**
   - `POST /api/auth/platform/totp/setup` `{ secondFactorToken }` → `{ otpauthUri, secret }`. El front muestra el código QR del `otpauthUri` y el secreto para escribirlo a mano. El emisor es `ClinicApp (VALO)` y la cuenta, el correo.
   - `POST /api/auth/platform/totp/confirm` `{ secondFactorToken, code }` → guarda `totp_enabled_at`, abre la sesión y devuelve los 10 códigos de respaldo **una sola vez**.

**Las reglas:**
- **Tolerancia:** el código de 30 segundos actual, el anterior y el siguiente, por el desfase del reloj del teléfono.
- **Un código no sirve dos veces:** se guarda el último paso de tiempo usado.
- **Límite de intentos:** el mismo `RateLimits.Auth` de hoy y, además, **5 códigos equivocados seguidos** anulan el pase, y hay que volver a poner la contraseña.
- **Cada código de respaldo usado** se marca. Al quedar 2 o menos, la plataforma lo avisa.

## 3. Con la sesión abierta

| Endpoint | Qué hace |
|---|---|
| `POST /api/auth/platform/recovery-codes` | `{ code }`, un código del autenticador. Genera 10 códigos nuevos y anula los anteriores. |
| `POST /api/auth/platform/totp/reset` | `{ code }`. Cambia de teléfono: borra el secreto, y en el próximo login se configura de nuevo. |

**Si una cuenta de plataforma pierde el teléfono y los códigos:**
- otra cuenta de plataforma activa puede restablecer su segundo factor con `POST /api/platform/admins/{userId}/reset-second-factor`, que queda en el registro de acciones de PL-05;
- si es la única cuenta, se restablece desde el servidor con `platform-admin reset-second-factor --email …` (PL-01 § 4.1).

## 4. En desarrollo

La cuenta `plataforma@clinica.com` no exige segundo factor (`Platform:RequireSecondFactor=false` solo en `appsettings.Development.json`). En producción es siempre `true` y no se puede apagar desde el `.env`.

## 5. Pruebas

- El login de plataforma sin código no abre sesión.
- Pasa con un código válido, con el anterior y con el siguiente.
- No pasa con uno vencido ni con uno ya usado.
- Los códigos de respaldo:
  - cada uno sirve una vez;
  - generar otros anula los anteriores.
- 5 códigos equivocados anulan el pase.
- El pase vence a los 5 minutos y solo sirve para su cuenta.
- La configuración la primera vez:
  - el QR no se puede pedir sin el pase;
  - la confirmación exige un código válido.
- El secreto se guarda cifrado y ningún endpoint lo devuelve después de la configuración.
- El restablecimiento por otra cuenta queda registrado.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** el segundo factor.
- **`endpoints-api.md`:** los endpoints nuevos de `auth`.
- **`proceso-despliegue-back.md`:** `platform-admin reset-second-factor`, junto a los demás comandos de PL-01.
- **`pruebas.md`:** las pruebas nuevas.
