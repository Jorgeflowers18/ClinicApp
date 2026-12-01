# Despliegue en producción (Droplet de DigitalOcean)

Cómo levantar ClinicApp en el VPS desde cero, qué hay que configurar a mano en el servidor y cómo se actualiza después. El detalle del backend (imagen, variables de la API, migraciones y problemas comunes) está en [`proceso-despliegue-back.md`](./proceso-despliegue-back.md).

## Cómo queda armado

```text
Internet ──HTTPS──> nginx (instalado en el VPS)
                     ├── /       archivos del front (/var/www/clinicapp)
                     └── /api/   ──> 127.0.0.1:5000 ──> contenedor "api" (.NET)
                                                          └── red interna de Docker ──> contenedor "db" (PostgreSQL)
```

- **nginx** atiende el HTTPS (certificado de Let's Encrypt), sirve el front y redirige `/api` a la API.
- **La API y PostgreSQL** corren en Docker con `back/docker-compose.yml`. Los puertos quedan solo en `127.0.0.1`: desde internet únicamente se llega a nginx.
- **Los datos** quedan en dos volúmenes de Docker que sobreviven a las actualizaciones:
  - `clinicapp_clinicapp-pgdata`: la base.
  - `clinicapp_clinicapp-attachments`: radiografías, fotos y PDF de la historia clínica.

Rutas que usa esta guía:
- **Repositorio:** `/home/dental-test/ClinicApp`.
- **Front publicado:** `/var/www/clinicapp`.
- **Respaldos:** `/var/backups/clinicapp`.

Si alguna cambia, hay que cambiarla también en los comandos.

---

## 1. Preparar el servidor (una sola vez)

**Antes de empezar hace falta:**
- Un Droplet con Ubuntu 24.04. Lo recomendado son 2 GB de RAM; con 1 GB funciona si tiene swap.
- Acceso por SSH con llave.
- Un dominio con un registro `A` que apunte a la IP del Droplet, por ejemplo `clinica.midominio.com`. Sin dominio no hay HTTPS, y sin HTTPS la sesión no funciona, porque la cookie de renovación es `Secure`.

```bash
# Sistema al día
sudo apt update && sudo apt upgrade -y

# Swap de 2 GB (si el Droplet tiene 1 GB de RAM y todavía no lo tiene: "free -h" lo muestra)
sudo fallocate -l 2G /swapfile && sudo chmod 600 /swapfile && sudo mkswap /swapfile && sudo swapon /swapfile
echo '/swapfile none swap sw 0 0' | sudo tee -a /etc/fstab

# Firewall: solo SSH, HTTP y HTTPS
sudo ufw allow OpenSSH
sudo ufw allow 'Nginx Full'
sudo ufw enable

# nginx y certbot (HTTPS)
sudo apt install -y nginx certbot python3-certbot-nginx git

# Docker Engine con el plugin de compose (repositorio oficial de Docker)
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu $(. /etc/os-release && echo $VERSION_CODENAME) stable" | sudo tee /etc/apt/sources.list.d/docker.list
sudo apt update && sudo apt install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo usermod -aG docker $USER     # para usar docker sin sudo (cerrar y volver a abrir la sesión SSH)

# Node.js 22 LTS para compilar el front
curl -fsSL https://deb.nodesource.com/setup_22.x | sudo -E bash -
sudo apt install -y nodejs
```

**Importante:** Docker se salta el firewall (`ufw`) cuando publica un puerto. Por eso el compose publica la base y la API solo en `127.0.0.1`. No hay que cambiar eso.

## 2. Descargar el código

```bash
cd /home/dental-test
git clone https://github.com/Jorgeflowers18/ClinicApp.git
cd ClinicApp
git checkout main
```

## 3. Variables que se configuran en el VPS

Son dos archivos que **solo existen en el servidor**. Ninguno de los dos se sube al repositorio.

### 3.1 `back/.env`: base, API y secretos

```bash
cd /home/dental-test/ClinicApp/back
cp .env.example .env
nano .env          # completar con la tabla de abajo
chmod 600 .env     # solo lo lee su dueño
```

| Variable | Qué poner en producción | Cómo obtenerlo |
|---|---|---|
| `COMPOSE_PROFILES` | `api` (descomentarla). Así `docker compose up -d` levanta también las migraciones y la API. | — |
| `POSTGRES_DB` | `clinicapp` | — |
| `POSTGRES_USER` | `clinicapp` | — |
| `POSTGRES_PASSWORD` | Contraseña larga y aleatoria, **sin `;`** (va dentro de la cadena de conexión). | `openssl rand -base64 32 \| tr -d '/+=;'` |
| `POSTGRES_PORT` | `5433`. Solo se usa para entrar a la base desde el propio servidor. | — |
| `AUTH_SIGNING_KEY` | Clave aleatoria de 48 bytes o más. Si cambia, se cierran todas las sesiones. | `openssl rand -base64 48` |
| `FRONTEND_URL` | La URL pública, sin `/` al final: `https://clinica.midominio.com`. Arma los enlaces de contraseña. | — |
| `ALLOWED_HOSTS` | `clinica.midominio.com;localhost;127.0.0.1` | — |
| `SEED_ADMIN_EMAIL` | El correo del primer administrador. | — |
| `SEED_ADMIN_PASSWORD` | Su contraseña inicial, de 12 caracteres o más. **Se borra después del primer ingreso** (paso 7). | — |
| `SEED_ADMIN_NAME` | Su nombre, por ejemplo `María Torres`. | — |
| `API_PORT` | `5000` (nginx redirige ahí). | — |
| `API_MEM_LIMIT` / `DB_MEM_LIMIT` | `512m` cada uno con 1–2 GB de RAM. | — |
| `DOCKER_SUBNET` | `172.30.0.0/24`. Cambiarla solo si `docker network ls` muestra otra red con ese rango. | — |
| `EMAIL_PROVIDER` | `smtp` para enviar correos (recuperación de contraseña, invitaciones y avisos de citas a pacientes con correo). Vacío: no sale ningún correo y no se registran avisos a pacientes. Ver § 3.3. | — |
| `SMTP_HOST`, `SMTP_PORT` | Los del proveedor de correo (por ejemplo `smtp-relay.brevo.com` y `587`). | Panel del proveedor |
| `SMTP_USERNAME`, `SMTP_PASSWORD` | Usuario y clave SMTP del proveedor. **Secretos.** | Panel del proveedor |
| `EMAIL_FROM_ADDRESS` | El remitente, de un dominio de la clínica: `no-responder@clinica.midominio.com`. | — |
| `EMAIL_FROM_NAME` | Opcional. Sin él, el nombre de la clínica. | — |
| `API_IMAGE` / `API_IMAGE_TAG` | Sin tocar: la imagen se construye en el servidor. | — |

Lo que **no** va en el `.env` porque no es secreto ni cambia por servidor (vida de los tokens, zona horaria, intervalos de tareas) está en `back/src/ClinicApp.Api/appsettings.json`.

**Guardar una copia de `POSTGRES_PASSWORD` y `AUTH_SIGNING_KEY` en un gestor de contraseñas.** Sin la contraseña de la base no se pueden restaurar los respaldos en otro servidor.

### 3.2 `front/.env.production.local`: la dirección de la API para el front

El front lee la dirección de la API **al compilarse**. Sin este archivo usaría `http://localhost:5000/api` y no funcionaría en producción.

```bash
cd /home/dental-test/ClinicApp/front
echo "VITE_API_BASE_URL=/api" > .env.production.local
```

`/api` es relativo: el front y la API están en el mismo dominio, detrás de nginx. Git ignora `*.local`, así que `git pull` no lo toca.

### 3.3 Correo (servicio de mensajería)

La API envía los correos por SMTP, con cualquier proveedor (Brevo, Amazon SES, Google Workspace, Zoho…). Para que no caigan en spam, en el DNS del dominio del remitente van los tres registros que indica el proveedor:
- **SPF** (`TXT` en el dominio): autoriza al proveedor a enviar en nombre del dominio;
- **DKIM** (`TXT` o `CNAME` que da el proveedor): firma los correos;
- **DMARC** (`TXT` en `_dmarc.<dominio>`), por ejemplo `v=DMARC1; p=none; rua=mailto:<correo de la clínica>` para empezar.

Después de completar `EMAIL_PROVIDER=smtp` y las variables `SMTP_*` y `EMAIL_FROM_*`, y de reiniciar la API (`docker compose up -d`):
1. Entrar como admin a **Mensajería → Estado del servicio**: el correo debe figurar "Activo", con el remitente.
2. **Enviar prueba** a un correo propio (`POST /api/messaging/test`). Si el proveedor rechaza el envío, el error aparece ahí mismo.
3. Revisar que el correo llegó a la bandeja de entrada y no a spam.

Si la API no arranca después del cambio, `docker compose logs api` dice qué variable falta.

### 3.4 WhatsApp (API Cloud de Meta)

Los avisos de citas a pacientes con celular salen por WhatsApp; si no se puede (sin celular, plantilla sin aprobar o falla de envío), salen por correo. Hace falta la cuenta de la clínica en Meta, a nombre de la clínica:

1. **Meta Business** (business.facebook.com) verificado con los datos de la clínica, y una **app** de tipo *Empresa* en developers.facebook.com con el producto **WhatsApp**.
2. **Número:** uno que no tenga WhatsApp instalado (o se pierde). Se agrega en *WhatsApp → Configuración de la API*, con el nombre visible de la clínica. De ahí salen el **Phone number ID** (`WHATSAPP_PHONE_NUMBER_ID`) y el **WhatsApp Business Account ID** (`WHATSAPP_BUSINESS_ACCOUNT_ID`).
3. **Token permanente:** en *Configuración del negocio → Usuarios del sistema*, crear un usuario del sistema (administrador), asignarle la app y la cuenta de WhatsApp, y generar un token **sin vencimiento** con los permisos `whatsapp_business_messaging` y `whatsapp_business_management` → `WHATSAPP_ACCESS_TOKEN`. El token temporal de la pantalla de prueba vence en 24 h: no sirve.
4. **Secreto de la app:** *Configuración de la app → Básica → Clave secreta de la app* → `WHATSAPP_APP_SECRET` (valida la firma del webhook).
5. **Token de verificación:** lo inventamos (`openssl rand -hex 24`) → `WHATSAPP_VERIFY_TOKEN`.
6. Completar en `back/.env` `WHATSAPP_PROVIDER=cloud`, `WHATSAPP_API_VERSION` (la versión vigente de la Graph API; la app trae `v23.0`), los dos ids y los tres secretos, y reiniciar la API (`docker compose up -d`). Si falta algo, `docker compose logs api` dice qué.
7. **Webhook:** en *WhatsApp → Configuración*, URL de devolución `https://<dominio>/api/messaging/webhooks/whatsapp` y el token de verificación del paso 5; después, suscribir el campo **messages**. nginx no cambia: ya redirige `/api/`.
8. **Plantillas:** en *WhatsApp Manager → Plantillas de mensajes*, crear las 4 (categoría **Utilidad**, idioma **Español** `es`) con el nombre y el texto que muestra **Mensajería → Plantillas de mensajes** en cada plantilla de WhatsApp ("Copiar texto"). Meta las revisa (minutos a un día).
9. En la app, **Sincronizar con Meta** (módulo Administración): las aprobadas quedan "Aprobada". Revisar en cada una que la variable de cada `{{n}}` sea la correcta y activar **Enviar este mensaje**. La app vuelve a sincronizar sola una vez al día; si Meta rechaza o pausa una, aparece en el centro de alertas.
10. **Mensajería → Estado del servicio:** WhatsApp "Activo", con el número y el nombre verificado. **Enviar prueba** a un celular propio (envía el recordatorio aprobado con datos de ejemplo) y comprobar que el "Último evento de Meta" se actualiza cuando llega.

Cada mensaje entregado se cobra (tarifa de Meta por país, categoría Utilidad). El indicador por canal de Mensajería sirve para comparar con la factura.

## 4. Levantar la base y la API

```bash
cd /home/dental-test/ClinicApp/back
docker compose up -d --build
```

Primero construye la imagen (la primera vez tarda unos minutos). Después:
1. **db:** espera a que PostgreSQL esté listo.
2. **migrate:** aplica todas las migraciones y termina con "Done.".
3. **api:** arranca la API en `127.0.0.1:5000`. Al iniciar crea el administrador de `SEED_ADMIN_*`, si ese correo no existe.

**Comprobar:**

```bash
docker compose ps                          # db: healthy · migrate: exited (0) · api: running
docker compose logs migrate | tail -3      # ... Done.
curl -s http://127.0.0.1:5000/api/health   # Healthy
```

## 5. Compilar y publicar el front

```bash
cd /home/dental-test/ClinicApp/front
npm ci
npm run build
sudo mkdir -p /var/www/clinicapp
sudo rm -rf /var/www/clinicapp/*
sudo cp -r dist/. /var/www/clinicapp/
sudo chown -R www-data:www-data /var/www/clinicapp
```

## 6. nginx y HTTPS

Crear `/etc/nginx/sites-available/clinicapp` (cambiando el dominio):

```nginx
server {
    listen 80;
    server_name clinica.midominio.com;

    root /var/www/clinicapp;
    index index.html;

    # API: solo nginx llega a ella (127.0.0.1).
    location /api/ {
        proxy_pass http://127.0.0.1:5000;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        client_max_body_size 25m;   # adjuntos de hasta 20 MB
    }

    # Archivos con hash en el nombre: se pueden guardar en caché mucho tiempo.
    location /assets/ {
        expires 1y;
        add_header Cache-Control "public, immutable";
    }

    # Front (SPA): cualquier otra ruta devuelve index.html.
    location / {
        try_files $uri $uri/ /index.html;
    }
}
```

```bash
sudo ln -s /etc/nginx/sites-available/clinicapp /etc/nginx/sites-enabled/
sudo rm -f /etc/nginx/sites-enabled/default
sudo nginx -t && sudo systemctl reload nginx

# Certificado HTTPS y redirección de http a https (pide un correo para avisos de vencimiento)
sudo certbot --nginx -d clinica.midominio.com --redirect
```

certbot agrega el bloque `listen 443 ssl` y renueva el certificado solo (`systemctl list-timers | grep certbot`).

**IP real de los usuarios:** la API confía en el `X-Forwarded-For` que llega desde la red de Docker (`DOCKER_SUBNET`). Así el límite de intentos de inicio de sesión es por persona y no de toda la clínica. Para eso nginx debe mandar los dos encabezados `X-Forwarded-*` de arriba.

## 7. Primer ingreso

1. Abrir `https://clinica.midominio.com` e iniciar sesión con `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD`.
2. Completar el perfil y el **Perfil institucional** (nombre, logo y sedes).
3. En **Administración**, en este orden:
   1. crear los **Profesionales** y **Consultorios**;
   2. crear las cuentas en **Usuarios**. Cada cuenta nueva muestra un enlace para que la persona elija su contraseña; se lo pasa el administrador.
4. Borrar `SEED_ADMIN_EMAIL` y `SEED_ADMIN_PASSWORD` de `back/.env` y aplicar con `docker compose up -d`.

## 8. Respaldos (obligatorios: son historias clínicas)

Se respaldan **la base y los adjuntos**, todos los días. Crear `/usr/local/bin/clinicapp-backup.sh`:

```bash
#!/bin/sh
set -e
DEST=/var/backups/clinicapp
DAY=$(date +%F)
mkdir -p "$DEST"
docker exec clinicapp-db pg_dump -U clinicapp -Fc clinicapp > "$DEST/db-$DAY.dump"
docker run --rm -v clinicapp_clinicapp-attachments:/data:ro -v "$DEST":/backup alpine \
  tar czf "/backup/adjuntos-$DAY.tar.gz" -C /data .
find "$DEST" -type f -mtime +14 -delete     # conserva 14 días
```

```bash
sudo chmod 700 /usr/local/bin/clinicapp-backup.sh
sudo crontab -e      # agregar: 30 2 * * * /usr/local/bin/clinicapp-backup.sh
```

**Copia fuera del Droplet:** si el Droplet se pierde, se pierden también los respaldos que están en él. Hay que copiar `/var/backups/clinicapp` todos los días, por ejemplo a DigitalOcean Spaces con `rclone`. Activar además los backups semanales del Droplet en el panel de DigitalOcean.

**Restaurar:**

```bash
cd /home/dental-test/ClinicApp/back
docker compose stop api
docker exec -i clinicapp-db pg_restore -U clinicapp -d clinicapp --clean --if-exists < /var/backups/clinicapp/db-AAAA-MM-DD.dump
docker run --rm -v clinicapp_clinicapp-attachments:/data -v /var/backups/clinicapp:/backup alpine \
  sh -c "rm -rf /data/* && tar xzf /backup/adjuntos-AAAA-MM-DD.tar.gz -C /data"
docker compose up -d
```

## 9. Actualizar cuando hay cambios en main

**API** (aplica sola las migraciones nuevas):

```bash
cd /home/dental-test/ClinicApp
git pull
cd back
docker compose up -d --build
docker image prune -f        # borra las imágenes viejas
```

**Si las migraciones fallan, la API no se reinicia:** sigue la versión anterior. Ver qué pasó con `docker compose logs migrate`.

**Front:** repetir el paso 5 (`git pull` ya está hecho).

**Volver a una versión anterior:**
1. `git checkout <commit>`
2. `docker compose up -d --build`

Las migraciones no se deshacen solas: si la versión nueva cambió la base, restaurar el respaldo de antes de actualizar (paso 8). Por eso conviene correr `clinicapp-backup.sh` a mano antes de cada actualización.

## 10. Validar que todo está arriba

```bash
uname -r                                     # kernel del Droplet (6.8.x en Ubuntu 24.04)
free -h                                      # memoria y swap (2.0Gi de swap con 1 GB de RAM)
systemctl is-active nginx                    # active
curl -s http://localhost | grep -o "<title>.*</title>"
cd /home/dental-test/ClinicApp/back && docker compose ps    # db (healthy), api (running), migrate (exited 0)
curl -s http://127.0.0.1:5000/api/health                    # Healthy
docker stats --no-stream                                    # memoria de cada contenedor
docker compose logs --tail 50 api                           # últimos mensajes de la API
sudo certbot certificates                                   # vencimiento del certificado
ls -lh /var/backups/clinicapp | tail -4                     # respaldos de los últimos días
```

## Lista de seguridad

- [ ] `back/.env` con `chmod 600`; `POSTGRES_PASSWORD` y `AUTH_SIGNING_KEY` aleatorias y guardadas en un gestor de contraseñas.
- [ ] `SEED_ADMIN_*` borradas después del primer ingreso.
- [ ] `ufw` activo con solo SSH, 80 y 443. `docker compose ps` muestra los puertos de db y api en `127.0.0.1`.
- [ ] HTTPS con redirección desde http (certbot `--redirect`).
- [ ] Respaldos diarios funcionando **y copiados fuera del Droplet**. Probar una restauración al menos una vez.
- [ ] SSH solo con llave: `PasswordAuthentication no` en `/etc/ssh/sshd_config`.
- [ ] WhatsApp: token de un **usuario del sistema** (no el temporal), y `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN` solo en `back/.env`.
