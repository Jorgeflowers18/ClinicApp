# Fuentes de la API de WhatsApp (Meta)

Fuentes consultadas el 2026-12-01 para revisar la configuración del canal de WhatsApp del servicio de mensajería. Los pasos que salieron de ellas están en [`documentacion/proceso-despliegue-prod.md`](../documentacion/proceso-despliegue-prod.md) § 3.3.

Meta cambia sus pantallas y versiones con frecuencia: antes de configurar una clínica nueva conviene volver a revisarlas.

| Tema | Fuente | Qué se tomó de ahí |
|---|---|---|
| Versión de la Graph API | [Introducing Graph API v25.0 (Meta)](https://developers.facebook.com/blog/post/2026/02/18/introducing-graph-api-v25-and-marketing-api-v25) | `v25.0` (febrero de 2026), la más nueva confirmada en una fuente oficial. Es la que trae la app por defecto. |
| Versión de la Graph API | [Meta Graph API v26.0 (data365)](https://data365.co/blog/meta-graph-api) | Menciona `v26.0`. Fuente de terceros, sin confirmar con Meta. |
| Versión de la Graph API | [Graph API Updates by Meta (Releasebot)](https://releasebot.io/updates/meta/graph-api) | Menciona `v27.0`. Fuente de terceros, sin confirmar con Meta. |
| Token de acceso | [Access tokens (Meta)](https://developers.facebook.com/docs/whatsapp/access-tokens) | Token de un usuario del sistema, sin vencimiento; el token temporal dura 24 h. |
| Token de acceso | [System User Access Token para WhatsApp Cloud API (WooCommerce)](https://woocommerce.com/document/how-to-generate-and-connect-a-meta-system-user-access-token-for-whatsapp-cloud-api/) | Paso a paso del usuario del sistema y los permisos `business_management`, `whatsapp_business_management` y `whatsapp_business_messaging`. |
| Webhook | [Create a webhook endpoint (Meta)](https://developers.facebook.com/documentation/business-messaging/whatsapp/webhooks/create-webhook-endpoint) | Verificación con `hub.challenge` y firma `X-Hub-Signature-256` con la clave secreta de la app. |
| Webhook | [Webhooks overview (Meta)](https://developers.facebook.com/documentation/business-messaging/whatsapp/webhooks/overview) | Campo `messages` y suscripción de la app a la cuenta de WhatsApp (`subscribed_apps`). |
| Webhook | [Webhook not posting to my server (comunidad de Meta)](https://developers.facebook.com/community/threads/1473904314013352/) | En modo desarrollo, Meta no manda al webhook los eventos de los mensajes reales: hay que publicar la app. |
| Número | [Register a business phone number (Meta)](https://developers.facebook.com/documentation/business-messaging/whatsapp/business-phone-numbers/registration/) | Registro y verificación del número; no sirve un número en uso en WhatsApp personal. |
| Número | [Migrate an existing WhatsApp number (Meta)](https://developers.facebook.com/documentation/business-messaging/whatsapp/solution-providers/migrate-existing-whatsapp-number-to-a-business-account) | Un número de la app WhatsApp Business se usa borrando antes esa cuenta, y se pierde su historial. |
| Número | [WhatsApp Coexistence (Telnyx)](https://developers.telnyx.com/docs/messaging/whatsapp/coexistence) | La "coexistencia" (conservar la app WhatsApp Business y la API a la vez) se hace con un proveedor intermediario. |
