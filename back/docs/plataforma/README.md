# Plataforma: registro de clínicas y cuenta de plataforma

- **Estado:** ✅ Decisiones aprobadas el 2026-12-28, salvo los textos legales (P16, ⚖️ pendiente). 📝 Sin implementar.
- **Responsable:** Jorge Flores.
- **Origen:** `documentacion/backlog-plataforma.md`, revisado el 2026-12-28 y repartido en estos planes (queda en el historial de git).
- **Reemplaza:** la decisión provisional **C15** de la multi-clínica ("crear clínicas por configuración al arrancar, sin pantalla").
- **Flujo de trabajo:** una fase por commit, cada una con sus pruebas. Al terminar todas, lo vigente pasa a [`../estructura-base.md`](../estructura-base.md), [`../endpoints-api.md`](../endpoints-api.md) y [`../pruebas.md`](../pruebas.md), y se borra esta carpeta.

## Objetivo

Que ClinicApp salga a producción con el flujo definitivo para sumar clínicas, sin crearlas a mano en el servidor:

1. Una clínica nueva **solicita** su alta desde un formulario público.
2. VALO, el dueño de la plataforma, **revisa y aprueba** la solicitud desde la plataforma (`plataforma.midominio.com`).
3. Al aprobarla, la clínica se crea completa y su administrador recibe un **enlace por correo** para elegir su contraseña.
4. Desde ahí, el administrador crea a su personal como ya se hace hoy.

El servidor de producción ya no lleva variables para crear clínicas ni administradores. Lleva una sola, `SEED_PLATFORM_EMAIL`, para la primera cuenta de plataforma.

## El flujo

```
Cliente                         ClinicApp                              VALO (plataforma)
───────                         ─────────                              ─────────────────
1. Acepta los términos y llena
   "Registrar mi clínica"      ─► solicitud "sin verificar" y
                                  enlace de verificación (72 h)
2. Abre el enlace              ─► la solicitud pasa a "pendiente"   ─► 3. Recibe un aviso por correo
                                                                       4. La aprueba en la plataforma
                                                                          (puede corregir el nombre
                                                                          o el código)
                                ◄─ crea la clínica (InstitutionProvisioning)
                                   y la ficha de admin
5. Recibe "Tu clínica está lista"
   con el enlace (72 h)
6. Entra y crea a su personal
```

**Los otros finales de una solicitud:**
- **Sin verificar a las 72 horas:** pasa sola a "vencida", con el motivo "El cliente no confirmó su correo".
- **Rechazada:** el cliente recibe un correo con el motivo.
- **Cerrada:** VALO la cierra sin decidir, con "Sin respuesta del cliente", "Duplicada" u "Otro".
- **Ninguna se borra.**
- **Si el admin ya tenía cuenta** (trabaja en otra clínica), solo se le agrega la ficha de admin en la clínica nueva y recibe "Te agregaron a [clínica]".

## Decisiones aprobadas

| # | Decisión | Qué se hace |
|---|---|---|
| P1 | Quién crea una clínica | Solicitud pública con aprobación de VALO. |
| P2 | El formulario | **Obligatorios:** nombre de la clínica, código propuesto, ciudad, teléfono, y nombres, apellidos y correo del admin. **Por defecto:** zona horaria (`America/Guayaquil` o `America/Galapagos`). **Opcionales:** RUC (13 dígitos, solo se valida el formato) y un mensaje. **Además:** la aceptación de los textos legales vigentes. |
| P3 | Verificar el correo | El enlace y la solicitud sin verificar duran lo mismo: **72 horas**. Al vencer, la solicitud pasa a "vencida". Mientras está "sin verificar", volver a enviar con el mismo correo actualiza esa solicitud y reenvía el enlace. |
| P4 | El código de la clínica (`slug`) | No es un dominio y no toca el DNS: es el código para "Solicitar acceso". **Es único** (índice en `institutions.slug`). No se revela en público si está libre; se comprueba al aprobar, y VALO elige otro si hace falta (`409`). Reservados: `admin`, `api`, `app`, `demo`, `login`, `plataforma`, `prueba`, `soporte`, `valo` y `www`. |
| P5 | La cuenta de plataforma | Una fila en `users` (el mismo login, contraseña y recuperación) y otra en `platform_admins`. **No tiene rol de clínica y no puede ser personal de ninguna clínica**, con controles en la invitación del personal, en la aprobación y en la invitación de cuentas de plataforma (PL-01). **El soporte dentro de una clínica** se da con otra cuenta, con otro correo, que el admin de la clínica invita como a cualquier usuario. |
| P6 | La primera cuenta de plataforma | `SEED_PLATFORM_EMAIL`: la API la crea sin contraseña y le envía el enlace para elegirla. Ninguna contraseña en el `.env`. Las demás las invita una cuenta de plataforma. |
| P7 | Dónde vive | **En su propio subdominio**, `plataforma.midominio.com`: un segundo punto de entrada del front, la misma API, y nginx separa las rutas y marca cada pedido con `X-ClinicApp-Surface` (PL-01). Se puede **apagar** desactivando su bloque de nginx; los certificados de las dos direcciones se renuevan siempre (`documentacion/proceso-despliegue-back.md` § 10). |
| P8 | Segundo factor | Obligatorio para las cuentas de plataforma: TOTP y 10 códigos de respaldo (PL-02). |
| P9 | Desactivar una clínica | Con motivo. Se cierran las sesiones de su personal en esa clínica (las de otras clínicas siguen). Los datos no se borran (C13). |
| P10 | Sin clínica fantasma | Las 32 migraciones se reemplazan por **una sola migración inicial**. Una base nueva no tiene ninguna clínica (PL-00). |
| P11 | Las variables de seed | Se eliminan `SEED_INSTITUTION_*`, `SEED_ADMIN_*`, la copia única del WhatsApp del `.env` (`ChannelSettingsImport`) y sus `WHATSAPP_*`, salvo `WHATSAPP_API_VERSION` y el modo `log` (PL-05). Las cuentas de desarrollo se revisan aparte. |
| P12 | Los correos de la plataforma | Una cola propia (`platform_emails`). **Se editan desde la plataforma**, con sus variables obligatorias, vista previa, prueba e histórico de versiones; se puede volver a una versión anterior o al original (PL-01). |
| P13 | Abuso del formulario | 5 envíos por hora por IP, una solicitud abierta por correo, el enlace como máximo cada 10 minutos y 5 veces al día al mismo correo, un campo trampa, la misma respuesta siempre y la aprobación de VALO. Sin captcha al principio (PL-04). |
| P13b | Una cuenta de plataforma no se crea su propia clínica | La IP de la solicitud se compara con las IP recientes de las cuentas de plataforma. Si coincide, la solicitud queda **marcada**, y la cuenta de plataforma de esa IP **no la puede aprobar** (PL-04). |
| P14 | Qué se guarda | Ninguna solicitud se borra: termina "vencida", "rechazada" o "cerrada", con su motivo. Se borra solo el token de verificación. |
| P15 | Registro de acciones | `platform_audit`: quién, qué, sobre qué, cuándo y el motivo. No se borra. |
| P16 | Textos legales ⚖️ | **Aprobado:** el histórico de versiones en HTML (`legal_documents`), cada aceptación con su versión (`legal_acceptances`), el HTML limpio, y el aviso por correo a los admins de cada clínica en cada versión nueva. **Pendiente de la asesoría legal:** el contenido, y si una versión nueva solo se avisa (aceptación tácita) o se pide aceptar. Bloquea la salida a producción (PL-03). |
| P17 | El cobro a las clínicas | Fuera de este plan. |

## Fases

| Fase | Plan | Necesita |
|---|---|---|
| **PL-00** | [`PL-00-migracion-inicial.md`](./PL-00-migracion-inicial.md): una sola migración, sin `DemoId` | — |
| **PL-01** | [`PL-01-cuenta-y-sesion.md`](./PL-01-cuenta-y-sesion.md): la cuenta y la sesión de plataforma, la separación por dirección y los correos de la plataforma | PL-00 |
| **PL-02** | [`PL-02-segundo-factor.md`](./PL-02-segundo-factor.md): TOTP y códigos de respaldo | PL-01 |
| **PL-03** | [`PL-03-textos-legales.md`](./PL-03-textos-legales.md): versiones, aceptaciones y avisos ⚖️ | PL-01 |
| **PL-04** | [`PL-04-solicitudes-de-clinica.md`](./PL-04-solicitudes-de-clinica.md): el formulario público, la verificación y la aprobación | PL-01, PL-03 |
| **PL-05** | [`PL-05-gestion-de-clinicas.md`](./PL-05-gestion-de-clinicas.md): la lista, desactivar y reactivar, el registro de acciones y quitar el seed | PL-01 |
| Front | [`front/docs/planes-implementacion/16-plataforma.md`](../../../front/docs/planes-implementacion/16-plataforma.md): las pantallas públicas y la plataforma | PL-01 a PL-05 |
| Docs | Al cerrar: las guías de despliegue (`documentacion/proceso-despliegue-prod.md` y `proceso-despliegue-back.md`), `back/.env.example`, `estructura-base.md`, `endpoints-api.md`, `pruebas.md`, `arquitectura-frontend.md` y el backlog | Todas |

**Requisitos para salir a producción, fuera de estas fases:**
- **El plan 15 del front** (la pantalla de mensajería de cada clínica). Sin él, una clínica no puede configurar su WhatsApp ni su correo propio, porque desde PL-05 ya no existe la copia desde el `.env`.
- **Los textos legales** de P16, con la asesoría legal.

## Lo que se reutiliza

| Pieza | Para qué |
|---|---|
| `InstitutionProvisioning.CreateAsync` | Crear la clínica completa al aprobar (y la de desarrollo y la de las pruebas en PL-00). |
| `institutions.active` y `SessionInstitutions` | Desactivar una clínica: el login ya no deja entrar. |
| `users` y `staff_members` (cuentas globales) | El admin con cuenta existente; la cuenta de plataforma. |
| `AccountTokens.CreatePasswordLinkAsync` | Las invitaciones del admin de la clínica y de las cuentas de plataforma. |
| El correo de la plataforma (MC-04 D4) | Los correos que salen antes de que exista una clínica. |
| `TemplateRenderer` y sus reglas (MSG-02) | Editar los correos de la plataforma. |
| `RateLimits` | Los límites del formulario público. |
| `SecretProtector` (Data Protection) | Cifrar el secreto TOTP (PL-02) y la clave de los hashes de IP (PL-04). |

## Fuera de este plan

- **Cómo se prueba en desarrollo sin seed (P11).** Hoy la API crea sola, en desarrollo, 5 cuentas, la "Clínica prueba", 3 profesionales y 3 consultorios, y las pruebas E2E dependen de eso. Se decide aparte si pasa a un script del desarrollador. Mientras tanto siguen igual; PL-00 solo los adapta a una base sin clínica, y PL-01 suma una cuenta de plataforma de desarrollo.
- **Un "acceso de soporte"** en el que la plataforma entra a una clínica por un tiempo, con permiso de su admin.
- **El cobro a las clínicas** (ítem 20.2 del backlog).
- **Una dirección web propia por clínica** (ítem 20.5). Necesitaría un registro DNS comodín y un certificado comodín, una sola vez.
- **Borrar una clínica.** Solo se desactiva (C13).
- **La importación de los 820 pacientes** (ítem 17): va a una clínica creada con este flujo.
