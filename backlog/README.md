# Backlog

Todo lo pendiente a nivel de producto, en un solo lugar:

| Archivo | Qué tiene |
|---|---|
| [`backlog.md`](./backlog.md) | Todos los pendientes de producto, numerados y en orden, con estado, prioridad y responsable. Empieza con una tabla de resumen. |
| [`backlog_HC.md`](./backlog_HC.md) | El detalle del ítem 18: lo que falta de la historia clínica según el formulario en papel del consultorio (5 elementos) y lo que hay que confirmar con la clínica (6 preguntas). |

Cada ítem se borra cuando queda implementado: su detalle pasa a [`documentacion/arquitectura-frontend.md`](../documentacion/arquitectura-frontend.md) y la versión anterior queda en el historial de git.

## Dónde están los demás pendientes

- **Backend, por módulo:** [`back/backlog-desgloce.md`](../back/backlog-desgloce.md) (orden y responsable) y [`back/backlog.md`](../back/backlog.md) (detalle por endpoint).
- **Planes del front que conectan con la API:** [`front/docs/planes-implementacion/`](../front/docs/planes-implementacion/README.md). Siguen abiertos el plan 12 (sus restos son el ítem 19) y el plan 15 (ítem 15).

## Planes de implementación de pantallas

Cuando se diseña una pantalla nueva, su plan (qué cambia, cómo se implementa y cómo se valida) va en esta carpeta, un `.md` por sección, y se borra al terminar. Hoy no hay ninguno en curso: el único plan de pantalla abierto, la mensajería de cada clínica, está con los planes del front porque es parte de la multi-clínica.

Planes completados (detalle en `arquitectura-frontend.md` § Historia clínica odontológica):
- **Ítem 13, simplificación de la historia clínica:** historia editable, atenciones inmutables con notas aclaratorias, tratamientos realizados con costo y exportación.
- **Ítem 12, historia clínica según el formulario del consultorio:** antecedentes y alertas, "Registrar atención" por pasos, plan por fases, exámenes solicitados e índices periodontales.
