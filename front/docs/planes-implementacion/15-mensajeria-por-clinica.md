# Plan 15: la mensajería de cada clínica (MC-04)

- **Responsable:** Jorge Flores
- **Estado:** 📝 pendiente (2026-12-01).
- **Depende de:** el plan 13 y MC-04, ya implementado en el back (`back/docs/estructura-base.md` § 13 y `back/docs/endpoints-api.md` § 12).
- **Mientras no esté:** cada clínica usa el correo de la plataforma. El WhatsApp de antes del servidor quedó copiado a la primera clínica. Para configurar otra clínica, se usa la API con la sesión de su administrador.

## Objetivo

Una pantalla en **Administración → Mensajería** (módulo `administracion`) donde la clínica configura y prueba su correo y su WhatsApp.

## API

| Endpoint | Para qué |
|---|---|
| `GET /messaging/settings` | Leer el correo y el WhatsApp. Los secretos llegan como `{ saved, hint }` (por ejemplo `…a1b2`), nunca el valor. |
| `PUT /messaging/settings/email` | `mode` (`plataforma`, `smtp` o `apagado`) y, con `smtp`, el servidor, el puerto, el usuario, la clave (vacía conserva la guardada) y el remitente. Además, el nombre del remitente y el "Responder a". |
| `PUT /messaging/settings/whatsapp` | `active`, `apiVersion`, `phoneNumberId`, `businessAccountId`, `accessToken` y `appSecret` (vacíos conservan los guardados). Antes de guardar consulta Meta: si no acepta, `400` en `accessToken` con el error. La primera vez devuelve `verifyToken`. |
| `POST /messaging/settings/whatsapp/verify-token` | Otro token de verificación (y la URL del webhook). |
| `GET /messaging/status`, `POST /messaging/test` | El estado y la prueba, ya de la clínica de la sesión |

## Pantalla

### 1. Correo

- Tres opciones:
  - "Correo de la plataforma" (por defecto; deshabilitada si `platformAvailable` es `false`);
  - "SMTP propio";
  - "Apagado".
- **Con la plataforma:** el nombre del remitente (vacío: el nombre de la clínica) y "Responder a" (vacío: el correo del perfil). Mostrar el remitente de la plataforma (`platformFromAddress`).
- **Con SMTP propio:**
  - servidor, puerto (587 o 465), usuario y clave;
  - la clave con un campo vacío y el texto "Guardada (…1234). Escribe una nueva para cambiarla.";
  - remitente, nombre y "Responder a".
- Los errores de la API van a cada campo (`smtpHost`, `smtpPassword`, `fromAddress`, `mode`…).
- El estado `ready` y el botón "Enviar prueba" (`POST /messaging/test`).

### 2. WhatsApp

- **Activo / apagado.** Apagado, los avisos salen por correo.
- **Los datos de Meta:** versión, Phone number ID, WhatsApp Business Account ID, token de acceso y clave secreta de la app. El token y la clave, como la clave SMTP.
- **Al guardar por primera vez, un diálogo que no se cierra solo** con:
  - la **URL del webhook** y el **token de verificación**, cada uno con "Copiar";
  - el aviso: "Pégalos en Meta → WhatsApp → Configuración. El token no se vuelve a mostrar."
- **"Nuevo token de verificación"**, con confirmación: el anterior deja de servir.
- **El estado:** `ready`, el último evento de Meta (`lastWebhookAt`) y la prueba.
- **Una guía corta** de los pasos en Meta, con un enlace a `documentacion/proceso-despliegue-prod.md` § 3.3.

### 3. Permisos

- Solo con el módulo `administracion`.
- La pantalla de Mensajería (`/notificaciones`) sigue igual. Su "Estado del servicio" ya muestra el de la clínica.

## Pruebas

- **Unitarias:** el formulario no envía la clave vacía como cambio, y el modo SMTP pide sus campos.
- **E2E:**
  - guardar el correo con SMTP y ver "Guardada (…)" sin la clave;
  - guardar WhatsApp (el back de E2E está en modo `log`, no consulta Meta) y ver el diálogo con la URL y el token;
  - una recepcionista no ve la pantalla.
