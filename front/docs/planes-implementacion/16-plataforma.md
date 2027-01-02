# Plan 16: la plataforma

- **Responsable:** Jorge Flores.
- **Estado:** 📝 pendiente (2026-12-28, ajustado el 2027-01-02 para **salir sin correo**, P18). Decisiones aprobadas en [`back/docs/plataforma/README.md`](../../../back/docs/plataforma/README.md).
- **Depende de:** PL-01, PL-02, PL-03 y PL-05 del back. Se puede avanzar por partes a medida que cada fase del back esté lista (§ 7).
- **Estilo:** el mismo de la app. El login de la plataforma y las pantallas de los textos legales siguen a las de `modules/auth` (el fondo, `AuthLayout` y los campos), y las de la plataforma, a Administración y Accesos (las tablas, los diálogos, los filtros y los avisos).
- **En pausa:** las pantallas públicas "Registrar mi clínica" y "Verificar solicitud", y las de la plataforma "Solicitudes" y "Correos". Se suman al retomar PL-04 y los correos de la plataforma (P12).

## Objetivo

- **En `plataforma.midominio.com`:** una app aparte para VALO, con su login con segundo factor, la creación y gestión de clínicas, los textos legales, las cuentas y el registro de acciones. Cada enlace de activación o restablecimiento se muestra para copiarlo.
- **En la app de las clínicas:** las páginas de los textos legales, su aceptación en el primer ingreso del admin y el aviso de las versiones nuevas, y ocultar lo que necesita correo mientras no exista.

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
- **Lo que se comparte entre las dos,** en `src/components` o `src/shared`: `PasswordLinkDialog` (hoy en `modules/auth/components`, se mueve), `LegalHtml` (§ 3.1) y la pantalla de restablecer la contraseña.

## 2. API

Endpoints detallados en los planes del back:

| Para | Endpoints | Fase del back |
|---|---|---|
| El login de plataforma y su sesión | `/auth/login`, `/auth/refresh`, `/auth/me`, `/auth/logout` y `/auth/password-reset`, por la superficie de la plataforma | PL-01 |
| Si hay correo | `GET /auth/options` → `{ passwordRecovery }` | PL-01 |
| Las cuentas de plataforma | `/platform/admins`, `/platform/admins/{id}/password-link` | PL-01 |
| El segundo factor | `/auth/login/second-factor`, `/auth/platform/totp/*`, `/auth/platform/recovery-codes` | PL-02 |
| Los textos legales | `/legal/current`, `/legal/pending`, `/legal/{id}/seen`, `/legal/{id}/accept`, `/platform/legal-documents` | PL-03 |
| Crear y gestionar clínicas | `/platform/institutions`, `/platform/institutions/{id}/admin-link` | PL-05 |
| El registro | `/platform/audit` | PL-05 |

Cada recurso sigue el estándar del plan 0: `*.contract.ts`, `*.http.ts` y `*.api.ts`, los tipos de `src/shared/api/schema.d.ts` (`npm run api:types`) y React Query.

## 3. En la app de las clínicas

### 3.1 `/terminos` y `/privacidad`

Públicas, con el fondo y la tarjeta de las pantallas de autenticación. La versión vigente de cada texto, con su versión y la fecha desde la que rige. El HTML pasa por DOMPurify antes de mostrarse (`LegalHtml`, un componente compartido que también usan la aceptación y la plataforma).

### 3.2 La aceptación y los avisos (solo el admin)

Al entrar, si `GET /legal/pending` trae algo (solo para el admin: al resto del personal la API le responde `403`, así que no se pide). Cada elemento trae `requiresAcceptance`, `blocking` y `notice` (`endpoints-api.md` § 16):
- **Con `blocking`** (la primera vez del admin de una clínica nueva, o una versión en `requiere_aceptacion` que ya rige): un diálogo que no se puede cerrar, con los dos textos (o el resumen de los cambios y el texto), la casilla "Leí y acepto los términos de uso y la política de privacidad" y "Aceptar" (`POST /legal/{id}/accept` por cada versión). Mientras no acepte, no puede seguir. "Cerrar sesión" sigue disponible. **El bloqueo lo hace el front**: la API no rechaza las demás peticiones.
- **Con `requiresAcceptance` sin `blocking`** (una versión anunciada que pide aceptar): el aviso de abajo, con "Aceptar" además de "Entendido", y la fecha desde la que se va a pedir.
- **Con `notice`** (`solo_aviso`): un aviso arriba de la página: "Actualizamos los términos de uso. Rigen desde el [fecha]", con "Ver los cambios" (el resumen y el texto, `GET /legal/{id}`, que también sirve para una versión anunciada) y "Entendido" (`POST /legal/{id}/seen`).

### 3.3 Sin correo (P18)

Con `GET /auth/options` → `passwordRecovery: false`:
- **El login** oculta "¿Olvidaste tu contraseña?". Si alguien abre `/recuperar-contrasena` directamente, ve "Pide a tu administrador un enlace para restablecer tu contraseña" en vez del formulario.
- **Accesos** oculta la casilla "Enviar por correo" al crear a alguien o al pedir un enlace. El enlace se muestra para copiar, como ya pasa hoy.

Con `true`, todo se ve como hoy.

## 4. La plataforma

**El marco:** la misma tipografía, colores y componentes, con un encabezado propio, "ClinicApp · Plataforma", y un menú lateral con:
- Clínicas;
- Textos legales;
- Cuentas;
- Registro.

No tiene el selector de clínica ni ninguna opción de una clínica.

### 4.1 Login

- **`/login`:** correo y contraseña. "Recordarme" funciona como en la app. Sin "¿Olvidaste tu contraseña?" mientras no haya correo (§ 3.3): la pide a otra cuenta de plataforma.
- **El segundo factor:**
  - pide el código de 6 dígitos, con el enlace "Usar un código de respaldo";
  - **la primera vez,** explica que sirve cualquier app autenticadora (Google Authenticator, Microsoft Authenticator, 1Password) y que no hace falta ninguna cuenta; muestra el QR (generado en el navegador a partir del `otpauthUri`) y el secreto para escribirlo a mano; pide un código para confirmar y después muestra los 10 códigos de respaldo, con "Copiar" y "Descargar", y el aviso de que no se volverán a mostrar.
- **`/restablecer-contrasena?token=`:** la misma pantalla de la app, con el marco de la plataforma. Es la que abre el enlace del comando del servidor o de otra cuenta.
- **Los errores:** el mismo "Correo o contraseña incorrectos" para cualquier cuenta que no sea de plataforma.

### 4.2 Clínicas, `/clinicas`

- **La lista,** con búsqueda por nombre o código y filtro por estado.
- **"Crear clínica":** un diálogo en dos grupos.
  - **"La clínica":** nombre, código, zona horaria (Ecuador continental por defecto, o Galápagos), RUC (opcional) y teléfono (opcional).
  - **"Su administrador":** nombres, apellidos y correo, los tres obligatorios. El correo es con lo que el admin inicia sesión, así que no puede quedar vacío aunque todavía no se le envíe nada.
  - **El código** se sugiere a partir del nombre (minúsculas, sin tildes, guiones en vez de espacios), se puede cambiar y se valida con la misma regla del back. Su ayuda dice: "El personal lo usará para pedir acceso". Un `409` se muestra junto al campo: "Ese código ya está en uso o no se puede usar".
  - **Sin textos legales publicados,** el botón queda deshabilitado con "Publica primero los términos y la política de privacidad", y un enlace a Textos legales.
- **Al crearla:**
  - **con un admin nuevo:** el diálogo del enlace (`PasswordLinkDialog`): "Copia este enlace y envíaselo a [nombre]. Con él elegirá su contraseña. Vale 72 horas y no se vuelve a mostrar", con "Copiar";
  - **con un admin que ya tenía cuenta:** "[nombre] ya tiene una cuenta. Entrará con su contraseña de siempre y verá la clínica nueva".
- **El resumen:**
  - el código, la zona horaria, la fecha de alta y quién la creó;
  - la cantidad de sedes y de personal;
  - sus admins, cada uno con "Pendiente de activar" o "Activo".
- **"Generar enlace"** en cada admin: "Enlace de activación" si está pendiente, o "Restablecer contraseña" si ya está activo, con la confirmación "El enlace anterior dejará de funcionar" (y "y se cerrarán sus sesiones", si es de restablecimiento). Después, el mismo diálogo del enlace.
- **"Editar":** el nombre, el código y la zona horaria. Si cambia el código: "El personal tendrá que usar el código nuevo para pedir acceso".
- **"Desactivar":** con el motivo obligatorio y el aviso "Nadie de esta clínica podrá entrar. Sus datos no se borran".
- **"Reactivar."**

### 4.3 Textos legales, `/legales`

- **Por tipo,** la versión vigente y el histórico, con su estado, quién la publicó y cuántos admins vieron el aviso.
- **"Nueva versión":** parte de una copia de la vigente.
  - **El editor de HTML** tiene la barra de las etiquetas permitidas (títulos, párrafos, listas, negrita, cursiva, enlaces y tablas) y la vista previa ya limpia (`POST /platform/legal-documents/preview` con `{ contentHtml }`, que no guarda), con un aviso si la limpieza quitó algo (`changed`).
  - **Además:** el resumen de los cambios, la fecha desde la que rige y el modo de aviso. En la primera versión de un tipo no se piden el modo ni el resumen. En las siguientes son obligatorios y el modo no viene marcado.
  - **Los borradores** se guardan, se editan y se borran; una versión publicada solo se lee.
- **"Publicar":** con una confirmación que dice a cuántos admins se les va a mostrar el aviso.

### 4.4 Cuentas, `/cuentas`

- **La lista,** con el estado, si eligió su contraseña, si configuró el segundo factor y su último ingreso.
- **"Invitar":** con el correo y el nombre. Después, el diálogo del enlace.
- **"Generar enlace"** para otra cuenta (no para la propia), con la misma confirmación de § 4.2.
- **"Desactivar" y "Activar":** deshabilitado para la propia cuenta y para la última activa.
- **"Restablecer el segundo factor"** de otra cuenta.

### 4.5 Registro, `/registro`

- La tabla de acciones, con la fecha, la cuenta (o "Comando del servidor"), la acción, sobre qué y el motivo.
- Filtros por acción, por cuenta y por clínica.
- Solo lectura.

## 5. Las cuentas en la dirección equivocada

- **En la app de las clínicas,** una cuenta de plataforma recibe "Correo o contraseña incorrectos", como cualquier contraseña equivocada.
- **En la plataforma,** una cuenta de clínica recibe lo mismo.
- No hace falta ningún aviso especial en el front.

## 6. Pruebas

- **`tsc`, lint y pruebas unitarias:**
  - la sugerencia del código desde el nombre;
  - la validación del formulario de "Crear clínica";
  - `LegalHtml` limpia `<script>`, `onerror` y `javascript:`.
- **La prueba de build** de § 1.
- **E2E**, con la cuenta `plataforma@clinica.com` de desarrollo y `clinicapp_e2e`, que se crea y se borra en cada corrida:
  1. la plataforma publica los dos textos legales;
  2. la plataforma crea una clínica y copia el enlace de activación;
  3. el admin abre el enlace, elige su contraseña, entra, acepta los textos y ve su clínica vacía;
  4. la plataforma genera un enlace nuevo para ese admin y el anterior ya no sirve;
  5. la plataforma desactiva la clínica y el admin ya no puede entrar; la reactiva y vuelve a entrar;
  6. una cuenta de plataforma no entra por la app de las clínicas, y una de clínica no entra por la plataforma;
  7. sin correo, el login de la app no muestra "¿Olvidaste tu contraseña?";
  8. con una versión nueva en `requiere_aceptacion`, el admin no puede seguir hasta aceptar.

## 7. Orden sugerido

1. **Con PL-01:** los dos builds, el marco de la plataforma, su login, Cuentas y lo de § 3.3.
2. **Con PL-02:** el segundo factor.
3. **Con PL-03:** Textos legales, `/terminos`, `/privacidad`, y la aceptación y los avisos del admin.
4. **Con PL-05:** Clínicas y Registro, y las E2E completas.

## Al terminar

- **`documentacion/arquitectura-frontend.md`:** los dos builds, el módulo `platform`, las páginas legales y lo que se oculta sin correo.
- **`front/README.md`:** `npm run dev:platform` y `npm run build:platform`.
- **Las guías de despliegue:** compilar y publicar `dist-platform/`.
- **Este plan se borra.** Las pantallas en pausa pasan a un plan nuevo al retomar PL-04.
