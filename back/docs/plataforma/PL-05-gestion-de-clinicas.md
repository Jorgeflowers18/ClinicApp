# PL-05: crear y gestionar clínicas, el registro de acciones y quitar el seed

- **Estado:** 📝 Sin implementar. Decisiones P7, P9, P11 y P15 aprobadas el 2026-12-28; P1, P2 y P18 (crear clínicas desde la plataforma, sin correo) el 2027-01-02.
- **Responsable:** Jorge Flores.
- **Depende de:** PL-01. Crear clínicas (§ 1) también necesita PL-03, porque una clínica no se crea sin los textos legales publicados.
- **Después de esta fase,** la única forma de crear una clínica en producción es desde la plataforma.

## Objetivo

Que VALO cree las clínicas desde la plataforma y les entregue el enlace de activación, que vea y administre las clínicas sin ver sus datos sensibles, que todo lo que haga quede registrado, y que desaparezcan las variables de seed de clínica.

## 1. Crear una clínica (P1, P2, P18)

**`POST /api/platform/institutions`** (`[RequirePlatform]`):

```json
{
  "name": "Clínica Dental Sonrisa",
  "slug": "sonrisa",
  "timeZone": "America/Guayaquil",
  "ruc": "",
  "phone": "",
  "admin": { "firstName": "Ana", "lastName": "Pérez", "email": "ana@ejemplo.com" }
}
```

**Las validaciones:**
- `name`: obligatorio, hasta 120 caracteres.
- `slug`: obligatorio, de 3 a 40 caracteres, minúsculas, números y guiones, sin guion al principio ni al final. Si está en uso o es reservado (P4), `409` en `slug`: "Ese código ya está en uso o no se puede usar".
- `timeZone`: `America/Guayaquil` (por defecto) o `America/Galapagos`.
- `ruc`: opcional, 13 dígitos. `phone`: opcional, hasta 30 caracteres.
- `admin`: nombres, apellidos y correo obligatorios. Si el correo es de una cuenta de plataforma, `409` en `admin.email` (PL-01 § 5).
- Sin los dos textos legales publicados (PL-03), `409`: "Publica los términos de uso y la política de privacidad antes de crear una clínica".

**En una sola transacción:**
1. `InstitutionProvisioning.CreateAsync`: la clínica, su sede principal, sus 4 roles de sistema, sus plantillas y el modo de correo de la plataforma. Guarda el RUC y el teléfono en el perfil.
2. **El admin:**
   - **si el correo no tiene cuenta:** se crea sin contraseña (`PasswordSetAt = null`), con su ficha de admin en la clínica nueva, y se genera el enlace de activación con `AccountTokens.CreatePasswordLinkAsync` (72 horas, `FrontendBaseUrl`);
   - **si ya tiene cuenta** (trabaja en otra clínica): solo se le agrega la ficha de admin. No hay enlace: entra con su contraseña de siempre.
3. La fila en `platform_audit` (`crear_clinica`).

Si algo falla, no queda nada a medias.

**`201`:** `{ institution, admin: { id, name, email, existingAccount }, activationLink: { url, expiresAt } | null }`. La plataforma muestra el enlace para copiarlo, con el aviso de que no se vuelve a mostrar y de que vale 72 horas.

## 2. Qué ve la plataforma de cada clínica

Solo estos datos, con consultas propias que nunca usan el `TenantContext` de una clínica:
- nombre, código, estado, zona horaria y fecha de alta;
- cantidad de sedes y de personal activo;
- su administrador (nombre y correo) y si ya eligió su contraseña;
- quién de VALO la creó y cuándo;
- desde cuándo está inactiva y por qué.

**Nunca:** pacientes, historias, citas, pagos, inventario ni mensajes.

| Endpoint (`[RequirePlatform]`) | Qué hace |
|---|---|
| `GET /api/platform/institutions` | Lista paginada, con búsqueda por nombre o código y filtro por estado |
| `GET /api/platform/institutions/{id}` | El resumen |
| `POST /api/platform/institutions/{id}/deactivate` | `{ reason }`, obligatorio |
| `POST /api/platform/institutions/{id}/reactivate` | |
| `POST /api/platform/institutions/{id}/admin-link` | Un enlace nuevo para el admin de la clínica: de activación si todavía no eligió su contraseña, o de restablecimiento si la olvidó. Anula los anteriores; el de restablecimiento además cierra sus sesiones. Devuelve `{ url, expiresAt, kind: "activacion" \| "restablecimiento" }`. |
| `PATCH /api/platform/institutions/{id}` | Corregir el nombre, el código o la zona horaria si se escribieron mal. El código nuevo pasa por las mismas reglas (`409`). Si el código cambia, el personal lo tiene que usar en "Solicitar acceso"; las sesiones no se cierran. |

**Si la clínica tiene más de un admin,** el resumen los lista a todos y cada uno tiene su botón de enlace (`{ userId }` en el body de `admin-link`; sin él, el primero que se creó).

## 3. Desactivar y reactivar (P9)

**Datos:** `institutions` suma `deactivated_at` y `deactivation_reason`. `active` sigue siendo lo que mira el login.

**Al desactivar:**
- `active = false`, con la fecha y el motivo;
- **se cierran las sesiones de esa clínica:** se revocan los `refresh_tokens` con su `institution_id`;
- el personal que también está en otras clínicas sigue con esas sesiones;
- el token de acceso que ya tenga cada persona dura hasta 15 minutos, como cuando se desactiva una cuenta hoy;
- los avisos de citas pendientes en la cola de esa clínica se **descartan**, con el motivo "Clínica desactivada";
- **no se borra ningún dato** (C13).

**Al reactivar:** `active = true` y se limpian la fecha y el motivo. Todos vuelven a entrar como antes. Los avisos descartados no se recuperan.

## 4. El registro de acciones (P15)

**`platform_audit`:** `id`, `user_id` null (`null` para el comando del servidor), `action`, `institution_id` null, `target_user_id` null, `reason`, `details` (`jsonb`) y `created_at`. **Nunca guarda un enlace ni un token.** No se borra y ningún endpoint lo modifica.

**Las acciones que se registran:**

| De | Acciones |
|---|---|
| Las clínicas | crear, corregir, desactivar, reactivar, generar el enlace del admin |
| Las cuentas de plataforma (PL-01 y PL-02) | invitar, generar su enlace, activar, desactivar, restablecer el segundo factor |
| El comando del servidor (PL-01 § 4.1) | `comando_servidor`, con el subcomando y el correo en `details` |
| Los textos legales (PL-03) | publicar |
| ⏸ Al retomar PL-04 y P12 | aprobar, rechazar y cerrar solicitudes; editar y restaurar correos |

Cada fase anterior deja preparada la llamada. Esta fase crea la tabla y la conecta.

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/audit` | Paginado, filtro por acción, por cuenta y por clínica |

## 5. Quitar el seed (P11)

| Qué | Dónde |
|---|---|
| `Seed:InstitutionName`, `Seed:InstitutionSlug` y `Seed:InstitutionTimeZone` | `InstitutionSeeder.cs`, `docker-compose.yml` y `.env.example` |
| `Seed:AdminEmail`, `Seed:AdminPassword` y `Seed:AdminName` | `UserSeeder.cs`, `docker-compose.yml` y `.env.example` |
| La copia única del WhatsApp del `.env` (MC-04 D7) | Se borra `ChannelSettingsImport.cs` y su llamada en `Program.cs` |
| `WHATSAPP_PROVIDER`, `WHATSAPP_PHONE_NUMBER_ID`, `WHATSAPP_BUSINESS_ACCOUNT_ID`, `WHATSAPP_ACCESS_TOKEN`, `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN` | `docker-compose.yml`, `.env.example` y `MessagingSettings.cs`, salvo lo que siga usando el webhook. Hay que revisar si la URL vieja del webhook, sin clave, todavía depende de `AppSecret` y `VerifyToken`; si depende, se quita esa URL también. |
| Se quedan | `WHATSAPP_API_VERSION` y el modo `log` de desarrollo (`Messaging:WhatsApp:Provider=log`, solo en `appsettings.Development.json`) |

**Lo que no se toca:** las cuentas, la "Clínica prueba", los profesionales y los consultorios que se crean **solo en desarrollo**. Cómo se reemplazan por un script del desarrollador se decide aparte (README § Fuera de este plan).

**Después de esta fase,** el WhatsApp de una clínica solo se configura desde la app, y la pantalla es el **plan 15 del front, requisito para salir a producción**.

## 6. Pruebas

- **Crear una clínica:**
  - queda completa (sede, roles, plantillas) y el admin con su ficha;
  - el enlace sirve una vez y el admin entra a su clínica vacía;
  - con un admin que ya tiene cuenta, no hay enlace y entra con su contraseña;
  - `409` con un código en uso o reservado, con el correo de una cuenta de plataforma y sin textos legales;
  - si falla a la mitad, no queda ni la clínica ni la cuenta.
- **El enlace del admin:** de activación o de restablecimiento según el caso; anula el anterior.
- **Corregir una clínica:** el código nuevo pasa por las mismas reglas.

- La lista y el resumen no traen ningún dato de pacientes, citas, pagos ni inventario. Se comprueba la forma exacta de la respuesta.
- **Al desactivar:**
  - nadie entra a esa clínica;
  - se cierran sus sesiones y las de otras clínicas siguen;
  - se descartan sus avisos pendientes;
  - no se borra nada.
- **Al reactivar,** todos vuelven a entrar.
- **El registro de acciones:**
  - cada acción de la tabla deja su fila;
  - no hay endpoint que lo cambie.
- **Sin las variables de seed,** una base nueva en producción no tiene clínicas ni cuentas. La primera cuenta sale del comando del servidor (PL-01 § 4.1).
- **El registro nunca guarda** un enlace ni un token.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** crear y gestionar clínicas, y el registro. Se quitan las menciones a `Seed:Institution*`, `Seed:Admin*` y MC-04 D7.
- **`endpoints-api.md`:** los endpoints nuevos.
- **`pruebas.md`:** las pruebas nuevas.
- **Las guías de despliegue:** las variables que se quitan.
