# PL-03: los textos legales, sus versiones y sus avisos

- **Estado:** 📝 Sin implementar. ⚖️ **Pendiente de la asesoría legal:** el contenido de los textos y el punto de § 4. El resto de P16 está aprobado (2026-12-28).
- **Responsable:** Jorge Flores.
- **Depende de:** PL-01.
- **Requisito para salir a producción:** sin un texto publicado, el formulario de registro no se puede enviar.

## Objetivo

Guardar los términos de uso y la política de privacidad con todo su histórico, y registrar quién aceptó qué versión y a quién se le avisó de cada cambio.

Según la LOPDP, la clínica es la responsable de los datos de sus pacientes y VALO la encargada del tratamiento, así que hace falta el acuerdo entre las dos. **El texto lo escribe VALO con su asesoría legal; la app solo lo guarda, lo muestra y registra las aceptaciones.**

## 1. Datos

**`legal_documents`**, una fila por versión:

| Columna | Notas |
|---|---|
| `id` | |
| `kind` | `terminos_uso` o `politica_privacidad` (`CHECK`). Más adelante, el acuerdo de encargo de tratamiento. |
| `version` | Texto libre, por ejemplo `1.0` o `2027-01`. Único por tipo. |
| `title`, `content_html` | El texto en HTML, ya limpio (§ 3). |
| `change_summary` | El resumen de los cambios respecto de la versión anterior. Va en el correo de aviso. Vacío en la primera. |
| `effective_from` | Desde cuándo rige |
| `notice_mode` | ⚖️ `solo_aviso` o `requiere_aceptacion` (§ 4) |
| `status` | `borrador`, `publicada` o `reemplazada`. Una versión publicada ya no se edita. |
| `created_at`, `updated_at`, `published_at`, `published_by_user_id` | |

**`legal_acceptances`**, quién aceptó qué versión:

| Columna | Notas |
|---|---|
| `id`, `document_id` | |
| `clinic_request_id` null | Al enviar una solicitud de clínica (PL-04) |
| `user_id` null, `institution_id` null | El admin de una clínica que acepta una versión nueva |
| `accepted_at` | |

**`legal_notifications`**, a quién se le avisó de una versión nueva:

| Columna | Notas |
|---|---|
| `id`, `document_id`, `user_id`, `institution_id` | |
| `platform_email_id` null | El correo del aviso, con su estado de envío |
| `seen_at` null | Cuándo cerró el aviso en la app |
| `created_at` | |

## 2. Endpoints

**Públicos:**

| Endpoint | Qué hace |
|---|---|
| `GET /api/legal/current` | La versión publicada y vigente de cada tipo: `id`, `kind`, `version`, `title`, `contentHtml` y `effectiveFrom`. Si falta alguna, el formulario de registro no se puede enviar. |

**De plataforma (`[RequirePlatform]`):**

| Endpoint | Qué hace |
|---|---|
| `GET /api/platform/legal-documents` | Todas las versiones de cada tipo, con quién y cuándo las publicó, y cuántos admins vieron el aviso. |
| `POST /api/platform/legal-documents` | Un borrador nuevo: `{ kind, version, title, contentHtml, changeSummary, effectiveFrom, noticeMode }`. Puede partir de una copia de la versión vigente. |
| `PUT /api/platform/legal-documents/{id}` | Editar un borrador. `409` si ya está publicado. |
| `POST /api/platform/legal-documents/{id}/preview` | El HTML como se va a ver, ya limpio. |
| `POST /api/platform/legal-documents/{id}/publish` | Publica. La versión anterior de ese tipo pasa a `reemplazada`. Si ya hay clínicas, encola el aviso a cada una (§ 4). Queda en el registro de acciones. |

**Para el admin de una clínica (con sesión de clínica):**

| Endpoint | Qué hace |
|---|---|
| `GET /api/legal/pending` | Las versiones de las que tiene un aviso sin ver o una aceptación pendiente. Solo para el admin. |
| `POST /api/legal/{id}/seen` | Cierra el aviso (`seen_at`). |
| `POST /api/legal/{id}/accept` | Acepta (solo en `requiere_aceptacion`). |

## 3. El HTML, sin XSS

Los textos se muestran en páginas públicas, así que un HTML con un `<script>` sería una falla de XSS. **Se limpia en la API al guardarse**, con una lista de lo permitido (la librería `HtmlSanitizer`, `Ganss.Xss`):

- **Etiquetas:** `h1`–`h4`, `p`, `br`, `ul`, `ol`, `li`, `strong`, `em`, `u`, `a`, `blockquote`, `table`, `thead`, `tbody`, `tr`, `th` y `td`.
- **Atributos:** solo `href` en `a`, con `https:` o `mailto:`. Los enlaces se abren con `rel="noopener noreferrer"`.
- **Se quita todo lo demás:** `script`, `style`, `iframe`, imágenes, formularios, los atributos `on…`, `style` y los enlaces `javascript:`.

El front lo vuelve a limpiar antes de mostrarlo (DOMPurify), por si alguna vez llegara algo sin limpiar. Así el mismo HTML se puede mostrar en el formulario, en `/terminos`, en `/privacidad` y en los avisos.

## 4. Las versiones nuevas y su aviso

**Aprobado:** al publicar una versión nueva, **cada admin de cada clínica activa recibe un correo** (`textos_actualizados`, de PL-01) con el resumen de los cambios, la fecha desde la que rigen y el enlace al texto. También ve un aviso en la app hasta que lo cierra. Todo queda en `legal_notifications`.

**⚖️ Pendiente de la asesoría legal:** si basta con avisar o si hay que pedir que acepten. La app queda preparada para los dos modos y se elige al publicar:

| Modo | Qué pasa |
|---|---|
| `solo_aviso` | El correo y el aviso en la app. Si siguen usando el servicio después de `effective_from`, se entiende que aceptan (aceptación tácita). Para eso, los términos originales deben decir que pueden cambiar con aviso previo. |
| `requiere_aceptacion` | El correo, y además, la próxima vez que entra, el admin no puede seguir hasta aceptar. Su aceptación queda en `legal_acceptances`. |

La asesoría también tiene que decir:
- qué cambios exigen `requiere_aceptacion`, por ejemplo los de la política de privacidad sobre nuevos fines del tratamiento;
- con cuánta anticipación se avisa. Es común avisar 30 días antes.

**Mientras no responda,** se implementan los dos modos y el formulario de publicación no trae ninguno marcado por defecto.

## 5. Pruebas

- La limpieza del HTML, con ejemplos de XSS: `<script>`, `onerror`, `javascript:`, `<iframe>`, `style` y SVG.
- Una versión publicada no se edita.
- Publicar reemplaza la anterior del mismo tipo.
- `GET /api/legal/current` devuelve solo las vigentes.
- Al publicar con clínicas:
  - se encola un correo por admin;
  - se crea su `legal_notifications`.
- `seen`.
- `accept`, que solo vale en `requiere_aceptacion`.
- `pending` es solo del admin, y de su clínica.
- **Migración:** subir, bajar y volver a subir en `clinicapp_migcheck`, que se borra al terminar.

## Al terminar

- **`estructura-base.md`:** los textos legales.
- **`endpoints-api.md`:** los endpoints de `legal`.
- **`pruebas.md`:** las pruebas nuevas.
