# Despliegue del backend (API .NET + PostgreSQL)

Cómo se empaqueta y se despliega el backend en el VPS, y qué hacer cuando algo falla. La guía completa del servidor (preparar el Droplet, nginx, HTTPS, publicar el front y el primer ingreso) está en [`proceso-despliegue-prod.md`](./proceso-despliegue-prod.md). Este documento cubre la parte del backend en detalle.

## 1. Piezas

| Archivo | Qué hace |
|---|---|
| [`back/Dockerfile`](../back/Dockerfile) | Construye la imagen de la API y la del bundle de migraciones. |
| [`back/docker-compose.yml`](../back/docker-compose.yml) | Define los servicios `db`, `migrate` y `api`, los volúmenes y la red. |
| [`back/.env.example`](../back/.env.example) | Plantilla del `back/.env`: en desarrollo, solo la base; en el servidor, también los secretos. |
| [`back/.dockerignore`](../back/.dockerignore) | Deja fuera de la imagen las pruebas, la documentación, `bin/`/`obj/`, el `.env` y `App_Data/`. |

### Etapas del `Dockerfile`

| Etapa | Imagen base | Contenido |
|---|---|---|
| `build` | `mcr.microsoft.com/dotnet/sdk:10.0` | Restaura, publica la API en Release y genera el bundle de migraciones (`dotnet ef migrations bundle`). No llega al servidor como contenedor. |
| `migrate` | `mcr.microsoft.com/dotnet/aspnet:10.0` | Solo el ejecutable `efbundle`: aplica las migraciones pendientes y termina. |
| `api` | `mcr.microsoft.com/dotnet/aspnet:10.0` | La API publicada, sin SDK, con el usuario sin privilegios `app` (uid 1654), escuchando en el puerto 8080. |

**Notas sobre la imagen:**
- **Sin `global.json`:** el `global.json` fija la versión exacta del SDK de los equipos de desarrollo (10.0.404), y la imagen trae otra banda del mismo .NET 10.
- **Primero el `.csproj`:** se copia antes que el código, así Docker reutiliza la capa de paquetes mientras no cambien las dependencias.

### Servicios del compose

| Servicio | Perfil | Qué hace | Puerto en el VPS |
|---|---|---|---|
| `db` | siempre | PostgreSQL 17 (`clinicapp-db`). Volumen `clinicapp-pgdata`. | `127.0.0.1:${POSTGRES_PORT}` (5433) |
| `migrate` | `api` | Corre `efbundle` y termina. Espera a que `db` esté sana. | — |
| `api` | `api` | La API. Arranca solo si `migrate` terminó bien. Volúmenes `clinicapp-attachments` en `/app/data/attachments` y `clinicapp-keys` en `/app/data/keys` (las llaves del cifrado). | `127.0.0.1:${API_PORT}` (5000) → 8080 |

- **Desarrollo:** sin `COMPOSE_PROFILES`, `docker compose up -d` levanta solo `db`, y la API se corre con `dotnet run`.
- **Servidor:** `COMPOSE_PROFILES=api` en el `.env` hace que levante los tres servicios.

**Red `backend`:** la subred es fija (`DOCKER_SUBNET`, por defecto `172.30.0.0/24`) por dos motivos:
- la API llega a la base por el nombre `db`, sin pasar por un puerto publicado;
- la API confía en el `X-Forwarded-For` de esa red. nginx, que está en el VPS, llega por el puerto publicado, y la API lo ve como la puerta de enlace de la red.

**Puertos:** los dos se publican solo en `127.0.0.1`, porque Docker se salta `ufw` y un puerto publicado sin IP quedaría abierto a internet.

**Recursos:**
- **Memoria:** `mem_limit` de 512 MB por servicio (`API_MEM_LIMIT` y `DB_MEM_LIMIT`). La API usa el GC de estación de trabajo (`DOTNET_gcServer=0`): en reposo ocupa unos 85 MB y la base unos 40 MB.
- **Logs:** tienen tope de 5 archivos de 10 MB por contenedor.

## 2. Configuración: del `.env` a la API

La API lee su configuración de `appsettings.json` más las variables de entorno. El `__` equivale a `:`: `Auth__SigningKey` es `Auth:SigningKey`. El compose arma esas variables a partir de `back/.env`:

| En `back/.env` | Variable en el contenedor | Clave de configuración | Notas |
|---|---|---|---|
| — | `ASPNETCORE_ENVIRONMENT=Production` | — | Fija en el compose. |
| `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` | `ConnectionStrings__Default` | `ConnectionStrings:Default` | `Host=db;Port=5432;...`. La contraseña no puede llevar `;`. |
| `AUTH_SIGNING_KEY` | `Auth__SigningKey` | `Auth:SigningKey` | Obligatoria, de 32 caracteres o más: sin ella la API no arranca. |
| `FRONTEND_URL` | `Auth__FrontendBaseUrl`, `Cors__AllowedOrigins__0` | `Auth:FrontendBaseUrl`, `Cors:AllowedOrigins` | Obligatoria: con ella se arman los enlaces para elegir la contraseña. |
| `ALLOWED_HOSTS` | `AllowedHosts` | `AllowedHosts` | Por defecto `*`. Si se limita, tiene que incluir también el host de la plataforma. |
| `PLATFORM_URL` | `Platform__BaseUrl` | `Platform:BaseUrl` | La plataforma (PL-01): `https://plataforma.midominio.com`, sin `/` al final. Arma los enlaces de sus cuentas, se suma sola a CORS y es el único host por el que una petición puede ser de la plataforma. Vacía: no hay plataforma y el comando `platform-admin` no crea cuentas. |
| `PLATFORM_ENABLED` | `Platform__Enabled` | `Platform:Enabled` | Por defecto `true`. `false` apaga la plataforma también en la API (§ 10.3). |
| `SEED_INSTITUTION_NAME`, `SEED_INSTITUTION_SLUG`, `SEED_INSTITUTION_TIME_ZONE` | `Seed__InstitutionName`, ... | `Seed:*` | La clínica (MC-01): se crea si ese código no existe. Una base nueva no tiene ninguna clínica (PL-00). Se quitan en PL-05. |
| `SEED_ADMIN_EMAIL`, `SEED_ADMIN_PASSWORD`, `SEED_ADMIN_NAME` | `Seed__AdminEmail`, ... | `Seed:*` | Crea el admin inicial si ese correo no existe (contraseña de 12 caracteres o más), en la clínica de `SEED_INSTITUTION_SLUG`, que es obligatoria. Se borran después del primer ingreso. |
| — | `Attachments__RootPath=/app/data/attachments` | `Attachments:RootPath` | Fija: es donde se monta el volumen. |
| — | `DataProtection__KeysPath=/app/data/keys` | `DataProtection:KeysPath` | Fija (MC-04 D8): las llaves que cifran los secretos de la mensajería de cada clínica, en el volumen `clinicapp-keys`. Va en los respaldos. Vacía (desarrollo), la carpeta por defecto del usuario. |
| `EMAIL_PROVIDER` | `Messaging__Email__Provider` | `Messaging:Email:Provider` | **Correo de la plataforma** (MC-04): los correos al personal y las clínicas que eligen "correo de la plataforma". Vacío: no hay. `smtp`: envía. `log` (desarrollo): ningún correo sale de verdad, de ninguna clínica. |
| `SMTP_HOST`, `SMTP_PORT`, `EMAIL_FROM_ADDRESS`, `EMAIL_FROM_NAME` | `Messaging__Email__Host`, `…__Port`, `…__FromAddress`, `…__FromName` | `Messaging:Email:*` | Servidor SMTP (puerto 587 con STARTTLS; 465 con TLS) y remitente de la plataforma. Sin `EMAIL_FROM_NAME`, el nombre de la clínica de cada mensaje. |
| `SMTP_USERNAME`, `SMTP_PASSWORD` | `Messaging__Email__Username`, `Messaging__Email__Password` | `Messaging:Email:Username`, `Password` | Secretos. Con `smtp`, la API no arranca si falta alguno de estos, el host o el remitente, y dice cuál. |
| `WHATSAPP_API_VERSION` | `Messaging__WhatsApp__ApiVersion` | `Messaging:WhatsApp:ApiVersion` | Versión de la Graph API por defecto para las clínicas (`v25.0`). El WhatsApp de cada clínica se carga en la app (MC-04). |
| `WHATSAPP_PROVIDER` | `Messaging__WhatsApp__Provider` | `Messaging:WhatsApp:Provider` | `log` (desarrollo): ningún WhatsApp sale de verdad. Vacío o `cloud`: cada clínica envía con su cuenta. **Obsoleto** para todo lo demás. |
| `WHATSAPP_PHONE_NUMBER_ID`, `WHATSAPP_BUSINESS_ACCOUNT_ID`, `WHATSAPP_ACCESS_TOKEN`, `WHATSAPP_APP_SECRET`, `WHATSAPP_VERIFY_TOKEN` | `Messaging__WhatsApp__*` | `Messaging:WhatsApp:*` | **Obsoletos** (MC-04 D7): si están, al arrancar se copian una vez, cifrados, a la clínica existente; el secreto y el token de verificación sirven para la URL del webhook sin clave mientras Meta la use. Después se borran. Pasos: [`proceso-despliegue-prod.md`](./proceso-despliegue-prod.md) § 3.3. |
| `DOCKER_SUBNET` | `ForwardedHeaders__KnownNetworks__0` | `ForwardedHeaders:KnownNetworks` | Red en la que se confía para el `X-Forwarded-For`. |
| — | `TZ=America/Guayaquil` | — | La zona de cada clínica para los cálculos es la de su perfil (`institutions.time_zone`, MC-01). `Clinic:DefaultTimeZone` (`appsettings.json`) se usa sin clínica y para las clínicas nuevas. |

**Qué va en `appsettings.json` y no en el `.env`:** lo que no es secreto ni cambia por servidor.
- vida de los tokens: 15 minutos el access token; 7 días con "Recordarme"; 12 horas sin él;
- vida de los enlaces: 60 minutos el de recuperación y 72 horas el que genera el admin;
- zona horaria e intervalos de las tareas en segundo plano.

Si hace falta cambiar alguno solo en el servidor, se puede agregar al `environment:` del servicio `api` (por ejemplo `Auth__RefreshTokenDays: "14"`) sin tocar el código.

**Qué cambia con `Production`:**
- no se publican `/openapi/v1.json` ni Scalar;
- no se crean las cuentas de prueba (`admin@clinica.com`, etc.);
- los errores 500 no muestran el detalle: se registra en el log junto al `traceId`.

## 3. Primer despliegue (resumen)

Detalle y valores en [`proceso-despliegue-prod.md`](./proceso-despliegue-prod.md) §§ 3 y 4.

```bash
cd /home/dental-test/ClinicApp/back
cp .env.example .env && nano .env && chmod 600 .env    # COMPOSE_PROFILES=api y los secretos
docker compose up -d --build
docker compose ps                          # db: healthy · migrate: exited (0) · api: running
docker compose logs migrate | tail -3      # ... Done.
curl -s http://127.0.0.1:5000/api/health   # Healthy

# La primera cuenta de plataforma (§ 11), una sola vez, con PLATFORM_URL ya en el .env:
docker compose exec api dotnet ClinicApp.Api.dll platform-admin create --email valo@midominio.com --name "Nombre Apellido"
```

## 4. Migraciones

**Al cambiar el modelo** (en desarrollo):
1. Crear la migración con `dotnet ef migrations add <Nombre> --project src/ClinicApp.Api`.
2. Probarla con `dotnet ef database update` y con las pruebas.
3. Hacer commit.

**En el servidor no hay que hacer nada aparte:** en cada despliegue, `migrate` aplica las migraciones pendientes antes de que arranque la API nueva. Si no hay ninguna, dice "No migrations were applied" y termina.

```bash
docker compose run --rm migrate      # aplicar las migraciones sin reiniciar la API
docker compose logs migrate          # qué hizo la última vez
```

**Antes de desplegar una migración que borra o transforma datos,** respaldar la base (`/usr/local/bin/clinicapp-backup.sh`). Las migraciones no se deshacen solas.

## 5. Actualizar

```bash
cd /home/dental-test/ClinicApp && git pull
cd back
/usr/local/bin/clinicapp-backup.sh     # respaldo previo (recomendado)
docker compose up -d --build           # reconstruye, migra y reinicia solo lo que cambió
docker image prune -f                  # borra las imágenes viejas
```

**Qué pasa durante la actualización:**
- **Si `migrate` falla,** `api` no se reinicia y sigue corriendo la versión anterior.
- **Corte del servicio:** mientras se recrea el contenedor de la API, el servicio se corta unos segundos.

**Volver a una versión anterior:**
1. `git checkout <commit>`
2. `docker compose up -d --build`
3. Si la versión nueva había cambiado la base, restaurar el respaldo previo: [`proceso-despliegue-prod.md`](./proceso-despliegue-prod.md) § 8.

## 6. Probar la imagen antes de desplegar

Para comprobar en la propia computadora que la imagen funciona (migraciones, configuración de producción, adjuntos):

1. **En `back/.env`, agregar:**
   - `AUTH_SIGNING_KEY`: una clave de prueba de 32 caracteres o más;
   - `FRONTEND_URL=http://localhost:5173`;
   - `API_PORT=5001` (si `dotnet run` ya usa el 5000).
2. **Levantar:** `docker compose --profile api up -d --build`.
3. **Probar:** `curl http://127.0.0.1:5001/api/health`.
4. **Apagar** la API y el bundle con `docker compose --profile api stop api migrate`, y quitar esas líneas del `.env`.

**Ojo:**
- Usa la **misma base de desarrollo** (`clinicapp-db`): las migraciones se aplican ahí, igual que con `dotnet ef database update`.
- En modo `Production` no existen las cuentas de prueba: para entrar, poner también `SEED_ADMIN_*`.

## 7. Operación diaria

```bash
cd /home/dental-test/ClinicApp/back
docker compose ps                                   # estado de los servicios
docker compose logs -f --tail 100 api               # logs de la API en vivo
docker compose restart api                          # reiniciar solo la API
docker stats --no-stream                            # memoria y CPU
docker exec -it clinicapp-db psql -U clinicapp -d clinicapp    # consola SQL
```

Respaldos y restauración de la base, los adjuntos y las llaves del cifrado: [`proceso-despliegue-prod.md`](./proceso-despliegue-prod.md) § 8.

## 8. Problemas comunes

| Síntoma | Causa y solución |
|---|---|
| `api` se reinicia en bucle y el log dice "Falta 'Auth:SigningKey'" o "Falta 'Auth:FrontendBaseUrl'". | Faltan `AUTH_SIGNING_KEY` o `FRONTEND_URL` en `back/.env` (o la clave tiene menos de 32 caracteres). Corregirlos y correr `docker compose up -d`. |
| `migrate` termina con error y `api` no arranca. | `docker compose logs migrate` muestra la migración y el error de PostgreSQL. Corregir, volver a desplegar o restaurar el respaldo. |
| Se cambió `POSTGRES_PASSWORD` en el `.env` y ahora la API no entra a la base. | PostgreSQL toma la contraseña **solo al crear el volumen**. Volver a la contraseña anterior, o cambiarla también en la base: `docker exec -it clinicapp-db psql -U clinicapp -d clinicapp -c "ALTER USER clinicapp PASSWORD 'nueva';"` y después `docker compose up -d`. |
| No se creó el administrador inicial. | `SEED_ADMIN_PASSWORD` tiene menos de 12 caracteres (`docker compose logs api` lo dice), o ese correo ya existe. |
| Todos los usuarios reciben "Demasiados intentos" a la vez. | La API no ve la IP real. Revisar que nginx mande `X-Forwarded-For` y que `DOCKER_SUBNET` sea la subred de la red `clinicapp_backend` (`docker network inspect clinicapp_backend`). |
| "ports are not available" al levantar. | Otro proceso usa el puerto: `sudo ss -ltnp \| grep 5000`. Cambiar `API_PORT` (y el `proxy_pass` de nginx) o `POSTGRES_PORT`. |
| Docker rechaza la red porque la subred se superpone con otra. | Cambiar `DOCKER_SUBNET` a un rango libre (por ejemplo `172.31.0.0/24`) y correr `docker compose up -d`. |
| La sesión se pierde al recargar o el login no guarda la cookie. | Falta HTTPS: la cookie de renovación es `Secure`. También puede ser que nginx no mande `X-Forwarded-Proto`. |
| Un adjunto no se puede subir. | Si son más de 20 MB, es el límite de la API. Si nginx responde 413, falta `client_max_body_size 25m` en el bloque `/api/`. |

## 9. Seguridad del backend

- `back/.env` con `chmod 600` y nunca en el repositorio, igual que `back/.dockerignore` lo deja fuera de la imagen.
- La API corre sin privilegios (usuario `app`), y la base y la API solo escuchan en `127.0.0.1`.
- **Si cambia `AUTH_SIGNING_KEY`, se cierran todas las sesiones.** Sirve para expulsar a todos si se filtró la clave.
- **Respaldos:** la base y los adjuntos tienen datos de salud, y las llaves descifran los secretos de la mensajería. Los respaldos deben copiarse fuera del Droplet y probarse restaurando al menos una vez.

## 10. La plataforma: encenderla y apagarla

> ⏳ **Se aplica cuando esté la plataforma completa:** la API ya la tiene (PL-01), pero sus pantallas son el plan 16 del front. Hasta entonces no hay nada que publicar en el subdominio.

La plataforma (`plataforma.midominio.com`) es donde VALO crea y administra las clínicas. Usa la misma API que la app de las clínicas, pero tiene su propio bloque de nginx. **Se puede dejar apagada** y encenderla solo cuando se va a usar. Apagada, el subdominio cierra la conexión sin responder, y la app de las clínicas bloquea las rutas de la plataforma, así que **no se puede llegar a ella desde ningún lado**.

**Lo que sigue funcionando con la plataforma apagada:**
- la app de las clínicas;
- **la renovación de los dos certificados.** No hay que dejar vencer ninguno: un certificado vencido no frena a un atacante (sus herramientas ignoran la advertencia) y obliga a quien entra a aceptar una advertencia, que es justo lo que aprovecha quien intercepta una red.

### 10.1 Configuración (una sola vez)

**1. DNS:** un registro `A` para `plataforma.midominio.com` con la misma IP del Droplet.

**2. Tres archivos de nginx** en `/etc/nginx/sites-available/` (cambiando el dominio):

`clinicapp-plataforma-http`, el puerto 80. **Queda siempre encendido**, para que `certbot` pueda renovar el certificado:

```nginx
server {
    listen 80;
    server_name plataforma.midominio.com;

    location /.well-known/acme-challenge/ {
        root /var/www/certbot;
    }

    location / {
        return 301 https://$host$request_uri;
    }
}
```

`clinicapp-plataforma`, la plataforma **encendida**:

```nginx
server {
    listen 443 ssl;
    server_name plataforma.midominio.com;

    ssl_certificate     /etc/letsencrypt/live/plataforma.midominio.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/plataforma.midominio.com/privkey.pem;
    include /etc/letsencrypt/options-ssl-nginx.conf;
    ssl_dhparam /etc/letsencrypt/ssl-dhparams.pem;

    # Opcional, solo con IP fija: dejar entrar solo desde las IP de VALO.
    # allow 203.0.113.10;
    # deny all;

    root /var/www/clinicapp-plataforma;
    index platform.html;

    # Solo el login y la plataforma. proxy_set_header reemplaza el encabezado que mande el navegador.
    location ~ ^/api/(auth|platform)/ {
        proxy_pass http://127.0.0.1:5000;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        proxy_set_header X-ClinicApp-Surface plataforma;
    }

    # El resto de la API no existe para la plataforma.
    location /api/ {
        return 404;
    }

    location /assets/ {
        expires 1y;
        add_header Cache-Control "public, immutable";
    }

    location / {
        try_files $uri $uri/ /platform.html;
    }
}
```

`clinicapp-plataforma-apagada`, la plataforma **apagada**: usa el mismo certificado (así no aparece el de la app de las clínicas) y cierra la conexión sin responder.

```nginx
server {
    listen 443 ssl;
    server_name plataforma.midominio.com;

    ssl_certificate     /etc/letsencrypt/live/plataforma.midominio.com/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/plataforma.midominio.com/privkey.pem;
    include /etc/letsencrypt/options-ssl-nginx.conf;

    return 444;
}
```

**3. En el bloque de la app de las clínicas** (`/etc/nginx/sites-available/clinicapp`, [`proceso-despliegue-prod.md`](./proceso-despliegue-prod.md) § 6), dentro de `server`:

```nginx
    # La plataforma no existe en la app de las clínicas.
    location /api/platform/ {
        return 404;
    }
```

Y en su `location /api/`, la línea:

```nginx
        proxy_set_header X-ClinicApp-Surface clinicas;
```

**4. El certificado, por separado del de la app.** Así, si algo le pasa a uno, el otro sigue funcionando.

```bash
sudo mkdir -p /var/www/certbot /var/www/clinicapp-plataforma
sudo ln -s /etc/nginx/sites-available/clinicapp-plataforma-http /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx

# webroot: renueva con el bloque del puerto 80, esté la plataforma encendida o apagada.
sudo certbot certonly --webroot -w /var/www/certbot -d plataforma.midominio.com \
  --deploy-hook "systemctl reload nginx"

# Empieza apagada.
sudo ln -s /etc/nginx/sites-available/clinicapp-plataforma-apagada /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx
```

**5. El script para encenderla y apagarla,** `/usr/local/bin/clinicapp-plataforma`:

```bash
sudo tee /usr/local/bin/clinicapp-plataforma > /dev/null <<'SCRIPT'
#!/bin/sh
# Enciende o apaga la plataforma de ClinicApp en nginx. Uso: clinicapp-plataforma encender | apagar | estado
set -e
AVAILABLE=/etc/nginx/sites-available
ENABLED=/etc/nginx/sites-enabled

case "$1" in
  encender)
    rm -f "$ENABLED/clinicapp-plataforma-apagada"
    ln -sf "$AVAILABLE/clinicapp-plataforma" "$ENABLED/clinicapp-plataforma"
    ;;
  apagar)
    rm -f "$ENABLED/clinicapp-plataforma"
    ln -sf "$AVAILABLE/clinicapp-plataforma-apagada" "$ENABLED/clinicapp-plataforma-apagada"
    ;;
  estado)
    if [ -e "$ENABLED/clinicapp-plataforma" ]; then echo "encendida"; else echo "apagada"; fi
    exit 0
    ;;
  *)
    echo "Uso: clinicapp-plataforma encender | apagar | estado" >&2
    exit 1
    ;;
esac

# Si la configuración tiene un error, nginx sigue con la anterior y el script avisa.
nginx -t && systemctl reload nginx
echo "Plataforma: $1 listo."
SCRIPT
sudo chmod 755 /usr/local/bin/clinicapp-plataforma
```

### 10.2 Uso

```bash
sudo clinicapp-plataforma estado      # encendida o apagada
sudo clinicapp-plataforma encender    # antes de entrar a https://plataforma.midominio.com
sudo clinicapp-plataforma apagar      # al terminar
```

**Comprobar que quedó apagada,** desde otra computadora:

```bash
curl -sS https://plataforma.midominio.com/ ; echo "salida: $?"          # "Empty reply from server" (444)
curl -sS -o /dev/null -w "%{http_code}\n" https://clinica.midominio.com/api/platform/admins   # 404
```

**Comprobar que los certificados se renuevan** (con la plataforma encendida o apagada):

```bash
sudo certbot renew --dry-run
sudo certbot certificates    # los dos, con su fecha de vencimiento
```

### 10.3 El interruptor de la API (segunda capa)

Si nginx quedara mal configurado, la API tiene su propio interruptor. Con `PLATFORM_ENABLED=false` en `back/.env`, todo `/api/platform/*` y el login de plataforma responden `404`, aunque alguien llegue a ellos. Se aplica reiniciando la API:

```bash
cd /home/dental-test/ClinicApp/back
nano .env                        # PLATFORM_ENABLED=false   (o true)
docker compose up -d api
```

Con `false`, nadie puede crear ni administrar clínicas hasta volver a `true`. El comando del servidor (§ 11) sigue funcionando: no pasa por la API.

## 11. Las cuentas de plataforma: el comando del servidor

La primera cuenta de plataforma no sale de ninguna variable del `.env` ni de ninguna pantalla: se crea con un comando en el servidor (PL-01, P6). El mismo comando da un enlace nuevo a una cuenta que perdió su contraseña cuando no queda otra cuenta de plataforma que se lo dé.

**Cómo funciona:** la imagen de la API, con el primer argumento `platform-admin`, ejecuta el comando contra la base y termina. No abre ningún puerto, no corre las semillas ni las tareas en segundo plano, y no afecta a la API que está corriendo. Se corre dentro del contenedor `api`, que ya tiene la conexión a la base y las variables.

**Antes:** `PLATFORM_URL` en `back/.env` (§ 2) y la API levantada con las migraciones aplicadas (un despliegue normal). Sin `PLATFORM_URL` el comando termina con error, porque el enlace no tendría a dónde llevar.

```bash
cd /home/dental-test/ClinicApp/back

# Crear una cuenta de plataforma (la primera, o cualquier otra):
docker compose exec api dotnet ClinicApp.Api.dll platform-admin create --email valo@midominio.com --name "Nombre Apellido"

# Un enlace nuevo para una cuenta que perdió su contraseña (anula los anteriores y cierra sus sesiones):
docker compose exec api dotnet ClinicApp.Api.dll platform-admin password-link --email valo@midominio.com

# Borrar el segundo factor de una cuenta que perdió el teléfono y los códigos de respaldo (lo configura de nuevo al entrar):
docker compose exec api dotnet ClinicApp.Api.dll platform-admin reset-second-factor --email valo@midominio.com

# Ver las cuentas de plataforma y si ya eligieron su contraseña:
docker compose exec api dotnet ClinicApp.Api.dll platform-admin list
```

**Lo que muestra `create`:**

```
Cuenta de plataforma lista: valo@midominio.com
Enlace para elegir la contraseña (un solo uso, vence el 2027-01-05 15:21 UTC):
https://plataforma.midominio.com/restablecer-contrasena?token=…
```

**Después:** abrir el enlace en el navegador (con la plataforma encendida, § 10.2), elegir la contraseña y entrar. La primera vez, la plataforma pide **configurar el segundo factor**: escanear el código QR con una app autenticadora (Google Authenticator, Microsoft Authenticator, 1Password o Aegis; ninguna pide cuenta), escribir el código que muestra y **guardar los 10 códigos de respaldo** en un lugar seguro: no se vuelven a mostrar. Desde ahí, las demás cuentas de plataforma se invitan desde la plataforma, en "Cuentas".

**Las reglas:**
- **El enlace sale solo por la terminal.** No se escribe en el log de la API ni en la base (en la base queda solo su hash). No pegarlo en chats ni correos: es la llave para elegir la contraseña.
- **Vale 72 horas y un solo uso.** Si vence, se pide otro con `password-link`.
- **No acepta el correo de alguien del personal de una clínica** (P5): una cuenta de plataforma no puede ser personal de ninguna clínica. Termina con "Ese correo ya es personal de una clínica. Usa otro."
- **Lo puede correr quien entra al servidor por SSH**, que de todas formas ya puede hacer todo. No hay otra protección, y no hace falta.
- **Código de salida:** `0` bien, `1` error (el mensaje dice cuál), `2` comando mal escrito (muestra el uso).
- **El segundo factor** (PL-02) es obligatorio en producción y se configura la primera vez que la cuenta entra. Si alguien pierde el teléfono y los códigos de respaldo, otra cuenta de plataforma se lo restablece desde "Cuentas"; si no hay otra, `reset-second-factor`. Después de restablecerlo, conviene darle también un enlace nuevo (`password-link`) si hay dudas de quién tiene la contraseña.
- **Si se pierden las llaves de cifrado** (el volumen `clinicapp-keys`), los secretos del segundo factor no se pueden leer: nadie entra a la plataforma hasta correr `reset-second-factor` para cada cuenta.
