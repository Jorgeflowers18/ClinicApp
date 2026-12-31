# PL-05: la gestión de clínicas, el registro de acciones y quitar el seed

- **Estado:** 📝 Sin implementar. Decisiones P7, P9, P11 y P15 aprobadas el 2026-12-28.
- **Responsable:** Jorge Flores.
- **Depende de:** PL-01. Conviene hacerla después de PL-04, porque quitar el seed deja a PL-04 como la única forma de crear una clínica.

## Objetivo

Que la plataforma vea y administre las clínicas sin ver sus datos sensibles, que todo lo que haga quede registrado, y que desaparezcan las variables de seed de clínica.

## 1. Qué ve la plataforma de cada clínica

Solo estos datos, con consultas propias que nunca usan el `TenantContext` de una clínica:
- nombre, código, estado, zona horaria y fecha de alta;
- cantidad de sedes y de personal activo;
- su administrador (nombre y correo) y si ya eligió su contraseña;
- la solicitud de la que salió;
- desde cuándo está inactiva y por qué.

**Nunca:** pacientes, historias, citas, pagos, inventario ni mensajes.

| Endpoint (`[RequirePlatform]`) | Qué hace |
|---|---|
| `GET /api/platform/institutions` | Lista paginada, con búsqueda por nombre o código y filtro por estado |
| `GET /api/platform/institutions/{id}` | El resumen |
| `POST /api/platform/institutions/{id}/deactivate` | `{ reason }`, obligatorio |
| `POST /api/platform/institutions/{id}/reactivate` | |
| `POST /api/platform/institutions/{id}/admin-invitation` | Vuelve a enviar `clinica_aprobada` con un enlace nuevo, si el admin todavía no eligió su contraseña (`409` si ya la eligió) |

## 2. Desactivar y reactivar (P9)

**Datos:** `institutions` suma `deactivated_at` y `deactivation_reason`. `active` sigue siendo lo que mira el login.

**Al desactivar:**
- `active = false`, con la fecha y el motivo;
- **se cierran las sesiones de esa clínica:** se revocan los `refresh_tokens` con su `institution_id`;
- el personal que también está en otras clínicas sigue con esas sesiones;
- el token de acceso que ya tenga cada persona dura hasta 15 minutos, como cuando se desactiva una cuenta hoy;
- los avisos de citas pendientes en la cola de esa clínica se **descartan**, con el motivo "Clínica desactivada";
- **no se borra ningún dato** (C13).

**Al reactivar:** `active = true` y se limpian la fecha y el motivo. Todos vuelven a entrar como antes. Los avisos descartados no se recuperan.

## 3. El registro de acciones (P15)

**`platform_audit`:** `id`, `user_id`, `action`, `institution_id` null, `clinic_request_id` null, `target_user_id` null, `reason`, `details` (`jsonb`) y `created_at`. No se borra y ningún endpoint lo modifica.

**Las acciones que se registran:**

| De | Acciones |
|---|---|
| Las solicitudes (PL-04) | aprobar, rechazar, cerrar |
| Las clínicas | desactivar, reactivar, reenviar la invitación |
| Las cuentas de plataforma (PL-01 y PL-02) | invitar, activar, desactivar, restablecer el segundo factor |
| Los correos (PL-01) | editar, restaurar |
| Los textos legales (PL-03) | publicar |

Cada fase anterior deja preparada la llamada. Esta fase crea la tabla y la conecta.

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/audit` | Paginado, filtro por acción, por cuenta y por clínica |

## 4. Quitar el seed (P11)

| Qué | Dónde |
|---|---|
| `Seed:InstitutionName`, `Seed:InstitutionSlug` y `Seed:InstitutionTimeZone` | `InstitutionSeeder.cs`, `docker-compose.yml` y `.env.example` |
| `Seed:AdminEmail`, `Seed:AdminPassword` y `Seed:AdminName` | `UserSeeder.cs`, `docker-compose.yml` y `.env.example` |
| La copia única del WhatsApp del `.env` (MC-04 D7) | Se borra `ChannelSettingsImport.cs` y su llamada en `Program.cs` |
| `WHATSAPP_PROVIDER`, `WHATSAPP_PHONE_NUMBER_ID`, `WHATSAPP_BUSINESS_ACCOUNT_ID`, `WHATSAPP_ACCESS_TOKEN`, `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN` | `docker-compose.yml`, `.env.example` y `MessagingSettings.cs`, salvo lo que siga usando el webhook. Hay que revisar si la URL vieja del webhook, sin clave, todavía depende de `AppSecret` y `VerifyToken`; si depende, se quita esa URL también. |
| Se quedan | `WHATSAPP_API_VERSION` y el modo `log` de desarrollo (`Messaging:WhatsApp:Provider=log`, solo en `appsettings.Development.json`) |

**Lo que no se toca:** las cuentas, la "Clínica prueba", los profesionales y los consultorios que se crean **solo en desarrollo**. Cómo se reemplazan por un script del desarrollador se decide aparte (README § Fuera de este plan).

**Después de esta fase,** el WhatsApp de una clínica solo se configura desde la app, y la pantalla es el **plan 15 del front, requisito para salir a producción**.

## 5. Pruebas

- La lista y el resumen no traen ningún dato de pacientes, citas, pagos ni inventario. Se comprueba la forma exacta de la respuesta.
- **Al desactivar:**
  - nadie entra a esa clínica;
  - se cierran sus sesiones y las de otras clínicas siguen;
  - se descartan sus avisos pendientes;
  - no se borra nada.
- **Al reactivar,** todos vuelven a entrar.
- **Reenviar la invitación:** solo si el admin no eligió su contraseña, y el enlace anterior deja de valer.
- **El registro de acciones:**
  - cada acción de la tabla deja su fila;
  - no hay endpoint que lo cambie.
- **Sin las variables de seed,** una base nueva en producción no tiene clínicas ni cuentas, salvo la de `SEED_PLATFORM_EMAIL`.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** la gestión de clínicas y el registro. Se quitan las menciones a `Seed:Institution*`, `Seed:Admin*` y MC-04 D7.
- **`endpoints-api.md`:** los endpoints nuevos.
- **`pruebas.md`:** las pruebas nuevas.
- **Las guías de despliegue:** las variables que se quitan.
