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
- **Los datos** quedan en tres volúmenes de Docker que sobreviven a las actualizaciones (los tres van en los respaldos, § 8):
  - `clinicapp_clinicapp-pgdata`: la base.
  - `clinicapp_clinicapp-attachments`: radiografías, fotos y PDF de la historia clínica.
  - `clinicapp_clinicapp-keys`: las llaves que cifran los secretos de la mensajería de cada clínica (clave SMTP, token de WhatsApp). Sin ellas, cada clínica tiene que volver a cargarlos.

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
| `ALLOWED_HOSTS` | `clinica.midominio.com;plataforma.midominio.com;localhost;127.0.0.1` | — |
| `PLATFORM_URL` | La dirección de la plataforma de VALO, sin `/` al final: `https://plataforma.midominio.com`. Hace falta para crear la primera cuenta de plataforma (§ 7.1). | — |
| `PLATFORM_ENABLED` | `true`. Con `false` la plataforma también queda apagada en la API. | — |
| `SEED_ADMIN_EMAIL` | El correo del primer administrador. | — |
| `SEED_ADMIN_PASSWORD` | Su contraseña inicial, de 12 caracteres o más. **Se borra después del primer ingreso** (paso 7). | — |
| `SEED_ADMIN_NAME` | Su nombre, por ejemplo `María Torres`. | — |
| `SEED_INSTITUTION_NAME` | El nombre de la clínica, por ejemplo `Clínica Sonrisa`. Se puede cambiar después en *Perfil institucional*. | — |
| `SEED_INSTITUTION_SLUG` | El código de la clínica: minúsculas, números y guiones (`sonrisa`). El personal lo escribe al solicitar acceso. No se cambia desde la app. **Obligatoria:** una base nueva no tiene ninguna clínica, y sin esta variable no se crea ni la clínica ni el administrador. | — |
| `SEED_INSTITUTION_TIME_ZONE` | La zona horaria (por defecto `America/Guayaquil`). | — |
| `API_PORT` | `5000` (nginx redirige ahí). | — |
| `API_MEM_LIMIT` / `DB_MEM_LIMIT` | `512m` cada uno con 1–2 GB de RAM. | — |
| `DOCKER_SUBNET` | `172.30.0.0/24`. Cambiarla solo si `docker network ls` muestra otra red con ese rango. | — |
| `EMAIL_*`, `SMTP_*`, `WHATSAPP_*` | **No van en este paso.** Son del servicio de mensajería y se configuran aparte: ver § 3.3. Sin ellas la app funciona, pero no envía mensajes. | — |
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

### 3.3 Servicio de mensajería (correo y WhatsApp): se configura aparte

> [!NOTE]
> **Este bloque es independiente del resto del despliegue.** La app se levanta y funciona sin él: sin correo de la plataforma y sin que ninguna clínica configure lo suyo, la API arranca, pero **no envía ningún mensaje**:
> - no se registran avisos de citas a pacientes;
> - los correos de contraseña no salen, y el administrador copia el enlace a mano.

Desde MC-04 hay dos niveles (`back/docs/estructura-base.md` § 13):
- **El servidor** (este `back/.env`): el **correo de la plataforma** y las **llaves** que cifran los secretos de las clínicas.
- **Cada clínica**, desde la app (**Administración → Mensajería**, módulo Administración): su **WhatsApp** y su **correo** (el de la plataforma o su propio SMTP). Los secretos (clave SMTP, token de Meta, clave secreta de la app, token del webhook) se guardan **cifrados** en la base y la app nunca los vuelve a mostrar: para cambiar uno, se escribe de nuevo.

> [!IMPORTANT]
> **Mientras el front no tenga esa pantalla** (plan 15 del front), una clínica configura lo suyo con la API, con la sesión de su administrador:
> `GET /api/messaging/settings`, `PUT /api/messaging/settings/email`, `PUT /api/messaging/settings/whatsapp` y `POST /api/messaging/settings/whatsapp/verify-token` (`back/docs/endpoints-api.md` § 12).

**Cómo elige el canal la app:**
- **Avisos de citas a pacientes** (confirmación, recordatorio, cambio de horario y cancelación), solo si el paciente tiene "Notificaciones habilitadas":
  - salen por el **WhatsApp de la clínica** si la clínica lo tiene activo, el paciente tiene celular y la plantilla de WhatsApp de ese aviso está aprobada por Meta y activa;
  - si no se puede (teléfono fijo o vacío, plantilla sin aprobar, o WhatsApp falla del todo), salen por el **correo de la clínica**, si el paciente tiene correo.
- **Correos al personal** (recuperación de contraseña e invitación): **siempre con el correo de la plataforma**, porque salen antes de elegir clínica.
- **Una clínica sin ningún canal** (WhatsApp apagado y correo "apagado", o "correo de la plataforma" sin que el servidor lo tenga) no envía nada a sus pacientes.

**Lo que tiene que conseguir cada clínica:**

| Para | Qué |
|---|---|
| Correo propio (opcional) | Un proveedor de correo con SMTP (Brevo, Amazon SES, Google Workspace, Zoho…), un remitente de un dominio de la clínica y acceso a su DNS. **Sin esto**, la clínica usa el correo de la plataforma: sale con su nombre y "Responder a" su correo. |
| WhatsApp | Una cuenta comercial de Meta (portfolio comercial) **verificada** a nombre de la clínica, con un **método de pago** (cada plantilla entregada se cobra con la tarifa de Meta para Ecuador, categoría Utilidad). Un **número dedicado** (ver el paso 3 de WhatsApp). Una URL de **política de privacidad** de la clínica, que Meta exige para publicar la app. |
| Los dos | Confirmar con su asesor legal que la ficha de registro del paciente incluye el consentimiento para recibir avisos por WhatsApp o correo (Meta lo exige, y aplica la Ley Orgánica de Protección de Datos Personales). La app guarda la fecha en que se marca "Notificaciones habilitadas". |

#### Las llaves del cifrado (servidor)

La API guarda sus llaves en el volumen `clinicapp-keys` (`DataProtection__KeysPath`, ya configurado en `docker-compose.yml`). No hay que hacer nada más que **incluirlo en los respaldos** (§ 8). **Si se pierden las llaves, cada clínica tiene que volver a cargar su clave SMTP y sus datos de WhatsApp.**

#### Correo de la plataforma (servidor)

| Variable | Qué poner | Cómo obtenerlo |
|---|---|---|
| `EMAIL_PROVIDER` | `smtp`. Vacío: sin correo de la plataforma. | — |
| `SMTP_HOST`, `SMTP_PORT` | Los del proveedor, por ejemplo `smtp-relay.brevo.com` y `587`. Con `465` usa TLS directo y con cualquier otro, STARTTLS. | Panel del proveedor |
| `SMTP_USERNAME`, `SMTP_PASSWORD` | Usuario y clave SMTP. **Secretos.** | Panel del proveedor |
| `EMAIL_FROM_ADDRESS` | El remitente de la plataforma: `no-responder@midominio.com`. | — |
| `EMAIL_FROM_NAME` | Opcional. Sin él, el nombre de la clínica de cada mensaje. | — |

Para que los correos no caigan en spam, en el DNS del dominio del remitente van los registros que indica el proveedor (lo mismo para el SMTP propio de una clínica, en el dominio de la clínica):
- **SPF** (`TXT` en el dominio): autoriza al proveedor a enviar en nombre del dominio;
- **DKIM** (`TXT` o `CNAME` que da el proveedor): firma los correos;
- **DMARC** (`TXT` en `_dmarc.<dominio>`): para empezar, `v=DMARC1; p=none; rua=mailto:<correo>`.

**El correo de cada clínica**, en la app: "Correo de la plataforma" (por defecto), "SMTP propio" (servidor, puerto, usuario, clave y remitente) o "Apagado". Con el de la plataforma, se puede poner el nombre del remitente y el "Responder a" (sin él, el correo del perfil de la clínica).

**Comprobar**, después de `docker compose up -d`:
1. Como admin de la clínica, abrir **Mensajería → Estado del servicio**: el correo debe figurar "Activo", con el remitente.
2. **Enviar prueba** a un correo propio. Si el proveedor la rechaza, el error aparece ahí mismo.
3. Revisar que llegó a la bandeja de entrada y no a spam.

#### WhatsApp de cada clínica (API Cloud de Meta)

El servidor ya no lleva los datos de WhatsApp. Solo, opcional, `WHATSAPP_API_VERSION`: la versión de la Graph API por defecto para las clínicas (la app trae `v25.0`; cada clínica puede poner otra).

**Un servidor que ya tenía WhatsApp antes de MC-04:** al arrancar la versión nueva, los `WHATSAPP_*` del `.env` se copian **una sola vez**, cifrados, a la clínica existente (la de `SEED_INSTITUTION_SLUG`, o la primera), activos si `WHATSAPP_PROVIDER` era `cloud`. El log lo avisa. La URL del webhook de antes (sin clave) sigue funcionando mientras estén `WHATSAPP_APP_SECRET` y `WHATSAPP_VERIFY_TOKEN`. Después:
1. en Meta, cambiar la URL de devolución por la de la clínica (paso 7), con su token de verificación (la app genera uno nuevo con "Nuevo token de verificación");
2. borrar los `WHATSAPP_*` del `.env` (salvo la versión, si se usa) y aplicar con `docker compose up -d`.

**En Meta** (business.facebook.com y developers.facebook.com, con una cuenta administradora del portfolio de la clínica):

1. **Portfolio comercial:**
   - verificar la clínica en *Configuración del negocio → Centro de seguridad*;
   - agregar el método de pago en *WhatsApp Manager*.
2. **App:** en developers.facebook.com, crear una app de tipo **Empresa** con el producto/caso de uso **WhatsApp**, vinculada al portfolio de la clínica. En *Configuración de la app → Básica*, completar la URL de la política de privacidad.
3. **Número:** en *WhatsApp → Configuración de la API*, agregar el número con el nombre visible de la clínica y verificarlo por SMS o llamada.
   - **No sirve** un número que esté en uso en la app de WhatsApp personal.
   - **Un número de la app WhatsApp Business** solo se puede usar borrando antes esa cuenta en el teléfono, y **se pierde su historial**. Conservarlo ("coexistencia") pide registrarse por un proveedor intermediario, y la app no lo usa.
   - Lo recomendado es un número nuevo.
   - De esa pantalla salen el **Phone number ID** y el **WhatsApp Business Account ID**.
4. **Token:**
   1. En *Configuración del negocio → Usuarios → Usuarios del sistema*, crear un usuario del sistema con rol **Administrador**.
   2. Asignarle, con control total, la **app** y la **cuenta de WhatsApp**.
   3. **Generar token** para la app, con vencimiento **Nunca** y los permisos `business_management`, `whatsapp_business_management` y `whatsapp_business_messaging`.
   4. Copiarlo: Meta no lo vuelve a mostrar.

   El token temporal de la pantalla "Configuración de la API" vence en 24 h: no sirve.
5. **Clave secreta de la app:** *Configuración de la app → Básica → Clave secreta de la app → Mostrar*.
6. **En la app:** cargar los datos de los pasos 3 a 5 en **Administración → Mensajería → WhatsApp** (o con la API, ver abajo) y guardar. Antes de guardar, la app consulta el número en Meta: si el token no sirve, lo dice y no guarda. La primera vez muestra **la URL del webhook de la clínica y su token de verificación**, una sola vez: copiarlos.
7. **Webhook:**
   - en *WhatsApp → Configuración*, poner la URL de devolución **de la clínica** (`https://clinica.midominio.com/api/messaging/webhooks/whatsapp/<clave>`) y su token de verificación, y pulsar **Verificar y guardar**. Si se perdió el token, la app genera otro ("Nuevo token de verificación");
   - en "Campos del webhook", **suscribir `messages`**;
   - suscribir la app a la cuenta de WhatsApp desde el servidor (cambiando los dos valores):
     ```bash
     curl -X POST "https://graph.facebook.com/v25.0/<WABA_DE_LA_CLINICA>/subscribed_apps" -H "Authorization: Bearer <TOKEN_DE_LA_CLINICA>"
     # {"success":true}
     ```

   nginx no cambia: ya redirige `/api/`.
8. **Publicar la app** (modo *Activo* / *Live*, arriba en el panel de la app). En modo desarrollo, Meta no manda al webhook los eventos de los mensajes reales.
9. **Plantillas:** en *WhatsApp Manager → Plantillas de mensajes*, crear las 4 con:
   - categoría **Utilidad** e idioma **Español (`es`)**;
   - el **nombre** y el **texto** que muestra la app en **Mensajería → Plantillas de mensajes**, en cada plantilla de WhatsApp (botón "Copiar texto");
   - un ejemplo para cada `{{n}}`, que Meta pide al crearla.

   Meta las revisa en minutos u horas.

**En la app:**

1. En **Mensajería → Plantillas de mensajes**, pulsar **Sincronizar con Meta** (módulo Administración). Las aprobadas quedan "Aprobada".
2. En cada una, revisar que la variable de cada `{{n}}` sea la correcta y encender **Enviar este mensaje**. Si el texto aprobado tiene otra cantidad de `{{n}}` que la app, queda "No coincide" y no se usa.
3. La app vuelve a sincronizar sola una vez al día. Si Meta rechaza o pausa una plantilla, aparece en el centro de alertas, y ese aviso sale por correo mientras tanto.

**Comprobar:**
1. **Mensajería → Estado del servicio**: WhatsApp "Activo", con el número, el nombre verificado y la calidad de **esa clínica**.
2. **Enviar prueba** a un celular propio. Envía el recordatorio aprobado con datos de ejemplo, y se cobra.
3. Cuando llega, el "Último evento de Meta" se actualiza. Si no cambia, revisar los pasos 7 y 8.

**Costos:** cada plantilla entregada se cobra. Los indicadores por canal de **Mensajería** sirven para comparar con la factura de Meta.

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

**La plataforma** (`plataforma.midominio.com`, donde VALO crea y administra las clínicas) tiene su propio bloque de nginx, su certificado y un script para encenderla y apagarla: [`proceso-despliegue-back.md`](./proceso-despliegue-back.md) § 10. Se publica cuando estén sus pantallas (plan 16 del front).

## 7. Primer ingreso

1. Abrir `https://clinica.midominio.com` e iniciar sesión con `SEED_ADMIN_EMAIL` / `SEED_ADMIN_PASSWORD`.
2. Completar el perfil y el **Perfil institucional** (nombre, logo y sedes).
3. En **Administración**, en este orden:
   1. crear los **Profesionales** y **Consultorios**;
   2. crear las cuentas en **Usuarios**. Cada cuenta nueva muestra un enlace para que la persona elija su contraseña: se lo pasa el administrador o, con el correo configurado (§ 3.3), se envía marcando "Enviar también por correo".
4. Borrar `SEED_ADMIN_EMAIL` y `SEED_ADMIN_PASSWORD` de `back/.env` y aplicar con `docker compose up -d`.

### 7.1 La primera cuenta de plataforma (VALO)

La cuenta con la que VALO entra a la plataforma no sale del `.env`: se crea **una sola vez** con un comando en el servidor, que muestra el enlace para elegir la contraseña. Necesita `PLATFORM_URL` en `back/.env` (§ 3.1) y la API levantada (§ 4).

```bash
cd /home/dental-test/ClinicApp/back
docker compose exec api dotnet ClinicApp.Api.dll platform-admin create --email valo@midominio.com --name "Nombre Apellido"
```

- **Muestra** "Cuenta de plataforma lista" y, en la línea siguiente, el enlace (`https://plataforma.midominio.com/restablecer-contrasena?token=…`). Vale 72 horas y un solo uso.
- **Abrir el enlace** con la plataforma encendida ([`proceso-despliegue-back.md`](./proceso-despliegue-back.md) § 10.2), elegir la contraseña y entrar. Las demás cuentas de VALO se invitan desde la plataforma.
- **Configurar el segundo factor** la primera vez que se entra (es obligatorio): escanear el QR con una app autenticadora del teléfono (Google Authenticator, Microsoft Authenticator, 1Password o Aegis; no hace falta ninguna cuenta), escribir el código y **guardar los 10 códigos de respaldo** fuera del teléfono, por ejemplo en el gestor de contraseñas. No se vuelven a mostrar.
- **Si se pierde el teléfono y los códigos** y no hay otra cuenta de plataforma: `docker compose exec api dotnet ClinicApp.Api.dll platform-admin reset-second-factor --email valo@midominio.com`.
- **El correo no puede ser** el de alguien del personal de una clínica: usar uno propio de VALO.
- **El enlace no queda en ningún log.** No pegarlo en chats ni correos.
- **Si vence o se pierde la contraseña** y no hay otra cuenta de plataforma: `docker compose exec api dotnet ClinicApp.Api.dll platform-admin password-link --email valo@midominio.com`.
- **Ver las cuentas:** `docker compose exec api dotnet ClinicApp.Api.dll platform-admin list`.

Detalle del comando: [`proceso-despliegue-back.md`](./proceso-despliegue-back.md) § 11.

## 8. Respaldos (obligatorios: son historias clínicas)

Se respaldan **la base, los adjuntos y las llaves del cifrado** (MC-04), todos los días. Crear `/usr/local/bin/clinicapp-backup.sh`:

```bash
#!/bin/sh
set -e
DEST=/var/backups/clinicapp
DAY=$(date +%F)
mkdir -p "$DEST"
docker exec clinicapp-db pg_dump -U clinicapp -Fc clinicapp > "$DEST/db-$DAY.dump"
docker run --rm -v clinicapp_clinicapp-attachments:/data:ro -v "$DEST":/backup alpine \
  tar czf "/backup/adjuntos-$DAY.tar.gz" -C /data .
docker run --rm -v clinicapp_clinicapp-keys:/data:ro -v "$DEST":/backup alpine \
  tar czf "/backup/llaves-$DAY.tar.gz" -C /data .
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
docker run --rm -v clinicapp_clinicapp-keys:/data -v /var/backups/clinicapp:/backup alpine \
  sh -c "rm -rf /data/* && tar xzf /backup/llaves-AAAA-MM-DD.tar.gz -C /data"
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
- [ ] La primera cuenta de plataforma creada con `platform-admin create` (§ 7.1), con un correo de VALO, su contraseña elegida y su segundo factor configurado, con los códigos de respaldo guardados fuera del teléfono. El enlace no quedó pegado en ningún chat ni correo.
- [ ] `ufw` activo con solo SSH, 80 y 443. `docker compose ps` muestra los puertos de db y api en `127.0.0.1`.
- [ ] HTTPS con redirección desde http (certbot `--redirect`).
- [ ] Respaldos diarios funcionando **y copiados fuera del Droplet**. Probar una restauración al menos una vez.
- [ ] SSH solo con llave: `PasswordAuthentication no` en `/etc/ssh/sshd_config`.
- [ ] WhatsApp de cada clínica: token de un **usuario del sistema** (no el temporal), cargado en la app (queda cifrado). Sin `WHATSAPP_*` viejos en `back/.env` después de cambiar la URL del webhook en Meta (§ 3.3).
- [ ] El volumen `clinicapp-keys` (las llaves del cifrado) está en los respaldos (§ 8).
