# Backlog — ClinicApp

Mejoras y funcionalidades pendientes del sistema del grupo odontológico, a nivel de producto. Cada ítem se agrega aquí antes de implementarse y se elimina al completarse: su detalle queda en [`arquitectura-frontend.md`](../documentacion/arquitectura-frontend.md), los pendientes de backend en [`back/backlog-desgloce.md`](../back/backlog-desgloce.md) y la versión anterior de este archivo en el historial de git.

Prioridades: **Alta** / **Media** / **Baja**. Estados: **Pendiente** / **En progreso** / **Por decidir** (espera una respuesta o un dato de la clínica).

Los números de ítem se conservan aunque se eliminen los completados, para no romper las referencias en otros documentos y en el código ("ítem 8 del backlog"). Un ítem nuevo toma el número siguiente al último usado.

## Resumen

| # | Ítem | Estado | Prioridad | Responsable |
|---|---|---|---|---|
| 8 | Cobranza, pagos y facturación (etapa B) | Por decidir | Alta | Josue Cevallos |
| 14 | Mensajería por WhatsApp: la cuenta de Meta de cada clínica | Por decidir | Media | Jorge Flores |
| 15 | Pantalla de mensajería de cada clínica (plan 15) | Pendiente | Media | Jorge Flores |
| 16 | Selector de sede en las pantallas (MC-02) | Pendiente | Media | Jorge Flores |
| 17 | Importación de los 820 pacientes de la clínica | Por decidir | Alta | Jorge Flores |
| 18 | Historia clínica: lo que falta del formulario en papel | Por decidir | Media | — |
| 19 | Detalles pendientes entre el front y la API (plan 12) | Pendiente | Baja | Jorge Flores |
| 20 | Plataforma para varias clínicas: lo que quedó para después | Por decidir | Baja | — |
| 21 | Alta de clínicas y plataforma | Pendiente | Alta | Jorge Flores |

**Completados y retirados:**
- **2. Perfil de la institución** (2026-11-24): página `/perfil-institucion` con nombre, subtítulo, logo, datos legales y de contacto, y sedes con sus horarios.
- **4. Gestión integral de pacientes** (2026-11-24): alta, edición, baja lógica y reactivación, búsqueda en el servidor, ficha con citas, tratamientos, finanzas y documentos, contacto de emergencia, seguro, consentimiento y notificaciones.
- **12 y 13. Historia clínica** según el formulario del consultorio y su simplificación (ver [`README.md`](./README.md)).

---

## 8. Cobranza, pagos y facturación (etapa B)

- **Estado:** Por decidir
- **Prioridad:** Alta
- **Responsable:** Josue Cevallos

**Ya está hecho (etapa A):**
- el precio de cada tratamiento realizado;
- registrar y anular pagos;
- la cartera con lo pagado y lo pendiente;
- el resumen por paciente y por tratamiento.

**Lo que falta** depende del tipo de financiamiento que use la clínica. Hasta definirlo, el front no muestra vencimientos, mora, seguros ni factura, y la API responde esos campos en 0 o vacíos:
- **Cuotas y convenios:** plan de pagos con fechas; con ellas, el total vencido, el próximo vencimiento y los días de mora.
- **Seguros:** cobertura de la aseguradora, copago y reclamos.
- **Facturación electrónica (SRI):** proveedor o firma electrónica, o integración con el sistema que ya use la clínica.
- **Presupuestos:** cotización antes de empezar un tratamiento.
- **Recordatorios de pago y seguimiento de mora.**
- **Ingresos reales en los reportes:** por profesional y por procedimiento, desde los pagos. Hoy el reporte de tratamientos muestra un ingreso estimado (precio × realizados).

**Para empezar, hay que preguntarle a la clínica:**
1. ¿Los pacientes pagan en cuotas o con un plan de pagos? ¿Quién fija las fechas y cada cuánto?
2. ¿Trabajan con aseguradoras? ¿La clínica le cobra a la aseguradora o el paciente paga y luego reclama?
3. ¿Ya facturan con otro sistema o quieren hacerlo desde ClinicApp?

## 14. Mensajería por WhatsApp: la cuenta de Meta de cada clínica

- **Estado:** Por decidir (hecho en la app; falta la cuenta de Meta de la clínica)
- **Prioridad:** Media
- **Responsable:** Jorge Flores

Decidido el 2026-11-23: el canal de mensajes es la **API de WhatsApp**, para las confirmaciones y los recordatorios de citas, con el correo como respaldo. El servicio de mensajería está hecho y probado:
- MSG-01: cola única y correo;
- MSG-02: plantillas por tipo y canal;
- MSG-03: WhatsApp con contingencia por correo;
- MC-04: **cada clínica** tiene su propio número de WhatsApp y su propio correo de envío, guardados cifrados.

Detalle en [`back/docs/endpoints-api.md`](../back/docs/endpoints-api.md) § 12.

**Lo que falta:** que cada clínica cree su cuenta (WhatsApp Business Platform) y registre las 4 plantillas en Meta (pasos en [`documentacion/proceso-despliegue-prod.md`](../documentacion/proceso-despliegue-prod.md) § 3.3). Después se cargan sus datos en la pantalla del ítem 15. Mientras no se carguen, esa clínica envía sus mensajes solo por correo.

Los mensajes a proveedores quedan fuera.

## 15. Pantalla de mensajería de cada clínica (plan 15)

- **Estado:** Pendiente
- **Prioridad:** Media
- **Responsable:** Jorge Flores

Una pantalla en **Administración → Mensajería** donde el admin de cada clínica configura y prueba su correo (el de la plataforma, uno propio por SMTP o apagado) y su WhatsApp. El back ya está hecho (MC-04). Mientras no exista la pantalla:
- cada clínica usa el correo de la plataforma;
- el WhatsApp que ya estaba configurado en el servidor quedó en la primera clínica;
- para configurar otra clínica se usa la API con la sesión de su admin.

Plan: [`front/docs/planes-implementacion/15-mensajeria-por-clinica.md`](../front/docs/planes-implementacion/15-mensajeria-por-clinica.md). No espera nada de la clínica: es lo único de este backlog que se puede hacer ya.

## 16. Selector de sede en las pantallas (MC-02)

- **Estado:** Pendiente
- **Prioridad:** Media
- **Responsable:** Jorge Flores

Para las clínicas con más de una sede. El back ya guarda la sede en cada dato, y el selector del front ya existe (`front/src/modules/institution/components/branch-select.tsx`, con las sedes que puede ver cada persona). Falta ponerlo en:
- la agenda;
- el inventario: movimientos, mínimo por sede y stock de cada sede;
- las órdenes de compra;
- la esterilización;
- los cobros;
- los consultorios, en Administración;
- el filtro de los reportes.

Mientras tanto, el back usa la sede principal (o la primera que la persona puede ver). Detalle en [`back/backlog.md`](../back/backlog.md) § Multi-clínica.

## 17. Importación de los 820 pacientes de la clínica

- **Estado:** Por decidir
- **Prioridad:** Alta
- **Responsable:** Jorge Flores

La clínica entregó su base de pacientes (820, en un archivo con datos reales que no entra al repositorio). Se importa una sola vez, con un comando propio que limpia los datos y marca a los incompletos como "datos por completar". Todavía no existe el comando.

Espera las respuestas 1 a 4 de [`documentacion/decisiones-backend.md`](../documentacion/decisiones-backend.md) § 5:
1. ¿El número de ficha se conserva como N.° de historia clínica?
2. ¿Los nombres cortados y las cédulas de relleno se importan como están o se revisan antes?
3. ¿La especialidad y las observaciones van a las notas del paciente?
4. ¿El segundo teléfono necesita su propio campo?

## 18. Historia clínica: lo que falta del formulario en papel

- **Estado:** Por decidir
- **Prioridad:** Media
- **Responsable:** —

Casi todo el formulario en papel del consultorio ya está en la app. Quedan 5 elementos y 6 preguntas a la clínica, numerados en [`backlog_HC.md`](./backlog_HC.md):
1. Firmas;
2. Objetivos de control (placa, sangrado y PS residual);
3. Nivel de inserción en cada sitio del periodontograma;
4. Fila "Signo" del periodontograma;
5. Pronóstico por pieza.

## 19. Detalles pendientes entre el front y la API (plan 12)

- **Estado:** Pendiente
- **Prioridad:** Baja
- **Responsable:** Jorge Flores

Lo que queda del plan 12 ([`front/docs/planes-implementacion/12-campos-sin-conectar.md`](../front/docs/planes-implementacion/12-campos-sin-conectar.md)); el resto ya está hecho:
1. **Última visita del paciente (2.1):** la API no la calcula; el front la calcula con las citas y la historia, solo para admin y médico. Calcularla en el back desde las atenciones.
2. **Horas de la agenda (4.1):** se muestran en la zona horaria del navegador, no en la de la clínica. Bajo riesgo mientras todos los equipos estén en la misma zona.
3. **Tipos del historial de mensajes (4.3):** `GET /messaging/messages` no publica su forma en el OpenAPI y el front la declara a mano.
4. **Parámetros de más en el OpenAPI (4.4):** `SafePage` y `SafePageSize` aparecen como parámetros de las listas.

## 20. Plataforma para varias clínicas: lo que quedó para después

- **Estado:** Por decidir
- **Prioridad:** Baja
- **Responsable:** —

Ideas para cuando ClinicApp tenga varias clínicas en uso. Detalle en [`back/backlog.md`](../back/backlog.md) § Multi-clínica:
1. ~~**El rol de plataforma**~~: pasó al ítem 21.
2. **El cobro a las clínicas por usar ClinicApp** (suscripción), distinto de los pagos de los pacientes.
3. **Transferencias de stock entre sedes.**
4. **"Mi agenda en todas mis clínicas"** para el médico que trabaja en varias.
5. **Una dirección web propia por clínica**, con su logo en el login.
6. **WhatsApp con un clic** (VALO como *Tech Provider* de Meta).
7. **Quitarle "Inventario" a la recepción:** decidir si el rol de sistema Recepción lo pierde.

## 21. Alta de clínicas y plataforma

- **Estado:** Pendiente (decisiones aprobadas el 2026-12-28 y ajustadas el 2027-01-02 para salir sin correo; los textos legales esperan la asesoría legal)
- **Prioridad:** Alta: es lo que permite salir a producción sin crear clínicas a mano en el servidor
- **Responsable:** Jorge Flores

VALO crea cada clínica desde la plataforma (`plataforma.midominio.com`) y le copia al admin un enlace de activación de 72 horas, para que elija su contraseña. Todavía no hay correo, así que todos los enlaces se copian y se envían a mano. Incluye:
- la cuenta de plataforma con segundo factor (una app autenticadora) y su primer ingreso con un comando en el servidor;
- los textos legales con su histórico;
- desactivar y reactivar clínicas;
- el registro de acciones;
- una sola migración inicial, sin clínica fantasma;
- quitar las variables de seed.

**En pausa hasta que haya un servicio de correo:** el formulario público "Registrar mi clínica" con su aprobación (PL-04) y los correos editables de la plataforma.

**Planes:**
- back: [`back/docs/plataforma/`](../back/docs/plataforma/README.md), de PL-00 a PL-05;
- front: [`front/docs/planes-implementacion/16-plataforma.md`](../front/docs/planes-implementacion/16-plataforma.md).

**Para salir a producción también hacen falta:**
- el ítem 15 (la pantalla de mensajería de cada clínica);
- los textos de los términos de uso y de la política de privacidad, escritos con la asesoría legal.

---

## Notas

- Este backlog es de alto nivel: el diseño de cada ítem se discute al tomarlo.
- Los pendientes técnicos del back, por módulo, están en [`back/backlog-desgloce.md`](../back/backlog-desgloce.md) y [`back/backlog.md`](../back/backlog.md).
