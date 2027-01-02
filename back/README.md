# ClinicApp — API (.NET)

API REST en .NET 10 del sistema de gestión clínica, con PostgreSQL en Docker. Proyecto en construcción: la guía paso a paso de cómo se armó está en [`tutorial/fase-0.md`](./tutorial/fase-0.md).

**Para levantarla en desarrollo** (desde esta carpeta):

```bash
cp .env.example .env                 # solo la primera vez
docker compose up -d                 # base de datos PostgreSQL en el puerto 5433
dotnet tool restore                  # instala dotnet-ef (solo la primera vez)
dotnet ef database update --project src/ClinicApp.Api   # crea o actualiza las tablas
dotnet run --project src/ClinicApp.Api --launch-profile http   # API en http://localhost:5000
```

**Volver a crear la base local** (necesario una vez después de PL-00, que reemplazó las 32 migraciones por `Inicial`; los datos de desarrollo son ficticios):

```bash
docker exec clinicapp-db psql -U clinicapp -d postgres -c "DROP DATABASE clinicapp WITH (FORCE);" -c "CREATE DATABASE clinicapp;"
dotnet ef database update --project src/ClinicApp.Api
```

Si `dotnet ef database update` falla con `relation "…" already exists`, la base todavía tiene las migraciones viejas: vuelve a crearla con los dos comandos de arriba.

En desarrollo `docker compose up -d` levanta solo la base. Los servicios `migrate` y `api` tienen el perfil `api`: son para el servidor.

Una base recién migrada no tiene ninguna clínica (PL-00). Al arrancar en desarrollo, la API crea "ClinicApp Odontología" (`demo`) y "Clínica prueba" (`prueba`) y, con la tabla `users` vacía, las cuentas de prueba del modo mock del frontend: `admin@clinica.com` / `admin123`, `recepcion@clinica.com` / `recepcion123`, `medico@clinica.com` / `medico123`, `bodega@clinica.com` / `bodega123` y `admin2@clinica.com` / `admin123`, con 3 profesionales y 3 consultorios. Para probar los endpoints: http://localhost:5000/scalar (inicia sesión con `POST /api/auth/login` y pega el `accessToken` en el campo **Bearer**) o el archivo [`src/ClinicApp.Api/ClinicApp.Api.http`](./src/ClinicApp.Api/ClinicApp.Api.http).

**La plataforma en desarrollo (PL-01):** la API crea también la cuenta de plataforma `plataforma@clinica.com` / `plataforma123`, sin ficha en ninguna clínica. Entra solo por la plataforma: en desarrollo, peticiones con el encabezado `X-ClinicApp-Surface: plataforma` o con el origen `http://localhost:5174` (el front de la plataforma, plan 16). Por la app de las clínicas recibe "Correo, usuario o contraseña incorrectos".

**Crear una cuenta de plataforma con el comando del servidor**, el mismo que se usa en producción para la primera (desde esta carpeta, con la base levantada y las migraciones aplicadas):

```bash
dotnet run --project src/ClinicApp.Api -- platform-admin create --email valo@ejemplo.com --name "Nombre Apellido"
dotnet run --project src/ClinicApp.Api -- platform-admin password-link --email valo@ejemplo.com   # enlace nuevo
dotnet run --project src/ClinicApp.Api -- platform-admin reset-second-factor --email valo@ejemplo.com   # borra su segundo factor
dotnet run --project src/ClinicApp.Api -- platform-admin list
```

**El segundo factor (PL-02)** no es obligatorio en desarrollo (`Platform:RequireSecondFactor=false`), así `plataforma@clinica.com` entra solo con la contraseña. Una cuenta que lo configuró lo usa igual. Fuera de desarrollo es siempre obligatorio.

Muestra el enlace para elegir la contraseña (`http://localhost:5174/restablecer-contrasena?token=…`) y termina, sin arrancar la API. Mientras no exista el front de la plataforma (plan 16), el mismo token sirve en la app de las clínicas: cambiar `5174` por `5173` en el enlace. En producción: [`../documentacion/proceso-despliegue-back.md`](../documentacion/proceso-despliegue-back.md) § 11.

**Producción con Docker:** la API corre en un contenedor junto a PostgreSQL (`Dockerfile` y `docker-compose.yml` de esta carpeta). En el servidor, `back/.env` lleva `COMPOSE_PROFILES=api` y los secretos (ver `.env.example`); `docker compose up -d --build` construye la imagen, aplica las migraciones y arranca la API en `127.0.0.1:5000`. Detalle del backend (imagen, variables, migraciones, problemas comunes): [`../documentacion/proceso-despliegue-back.md`](../documentacion/proceso-despliegue-back.md). Guía completa del servidor: [`../documentacion/proceso-despliegue-prod.md`](../documentacion/proceso-despliegue-prod.md).

**Variables de entorno de la API en producción** (nunca en `appsettings.json`). Con Docker, el compose las arma a partir de `back/.env`:

| Variable | Ejemplo |
|---|---|
| `ConnectionStrings__Default` | Con Docker la arma el compose (`Host=db`, con `POSTGRES_*`) |
| `Auth__SigningKey` | 64 caracteres aleatorios (`openssl rand -base64 48`) |
| `Auth__FrontendBaseUrl` | `https://midominio.com` |
| `ForwardedHeaders__KnownNetworks__0` | Red de Docker en la que se confía para el `X-Forwarded-For` de nginx (`DOCKER_SUBNET`, por defecto `172.30.0.0/24`) |
| `AllowedHosts` | `midominio.com` |
| `Seed__AdminEmail`, `Seed__AdminPassword` | Administrador inicial (solo la primera vez; mínimo 12 caracteres), en la clínica de `Seed__InstitutionSlug`, que es obligatoria. Se quitan en PL-05. |
| `Seed__InstitutionName`, `Seed__InstitutionSlug`, `Seed__InstitutionTimeZone` | La clínica (MC-01): se crea si ese código no existe. Una base nueva no tiene ninguna (PL-00). Se quitan en PL-05, cuando las clínicas se creen desde la plataforma. |
| `Attachments__RootPath` | Carpeta de los adjuntos de la historia clínica. Con Docker es `/app/data/attachments`, en el volumen `clinicapp-attachments`. **Debe estar en el respaldo diario**, junto con la base. |
| `Clinic__DefaultTimeZone` | Zona horaria IANA por defecto (`America/Guayaquil`): sin clínica y para las clínicas nuevas. Cada clínica tiene la suya en su perfil (MC-01) |
| `Messaging__Email__Provider` (y `Host`, `Port`, `Username`, `Password`, `FromAddress`, `FromName`) | Canal de correo del servicio de mensajería: vacío (apagado: no se registran avisos a pacientes y los correos del personal no salen), `log` (desarrollo) o `smtp`. En el servidor salen de `EMAIL_PROVIDER`, `SMTP_*` y `EMAIL_FROM_*` del `.env`. |
| `Messaging__WhatsApp__Provider` (y `ApiVersion`, `PhoneNumberId`, `BusinessAccountId`, `AccessToken`, `AppSecret`, `VerifyToken`) | Canal de WhatsApp (API Cloud de Meta, MSG-03): vacío (apagado: los avisos salen por correo), `log` (desarrollo) o `cloud`. Con `cloud`, la API no arranca si falta alguno. En el servidor salen de `WHATSAPP_*` del `.env`. |

El contrato completo que el frontend (`../front`) espera — endpoints, formato de error de validación (400), y notas de autenticación — está documentado en [`../documentacion/arquitectura-frontend.md`](../documentacion/arquitectura-frontend.md), sección "Endpoints que el backend .NET debe exponer".

Ver [`backlog.md`](./backlog.md) para el desglose de TODOs pendientes por módulo y [`backlog-desgloce.md`](./backlog-desgloce.md) para el responsable y el orden de trabajo de cada módulo.

**Pruebas:** `dotnet test` desde `back/` (con la base de Docker levantada). Comandos y detalle en [`docs/pruebas.md`](./docs/pruebas.md).

## Resumen rápido

- Autenticación con JWT de 15 minutos (`Authorization: Bearer`) y cookie `httpOnly` de refresh de 7 días para restaurar la sesión al recargar (`POST /auth/refresh`). Todos los endpoints piden sesión salvo los de inicio de sesión, recuperación de contraseña, solicitud de acceso y `/health`. Cada módulo declara sus roles (`admin`, `recepcion`, `medico`).
- Errores de validación (400) en formato `ValidationProblemDetails` estándar de ASP.NET Core (`{ title, detail, errors: { campo: [mensajes] } }`).
- Los demás errores (401, 403, 404, 405, 409, 415, 429, 500) en formato `ProblemDetails` (`{ title, status, detail?, traceId }`) con títulos en español. Los 500 solo traen `detail` en desarrollo; en producción el detalle queda en el log, junto al `traceId`.
- Chequeo de salud en `GET /api/health`: `Healthy` (200) o `Unhealthy` (503) según si la API llega a la base.
- En producción la configuración va en variables de entorno (`ConnectionStrings__Default`, `ASPNETCORE_URLS`...), nunca en `appsettings.json`. Ver la lección 5 del tutorial.
- Recursos: `patients`, `appointments`, `professionals`, `rooms`, `schedule-blocks`, `clinical-history`, `treatments`, `treatment-assignments`, `inventory`, `notifications`, `finance`, `institution`, `reports`.
- El frontend consume la API mediante `VITE_API_BASE_URL` (ver `../front/.env.example`). Todos los módulos del frontend están conectados a la API; lo que falta está en [`backlog-desgloce.md`](./backlog-desgloce.md#pendientes-al-cerrar-los-planes-2026-11-17).
