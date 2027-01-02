# Plataforma: alta de clínicas y cuenta de plataforma

- **Estado:** ✅ Decisiones aprobadas el 2026-12-28 y ajustadas el 2027-01-02 para **salir sin correo** (P18), salvo el contenido de los textos legales (P16, ⚖️ pendiente). **Hechas PL-00 a PL-03** (2027-01-02); sigue PL-05.
- **Responsable:** Jorge Flores.
- **Origen:** `documentacion/backlog-plataforma.md`, revisado el 2026-12-28 y repartido en estos planes (queda en el historial de git).
- **Reemplaza:** la decisión provisional **C15** de la multi-clínica ("crear clínicas por configuración al arrancar, sin pantalla").
- **Flujo de trabajo:** una fase por commit, cada una con sus pruebas. Al terminar todas, lo vigente pasa a [`../estructura-base.md`](../estructura-base.md), [`../endpoints-api.md`](../endpoints-api.md) y [`../pruebas.md`](../pruebas.md), y se borra esta carpeta (salvo PL-04, en pausa, que se mueve a `back/docs/` hasta retomarse).

## Objetivo

Que ClinicApp salga a producción con un flujo definitivo para sumar clínicas, sin crearlas a mano en el servidor y **sin depender del correo**, que todavía no existe:

1. VALO, el dueño de la plataforma, **crea la clínica** desde la plataforma (`plataforma.midominio.com`), con los datos de su administrador.
2. La plataforma le muestra un **enlace de activación** de un solo uso (72 horas), que VALO copia y le manda al cliente por WhatsApp o como prefiera.
3. Con ese enlace, el administrador **elige su propia contraseña**. Nadie de VALO la conoce.
4. Desde ahí, el administrador crea a su personal como ya se hace hoy, también con enlaces para copiar.

El servidor de producción ya no lleva variables para crear clínicas ni administradores. La primera cuenta de plataforma se crea con un **comando en el servidor** que imprime su enlace en la terminal.

## El flujo

```
Cliente                         ClinicApp                              VALO (plataforma)
───────                         ─────────                              ─────────────────
                                                                       1. "Crear clínica": nombre,
                                                                          código, zona horaria y los
                                                                          datos del admin
                                ◄─ crea la clínica (InstitutionProvisioning),
                                   la cuenta del admin sin contraseña
                                   y su ficha de admin
                                ─► devuelve el enlace de activación ─► 2. Copia el enlace y se lo
                                   (72 h, un solo uso)                    manda al cliente
3. Abre el enlace y elige
   su contraseña
4. Entra y crea a su personal
```

- **Si el admin ya tenía cuenta** (trabaja en otra clínica), solo se le agrega la ficha de admin en la clínica nueva. No hay enlace: entra con su contraseña de siempre y elige la clínica.
- **Si el enlace vence o se pierde,** VALO genera otro desde el resumen de la clínica. El anterior deja de valer.
- **Si el admin olvida su contraseña,** VALO le genera un enlace nuevo desde la plataforma. El personal lo recupera con su admin ("Restablecer acceso", que ya existe).

## Decisiones aprobadas

| # | Decisión | Qué se hace |
|---|---|---|
| P1 | Quién crea una clínica | **VALO, desde la plataforma** (P18). La solicitud pública con aprobación queda en pausa hasta que haya correo (PL-04). |
| P2 | Los datos de una clínica nueva | **Obligatorios:** nombre de la clínica, código, y nombres, apellidos y correo del admin. **Por defecto:** zona horaria (`America/Guayaquil` o `America/Galapagos`). **Opcionales:** RUC (13 dígitos, solo se valida el formato) y teléfono. El resto lo completa la clínica en "Perfil de la institución". |
| P3 | El enlace de activación | Vale **72 horas** y un solo uso (`Auth:InvitationHours`, como las invitaciones del personal). |
| P4 | El código de la clínica (`slug`) | No es un dominio y no toca el DNS: es el código para "Solicitar acceso". **Es único** (índice en `institutions.slug`); si está ocupado, `409` y VALO elige otro. Reservados: `admin`, `api`, `app`, `demo`, `login`, `plataforma`, `prueba`, `soporte`, `valo` y `www`. |
| P5 | La cuenta de plataforma | Una fila en `users` (el mismo login y contraseña) y otra en `platform_admins`. **No tiene rol de clínica y no puede ser personal de ninguna clínica**, con controles en la invitación del personal, en la creación de clínicas y en la invitación de cuentas de plataforma (PL-01). **El soporte dentro de una clínica** se da con otra cuenta, con otro correo, que el admin de la clínica invita como a cualquier usuario. |
| P6 | La primera cuenta de plataforma | Un **comando en el servidor** (`platform-admin create`) la crea sin contraseña e imprime su enlace en la terminal, sin guardarlo en el log. Ninguna contraseña en el `.env`. Las demás las invita una cuenta de plataforma (PL-01). |
| P7 | Dónde vive | **En su propio subdominio**, `plataforma.midominio.com`: un segundo punto de entrada del front, la misma API, y nginx separa las rutas y marca cada pedido con `X-ClinicApp-Surface` (PL-01). Se puede **apagar** desactivando su bloque de nginx; los certificados de las dos direcciones se renuevan siempre (`documentacion/proceso-despliegue-back.md` § 10). |
| P8 | Segundo factor | Obligatorio para las cuentas de plataforma: TOTP con una app autenticadora y 10 códigos de respaldo (PL-02). No usa correo ni ningún servicio externo. |
| P9 | Desactivar una clínica | Con motivo. Se cierran las sesiones de su personal en esa clínica (las de otras clínicas siguen). Los datos no se borran (C13). |
| P10 | Sin clínica fantasma | Las 32 migraciones se reemplazan por **una sola migración inicial**. Una base nueva no tiene ninguna clínica (PL-00). |
| P11 | Las variables de seed | Se eliminan `SEED_INSTITUTION_*`, `SEED_ADMIN_*`, la copia única del WhatsApp del `.env` (`ChannelSettingsImport`) y sus `WHATSAPP_*`, salvo `WHATSAPP_API_VERSION` y el modo `log` (PL-05). Las cuentas de desarrollo se revisan aparte. |
| P12 | Los correos de la plataforma | ⏸ **En pausa** (P18): la cola propia y los textos editables con versiones se hacen al retomar PL-04. |
| P13, P13b, P14 | Las barreras del formulario público, la marca por IP y qué se guarda de cada solicitud | ⏸ **En pausa** con PL-04. |
| P15 | Registro de acciones | `platform_audit`: quién, qué, sobre qué, cuándo y el motivo. No se borra. |
| P16 | Textos legales ⚖️ | **Aprobado:** el histórico de versiones en HTML (`legal_documents`), cada aceptación con su versión (`legal_acceptances`), el HTML limpio y el aviso dentro de la app. **El admin de una clínica acepta los textos la primera vez que entra.** El aviso por correo queda en pausa (P18). **Pendiente de la asesoría legal:** el contenido, y si una versión nueva solo se avisa (aceptación tácita) o se pide aceptar. Bloquea la salida a producción (PL-03). |
| P17 | El cobro a las clínicas | Fuera de este plan. |
| P18 | **Salir sin correo** (2027-01-02) | Todavía no hay un servicio de envío. Todo lo que hoy saldría por correo se resuelve con **enlaces de un solo uso que se copian**: la activación del admin, la invitación de una cuenta de plataforma y los restablecimientos de contraseña. "Recuperar contraseña" se oculta en los dos logins mientras el correo de la plataforma no esté configurado. Al activar un SMTP (por ejemplo Brevo, con el dominio que ya tienen) se retoman P12 y PL-04 sin rehacer nada. |

## Fases

| Fase | Plan | Necesita |
|---|---|---|
| ✅ **PL-00** | [`PL-00-migracion-inicial.md`](./PL-00-migracion-inicial.md): una sola migración, sin `DemoId`. **Hecha el 2027-01-02.** | — |
| ✅ **PL-01** | [`PL-01-cuenta-y-sesion.md`](./PL-01-cuenta-y-sesion.md): la cuenta y la sesión de plataforma, la separación por dirección, el comando del servidor y los enlaces para copiar. **Hecha el 2027-01-02.** | PL-00 |
| ✅ **PL-02** | [`PL-02-segundo-factor.md`](./PL-02-segundo-factor.md): TOTP y códigos de respaldo. **Hecha el 2027-01-02.** | PL-01 |
| ✅ **PL-03** | [`PL-03-textos-legales.md`](./PL-03-textos-legales.md): versiones, aceptaciones y avisos en la app. **Hecha el 2027-01-02.** ⚖️ El contenido, pendiente de la asesoría legal. | PL-01 |
| **PL-05** | [`PL-05-gestion-de-clinicas.md`](./PL-05-gestion-de-clinicas.md): crear clínicas, la lista, desactivar y reactivar, el enlace del admin, el registro de acciones y quitar el seed | PL-01 |
| ⏸ **PL-04** | [`PL-04-solicitudes-de-clinica.md`](./PL-04-solicitudes-de-clinica.md): el formulario público, la verificación por correo y la aprobación. **En pausa** hasta que haya correo (P18). | Correo, PL-01, PL-03, PL-05 |
| Front | [`front/docs/planes-implementacion/16-plataforma.md`](../../../front/docs/planes-implementacion/16-plataforma.md): la plataforma y el aviso legal en la app | PL-01, PL-02, PL-03, PL-05 |
| Docs | Al cerrar: las guías de despliegue (`documentacion/proceso-despliegue-prod.md` y `proceso-despliegue-back.md`), `back/.env.example`, `estructura-base.md`, `endpoints-api.md`, `pruebas.md`, `arquitectura-frontend.md` y el backlog | Todas, salvo PL-04 |

**Requisitos para salir a producción, fuera de estas fases:**
- **El plan 15 del front** (la pantalla de mensajería de cada clínica). Sin él, una clínica no puede configurar su WhatsApp ni su correo propio, porque desde PL-05 ya no existe la copia desde el `.env`.
- **Los textos legales** de P16, con la asesoría legal.

## Lo que se reutiliza

| Pieza | Para qué |
|---|---|
| `InstitutionProvisioning.CreateAsync` | Crear la clínica completa desde la plataforma (y la de desarrollo y la de las pruebas en PL-00). |
| `institutions.active` y `SessionInstitutions` | Desactivar una clínica: el login ya no deja entrar. |
| `users` y `staff_members` (cuentas globales) | El admin con cuenta existente; la cuenta de plataforma. |
| `AccountTokens.CreatePasswordLinkAsync` | Todos los enlaces: la activación del admin, la invitación de una cuenta de plataforma y los restablecimientos. |
| `PasswordLinkDialog` del front | Mostrar y copiar el enlace, como ya se hace con el personal. |
| `SecretProtector` (Data Protection) | Cifrar el secreto TOTP (PL-02). |

## Fuera de este plan

- **Cómo se prueba en desarrollo sin seed (P11).** Hoy la API crea sola, en desarrollo, 5 cuentas, la "Clínica prueba", 3 profesionales y 3 consultorios, y las pruebas E2E dependen de eso. Se decide aparte si pasa a un script del desarrollador. Mientras tanto siguen igual; PL-00 solo los adapta a una base sin clínica, y PL-01 suma una cuenta de plataforma de desarrollo.
- **El correo de la plataforma** (el servicio SMTP y sus registros SPF, DKIM y DMARC en el DNS). Al tenerlo se retoman P12 y PL-04.
- **Un "acceso de soporte"** en el que la plataforma entra a una clínica por un tiempo, con permiso de su admin.
- **El cobro a las clínicas** (ítem 20.2 del backlog).
- **Una dirección web propia por clínica** (ítem 20.5). Necesitaría un registro DNS comodín y un certificado comodín, una sola vez.
- **Borrar una clínica.** Solo se desactiva (C13).
- **La importación de los 820 pacientes** (ítem 17): va a una clínica creada desde la plataforma.
