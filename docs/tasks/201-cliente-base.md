# 201 — Base del cliente React (src/Asocia.Client)

Oleada 0 de la migración a API + React (ver AGENTS.md, sección 2: «Interfaz», «Login en la API» y la lista de dependencias npm aprobadas). Rama `task/201-cliente-base`, que sale de `react`. Va en paralelo con la tarea 200 (base de la API): **no toques nada de .NET**.

## Objetivo
Crear la app de React con todo lo que compartirán las pantallas de todos los módulos: herramientas, tema, componentes, traducciones, cliente de la API, login, estructura de la app y PWA. Al terminar, cada módulo solo tiene que añadir sus pantallas en `src/features/<modulo>/`.

## Reglas
- **Solo paquetes de la lista aprobada en AGENTS.md** (sección 2). Si una herramienta (por ejemplo la CLI de shadcn) quiere instalar otro paquete, **no lo instales**: adapta el código o déjalo anotado en el informe. La CLI de shadcn se puede usar con `npx` como generador, sin añadirla a `package.json`.
- TypeScript en modo `strict`. Node 24.
- **Colores:** usa siempre los colores del tema (`bg-primary`, `text-muted-foreground`, `border-border`…). Prohibido escribir colores a mano (hex, `rgb()`, o clases de la paleta de Tailwind como `bg-red-500`) fuera del fichero del tema. El aspecto visual se decidirá más adelante cambiando solo ese fichero.
- Ningún texto de interfaz escrito a mano en los componentes: todo pasa por i18next (es y ca).
- Datos de ejemplo inventados.

## Qué hay que hacer

### 1. Proyecto
- `src/Asocia.Client` con Vite + React + TypeScript. `package.json` con `"private": true`, `package-lock.json` versionado.
- `vite.config.ts`:
  - `base: '/app/'`;
  - compila a `../Asocia.Web/wwwroot/app` (vaciándolo antes);
  - en desarrollo, proxy de `/api`, `/openapi` y `/Auth` a `http://localhost:5000` (la app .NET).
- Alias `@/` → `src/`.
- Scripts: `dev`, `build` (`tsc -b && vite build`), `test` (`vitest run`), `api:gen`, `i18n:import` y `check:colors` (ver abajo).

### 2. Tema y componentes (Tailwind v4 + shadcn/ui)
- Tailwind v4 con `@tailwindcss/vite`. Tema por defecto de shadcn (neutral), claro y oscuro, en **un único fichero CSS** (`src/index.css`) con variables.
- Componentes de shadcn en `src/components/ui/`: button, input, label, card, table, dialog, dropdown-menu, select, tabs, badge, alert, skeleton, separator, sheet y checkbox. Usa el paquete `radix-ui`.
- `npm run check:colors`: un script de Node **sin dependencias** (en `scripts/`) que falla si encuentra colores escritos a mano en `src/` fuera de `src/index.css` (hex, `rgb(`, `hsl(`, `oklch(` y clases `(bg|text|border|ring|fill|stroke)-(red|blue|green|…)-\d+`).
- Página de muestra `/app/_ui` con todos los componentes (útil para revisar el tema). Visible solo en desarrollo (`import.meta.env.DEV`).

### 3. Traducciones
- i18next + react-i18next. Idiomas `es` y `ca`. Un *namespace* por módulo (`common`, `auth`, `members`, `fees`, `banking`, `ledger`, `settings`, `email`, `privacy`…). Ficheros en `src/locales/<es|ca>/<namespace>.json`.
- Idioma inicial:
  1. el que el usuario eligió antes (guardado en `localStorage`, siempre con `try/catch`);
  2. si no, el `defaultCulture` de `GET /api/v1/settings/public`;
  3. si no, `es`.
- Selector de idioma en la cabecera. Al cambiar, se actualiza `<html lang>`.
- `npm run i18n:import`: un script de Node **sin dependencias** (`scripts/resx-to-json.mjs`) que lee `src/Asocia.Web/Resources/<Modulo>/*Text.resx` y `*Text.ca.resx` y escribe `src/locales/<es|ca>/<modulo-en-minusculas>.json`:
  - conserva las claves tal cual;
  - decodifica las entidades XML;
  - convierte los marcadores `{0}`, `{1}`… al formato de i18next `{{p0}}`, `{{p1}}`…, y lo documenta.
  - **Ejecútalo y versiona el resultado**, para que las pantallas de cada módulo encuentren ya sus textos. Los textos nuevos de esta tarea (login, cabecera, errores comunes) van en `common.json` y `auth.json`, en es y ca.
- Traducción de errores de la API: una función que recibe la respuesta ProblemDetails y busca `errors.<code>` en el namespace `common` (por ejemplo `errors.auth.link_invalid`). Si no lo encuentra, muestra un mensaje genérico traducido.

### 4. Cliente de la API
- `src/Asocia.Client/openapi/v1.json` es el contrato. Lo genera la tarea 200 desde .NET. **Mientras tanto, créalo tú a mano** con exactamente los endpoints de la tabla de abajo (OpenAPI 3.1). En la integración se sustituirá por el generado.
- `npm run api:gen`: `openapi-typescript` genera `src/api/schema.d.ts`, versionado y **no se edita a mano**.
- `src/api/client.ts` con `openapi-fetch`:
  - `credentials: 'same-origin'`;
  - un *middleware* que, en POST, PUT, PATCH y DELETE, añade la cabecera `X-XSRF-TOKEN`. El token se pide a `GET /api/v1/auth/csrf`, se guarda en memoria y se vuelve a pedir una vez si la respuesta es `csrf.invalid`;
  - si llega un 401 en una ruta protegida, se envía al login.
- TanStack Query con un `QueryClient` común. Hook `useMe()`.

Contrato de la tarea 200:

| Método y ruta | Acceso | Petición | Respuesta |
|---|---|---|---|
| `GET /api/v1/auth/csrf` | anónimo | — | `200 { token: string }` |
| `POST /api/v1/auth/login-link` | anónimo | `{ email: string }` | `202` sin cuerpo (siempre igual); 429 `auth.rate_limited` |
| `POST /api/v1/auth/verify` | anónimo | `{ token: string }` | `200 Me`; 400 `auth.link_invalid` |
| `POST /api/v1/auth/logout` | sesión | — | `204` |
| `GET /api/v1/me` | sesión | — | `200 Me`; 401 `auth.required` |
| `GET /api/v1/settings/public` | anónimo | — | `200 { associationName: string, shortName: string \| null, defaultCulture: "es" \| "ca", hasLogo: boolean }` |

- `Me` = `{ memberId: number, displayName: string, email: string, roles: ("Treasurer"|"Secretary"|"President"|"Admin")[], isSystemAccount: boolean }`.
- Errores: `application/problem+json` con `code` y, en los de validación, `errors: { campo: [códigos] }`.

### 5. Aplicación, rutas y login
- React Router, `basename: '/app'`.
- **Estructura común:**
  - cabecera con el nombre de la asociación, menú, selector de idioma y botón para salir;
  - en el móvil, el menú es un `Sheet`. Pensado **primero para el móvil**.
  - El menú se construye con una lista de entradas que cada módulo añadirá (`src/app/navigation.ts`), cada una con la política o los roles que la ven. Por ahora solo «Inicio».
- Guardas de ruta: `RequireAuth` (sin sesión, al login con la ruta de vuelta) y `RequireRole(roles)` (sin el rol, página de «sin permiso»).
- **Pantallas:**
  - `/app/login`: el socio escribe su email; al enviar, siempre el mismo mensaje («si el email está registrado, te llegará un enlace…»). Si recibe 429, se avisa de que espere.
  - `/app/auth/verify?token=…`:
    - al cargar, guarda el token en memoria y **lo quita de la URL** con `history.replaceState`;
    - muestra un botón «Entrar», porque el GET no gasta el enlace (algunos antivirus abren los enlaces);
    - el botón hace POST a verify y lleva a la ruta de vuelta o a Inicio;
    - si el enlace no vale, lo dice y ofrece pedir otro.
  - `/app/`: inicio con un saludo y el nombre del socio (`useMe`).
  - Página 404 y página de «sin permiso».
- Los textos de estas pantallas en es y ca.

### 6. PWA
- `vite-plugin-pwa`:
  - manifiesto con nombre genérico «Asocia», `start_url` y `scope` `/app/`, y `display: standalone`;
  - iconos genéricos creados por ti: una «A» simple en SVG y PNG de 192 y 512, **sin el logo de ninguna asociación**.
- *Service worker* con `registerType: 'autoUpdate'`. **No guarda en caché nada de `/api`** (`navigateFallbackDenylist` con `/api`, sin `runtimeCaching` de la API). Solo los ficheros estáticos de la app. Sin datos para usar sin conexión.

### 7. Tests (Vitest + Testing Library, `jsdom`)
- Como mínimo:
  - el login muestra el mismo mensaje siempre;
  - verify quita el token de la URL y no hace POST hasta pulsar el botón;
  - `RequireAuth` envía al login cuando el usuario no tiene sesión;
  - `RequireRole`;
  - el *middleware* CSRF (la cabecera va en POST y no en GET; reintenta una vez con `csrf.invalid`);
  - la traducción de un código de error;
  - el cambio de idioma.
- Simula la API con `fetch` simulado (`vi.fn`). Sin paquetes de *mocking* nuevos.
- El script de importación del resx con un `.resx` de ejemplo inventado.

### 8. Documentación
- `src/Asocia.Client/README.md`: cómo arrancar en desarrollo (app .NET en `:5000` + `npm run dev`), cómo compilar, los tests y los scripts.
- Nuevo `docs/agentes/frontend.md` (notas de zona para los workers que harán pantallas):
  - dónde va cada cosa;
  - cómo añadir un namespace de traducciones y una entrada de menú;
  - cómo llamar a la API con TanStack Query;
  - los colores del tema;
  - cómo se traducen los errores;
  - las guardas de ruta.
- Añade la entrada en `docs/agentes/README.md`.

## Ficheros que puedes tocar
Todo `src/Asocia.Client/**` (incluido `openapi/v1.json` provisional), `docs/agentes/frontend.md` y `docs/agentes/README.md`.

## Ficheros que NO puedes tocar
Todo lo de .NET (`src/Asocia.Web`, `Core`, `Infrastructure`, `tests/`), Dockerfile, CI, `.gitignore` (ya ignora `node_modules/` y `src/Asocia.Web/wwwroot/app/`) y AGENTS.md. No hagas push ni merges.

## Terminada cuando
- `npm ci`, `npm run build`, `npm test` y `npm run check:colors` pasan en `src/Asocia.Client`, sin errores de TypeScript.
- `npm run build` deja la app en `src/Asocia.Web/wwwroot/app/`. Comprueba que no se ha versionado.
- Todo está en commits, en castellano, incluidos los JSON de traducción generados y las notas.
