# Plan 16: la plataforma y el registro de clínicas

- **Responsable:** Jorge Flores.
- **Estado:** 📝 pendiente (2026-12-28). Decisiones aprobadas en [`back/docs/plataforma/README.md`](../../../back/docs/plataforma/README.md).
- **Depende de:** PL-01 a PL-05 del back. Se puede avanzar por partes a medida que cada fase del back esté lista (§ 7).
- **Estilo:** el mismo de la app. Las pantallas públicas siguen a las de `modules/auth` (el fondo, `AuthLayout` y los campos), y las de la plataforma, a Administración y Accesos (las tablas, los diálogos, los filtros y los avisos).

## Objetivo

- **En la app de las clínicas:** el formulario "Registrar mi clínica", la verificación del correo, las páginas de los textos legales y el aviso de los textos nuevos para el admin.
- **En `plataforma.midominio.com`:** una app aparte para VALO, con su login con segundo factor, las solicitudes, las clínicas, los correos, los textos legales, las cuentas y el registro de acciones.

## 1. Dos builds

La plataforma es un **punto de entrada propio** del mismo proyecto de Vite. Comparte `src/components`, `src/shared` (el cliente HTTP, los errores y los tipos) y los estilos, pero se compila aparte para que **el build de las clínicas no incluya nada de la plataforma**:

| | App de las clínicas | Plataforma |
|---|---|---|
| Entrada | `index.html` → `src/main.tsx` (como hoy, más `odontogram.html`) | `platform.html` → `src/platform/main.tsx` |
| Código propio | `src/modules/*` | `src/modules/platform/*` |
| Comando | `npm run build` (como hoy) → `dist/` | `npm run build:platform` (`vite build --mode platform`) → `dist-platform/` |
| En desarrollo | `npm run dev` → `http://localhost:5173` | `npm run dev:platform` → `http://localhost:5174` |
| Se publica en | `/var/www/clinicapp` | `/var/www/clinicapp-plataforma` |

- **`vite.config.ts`:** con `mode === 'platform'`, la única entrada es `platform.html`, la salida es `dist-platform` y el puerto es `5174`.
- **Una prueba de build** comprueba que `dist/` no tenga ningún archivo con código de `modules/platform`. Por ejemplo, busca un texto que solo exista ahí.
- **La API es la misma** (`VITE_API_URL`). En producción, cada dominio llega a ella por su propio nginx.
- **Las reglas de importación:**
  - `modules/platform` no importa nada de los módulos de clínica (`patients`, `appointments` y los demás);
  - los módulos de clínica no importan nada de `modules/platform`;
  - se revisa con una regla de ESLint (`no-restricted-imports`).

## 2. API

Endpoints detallados en los planes del back:

| Para | Endpoints | Fase del back |
|---|---|---|
| El login de plataforma y su sesión | `/auth/login`, `/auth/refresh`, `/auth/me`, `/auth/logout`, recuperación y restablecimiento, por la superficie de la plataforma | PL-01 |
| Las cuentas de plataforma | `/platform/admins` | PL-01 |
| Los correos de la plataforma | `/platform/email-templates` | PL-01 |
| El segundo factor | `/auth/login/second-factor`, `/auth/platform/totp/*`, `/auth/platform/recovery-codes` | PL-02 |
| Los textos legales | `/legal/current`, `/legal/pending`, `/legal/{id}/seen`, `/legal/{id}/accept`, `/platform/legal-documents` | PL-03 |
| Las solicitudes | `/auth/clinic-requests`, `/auth/clinic-requests/verify`, `/platform/clinic-requests` | PL-04 |
| Las clínicas y el registro | `/platform/institutions`, `/platform/audit` | PL-05 |

Cada recurso sigue el estándar del plan 0: `*.contract.ts`, `*.http.ts` y `*.api.ts`, los tipos de `src/shared/api/schema.d.ts` (`npm run api:types`) y React Query.

## 3. Pantallas públicas, en la app de las clínicas

### 3.1 `/registrar-clinica`

Con el fondo y la tarjeta de las pantallas de autenticación (como `/solicitar-acceso`).

**Los campos, en tres grupos:**
- **"Tu clínica":** nombre, código, ciudad, teléfono, RUC (opcional) y zona horaria (Ecuador continental por defecto, o Galápagos).
- **"Quién la administrará":** nombres, apellidos y correo.
- **"Algo más":** el mensaje (opcional).

**El código de la clínica:**
- se sugiere a partir del nombre (minúsculas, sin tildes, guiones en vez de espacios);
- se puede cambiar;
- se valida con la misma regla del back;
- su ayuda dice: "Tu personal lo usará para pedir acceso. Si ya está en uso, te propondremos otro."

**Los textos legales:**
- se leen de `GET /legal/current`;
- se muestran con un enlace a cada uno, que abre un diálogo con el HTML;
- la casilla "Leí y acepto los términos de uso y la política de privacidad" es obligatoria;
- se envían los `id` de las versiones mostradas;
- si el back responde que cambiaron, se vuelven a cargar con el aviso "Los términos cambiaron, vuelve a leerlos".

**Al enviar:**
- **el campo trampa** `website` va oculto (fuera de la pantalla, sin `tabindex` y con `autocomplete="off"`), y nunca se llena desde el front;
- **siempre** se muestra lo mismo: "Revisa tu correo para confirmar la solicitud. El enlace vale 72 horas";
- solo los errores de formato se muestran junto a cada campo;
- un `429` se muestra como "Demasiados intentos. Prueba más tarde".

**Si `GET /legal/current` no trae los dos textos,** el formulario muestra "El registro de clínicas no está disponible por ahora" y no se puede enviar.

### 3.2 `/verificar-solicitud?token=`

- Llama a `POST /auth/clinic-requests/verify` al abrirse.
- **Si sale bien:** "Recibimos tu solicitud. Te escribiremos cuando esté revisada".
- **Con el `400`:** "El enlace no es válido o ya expiró. Puedes volver a enviar la solicitud", con el enlace a `/registrar-clinica`.

### 3.3 `/terminos` y `/privacidad`

La versión vigente de cada texto, con su versión y la fecha desde la que rige. El HTML pasa por DOMPurify antes de mostrarse (`LegalHtml`, un componente compartido que también usan el diálogo del formulario y la plataforma).

### 3.4 El login

Bajo "Solicitar acceso" se agrega el enlace "¿Tu clínica todavía no usa ClinicApp? Regístrala", que lleva a `/registrar-clinica`.

"Solicitar acceso" sigue siendo para el personal de una clínica que ya existe. Su texto lo aclara: "Para unirte a una clínica que ya usa ClinicApp".

### 3.5 El aviso de los textos nuevos (solo el admin)

Al entrar, si `GET /legal/pending` trae algo:
- **Con `solo_aviso`:** un aviso arriba de la página: "Actualizamos los términos de uso. Rigen desde el [fecha]", con "Ver los cambios" (el resumen y el texto) y "Entendido" (`POST /legal/{id}/seen`).
- **Con `requiere_aceptacion`:** un diálogo que no se puede cerrar, con el resumen, el texto y "Acepto" (`POST /legal/{id}/accept`). Mientras no acepte, no puede seguir.

## 4. La plataforma

**El marco:** la misma tipografía, colores y componentes, con un encabezado propio, "ClinicApp · Plataforma", y un menú lateral con:
- Solicitudes (con la cantidad de pendientes);
- Clínicas;
- Correos;
- Textos legales;
- Cuentas;
- Registro.

No tiene el selector de clínica ni ninguna opción de una clínica.

### 4.1 Login

- **`/login`:** correo y contraseña. "Recordarme" funciona como en la app.
- **El segundo factor:**
  - pide el código de 6 dígitos, con el enlace "Usar un código de respaldo";
  - **la primera vez,** muestra el QR (generado en el navegador a partir del `otpauthUri`) y el secreto para escribirlo a mano, pide un código para confirmar y después muestra los 10 códigos de respaldo, con "Copiar" y "Descargar", y el aviso de que no se volverán a mostrar.
- **`/recuperar-contrasena` y `/restablecer-contrasena?token=`:** las mismas pantallas de la app, adaptadas.
- **Los errores:** el mismo "Correo o contraseña incorrectos" para cualquier cuenta que no sea de plataforma.

### 4.2 Solicitudes, `/solicitudes`

- **La lista:**
  - pestañas por estado (Pendientes, Sin verificar, Aprobadas, Rechazadas, Cerradas y Vencidas) y búsqueda;
  - cada fila muestra la clínica, el código propuesto, el admin, la ciudad y la fecha;
  - una marca si coincide con la IP de una cuenta de plataforma.
- **El detalle:**
  - todos los datos, el mensaje y las versiones legales aceptadas;
  - "El correo del administrador ya tiene una cuenta", si es el caso;
  - la marca de IP con su explicación.
- **"Aprobar":** un diálogo con el nombre, el código y la zona horaria, que se pueden corregir.
  - Un `409` en el código se muestra junto al campo: "Ese código ya está en uso o no se puede usar".
  - El `403` de la IP: "Otra cuenta de plataforma tiene que revisar esta solicitud", con el botón deshabilitado.
- **"Rechazar":** con el motivo obligatorio y el aviso "Se le enviará al solicitante".
- **"Cerrar":** con el motivo (Sin respuesta del cliente, Duplicada u Otro) y una nota. No se envía nada.

### 4.3 Clínicas, `/clinicas`

- **La lista,** con búsqueda y filtro por estado.
- **El resumen:**
  - el código, la zona horaria y la fecha de alta;
  - la cantidad de sedes y de personal;
  - el admin y si eligió su contraseña;
  - la solicitud de origen.
- **"Desactivar":** con el motivo obligatorio y el aviso "Nadie de esta clínica podrá entrar. Sus datos no se borran".
- **"Reactivar."**
- **"Reenviar invitación al admin":** solo si no eligió su contraseña.

### 4.4 Correos, `/correos`

- **La lista** de los 8 tipos.
- **El editor**, como el de las plantillas de las clínicas:
  - el asunto y el cuerpo;
  - las variables que admite cada tipo, que se insertan con un clic, con las obligatorias marcadas;
  - la vista previa;
  - "Enviarme una prueba".
- **El histórico:** cada versión, con quién y cuándo, y "Restaurar". También "Restaurar el texto original".

### 4.5 Textos legales, `/legales`

- **Por tipo,** la versión vigente y el histórico, con su estado, quién la publicó y cuántos admins vieron el aviso.
- **"Nueva versión":** parte de una copia de la vigente.
  - **El editor de HTML** tiene la barra de las etiquetas permitidas (títulos, párrafos, listas, negrita, cursiva, enlaces y tablas) y la vista previa ya limpia (`POST …/preview`).
  - **Además:** el resumen de los cambios, la fecha desde la que rige y el modo de aviso. El modo es obligatorio y no viene marcado.
- **"Publicar":** con una confirmación que dice a cuántos admins se les va a avisar.

### 4.6 Cuentas, `/cuentas`

- **La lista,** con el estado, si eligió su contraseña, si configuró el segundo factor y su último ingreso.
- **"Invitar":** con el correo y el nombre.
- **"Desactivar" y "Activar":** deshabilitado para la propia cuenta y para la última activa.
- **"Restablecer el segundo factor"** de otra cuenta.

### 4.7 Registro, `/registro`

- La tabla de acciones, con la fecha, la cuenta, la acción, sobre qué y el motivo.
- Filtros por acción, por cuenta y por clínica.
- Solo lectura.

## 5. Las cuentas en la dirección equivocada

- **En la app de las clínicas,** una cuenta de plataforma recibe "Correo o contraseña incorrectos", como cualquier contraseña equivocada.
- **En la plataforma,** una cuenta de clínica recibe lo mismo.
- No hace falta ningún aviso especial en el front.

## 6. Pruebas

- **`tsc`, lint y pruebas unitarias:**
  - la sugerencia del código desde el nombre;
  - la validación del formulario;
  - `LegalHtml` limpia `<script>`, `onerror` y `javascript:`.
- **La prueba de build** de § 1.
- **E2E**, con la cuenta `plataforma@clinica.com` de desarrollo y `clinicapp_e2e`, que se crea y se borra en cada corrida:
  1. la plataforma publica los dos textos legales;
  2. alguien llena "Registrar mi clínica" y abre el enlace (que la prueba toma de `platform_emails`, en el modo `log` del correo);
  3. la plataforma ve la solicitud pendiente, corrige el código y la aprueba;
  4. el admin abre su invitación, elige su contraseña, entra y ve su clínica vacía;
  5. la plataforma desactiva la clínica y el admin ya no puede entrar; la reactiva y vuelve a entrar;
  6. la plataforma rechaza otra solicitud y cierra otra;
  7. una cuenta de plataforma no entra por la app de las clínicas, y una de clínica no entra por la plataforma;
  8. con una versión nueva en `requiere_aceptacion`, el admin no puede seguir hasta aceptar.

## 7. Orden sugerido

1. **Con PL-01:** los dos builds, el marco de la plataforma, su login, Cuentas y Correos.
2. **Con PL-02:** el segundo factor.
3. **Con PL-03:** Textos legales, `/terminos`, `/privacidad` y el aviso al admin.
4. **Con PL-04:** `/registrar-clinica`, `/verificar-solicitud`, el enlace en el login y Solicitudes.
5. **Con PL-05:** Clínicas y Registro, y las E2E completas.

## Al terminar

- **`documentacion/arquitectura-frontend.md`:** los dos builds, el módulo `platform` y las pantallas públicas nuevas.
- **`front/README.md`:** `npm run dev:platform` y `npm run build:platform`.
- **Las guías de despliegue:** compilar y publicar `dist-platform/`.
- **Este plan se borra.**
