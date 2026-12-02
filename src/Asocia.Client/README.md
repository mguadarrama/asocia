# Asocia.Client

App web de Asocia: **React + TypeScript + Vite**, publicada como PWA instalable en `/app`. Consume la API de `Asocia.Web` (`/api/v1`). Está pensada primero para el móvil.

> El documento `openapi/v1.json` es **provisional** mientras la tarea 200 no genere el definitivo desde .NET. Cuando llegue, se sustituye y se vuelve a ejecutar `npm run api:gen`.

## Requisitos

- **Node 24** (y npm).
- La app .NET en `http://localhost:5000` para desarrollo y para probar el login.

## Instalación

```bash
cd src/Asocia.Client
npm ci
```

`npm ci` instala exactamente las versiones de `package-lock.json`, que está versionado.

## Desarrollo

En una terminal, desde la raíz del repositorio:

```bash
dotnet run --project src/Asocia.Web
```

En otra:

```bash
cd src/Asocia.Client
npm run dev
```

Abre `http://localhost:5173/app/`. Vite hace proxy de `/api`, `/openapi` y `/Auth` a `http://localhost:5000`, así que la cookie de sesión y el CSRF funcionan sin configurar CORS.

La página `/app/_ui` muestra todos los componentes de `shadcn/ui` con el tema. Solo existe en desarrollo (`import.meta.env.DEV`).

## Compilación

```bash
npm run build
```

Hace `tsc -b` (TypeScript en modo `strict`) y `vite build`. El resultado va a `src/Asocia.Web/wwwroot/app/`, que **no se versiona** (está en `.gitignore`): lo sirve la app .NET.

## Tests

```bash
npm test          # Vitest + Testing Library, una pasada
npm run test:watch
```

La CI (`.github/workflows/ci.yml`) ejecuta `npm run check:colors`, `npm test` y `npm run build` antes de los tests de .NET.

La API se simula sustituyendo `fetch` con `vi.stubGlobal`; no hay paquetes de mocking adicionales. Ayudas en `src/test/` (`renderWithProviders`, `installFetch`, respuestas ProblemDetails y un socio inventado).

## Scripts

| Script | Qué hace |
|---|---|
| `npm run dev` | Servidor de desarrollo con proxy a `:5000`. |
| `npm run build` | TypeScript + build de producción en `wwwroot/app`. |
| `npm run preview` | Sirve el build (sin la app .NET, la API no responde). |
| `npm test` | Tests de componentes y de lógica. |
| `npm run api:gen` | Genera `src/api/schema.d.ts` desde `openapi/v1.json`. **No edites ese fichero a mano.** |
| `npm run i18n:import` | Convierte los `.resx` de `src/Asocia.Web/Resources` en `src/locales/<es|ca>/<modulo>.json`. |
| `npm run check:colors` | Falla si hay colores escritos a mano fuera de `src/index.css`. |

## Traducciones

- Idiomas: **castellano (`es`)** y **catalán (`ca`)**. Un namespace por módulo: `common`, `auth`, `members`, `fees`, `banking`, `ledger`, `settings`, `email`, `privacy`.
- Los ficheros viven en `src/locales/<idioma>/<namespace>.json` y se cargan solos con `import.meta.glob`.
- `npm run i18n:import` lee `src/Asocia.Web/Resources/<Modulo>/*Text.resx` y `*Text.ca.resx`. `Shared` y `Validation` van a `common`; el resto, al nombre del módulo en minúsculas. Conserva las claves, decodifica entidades XML y convierte `{0}`, `{1}`… en `{{p0}}`, `{{p1}}`… para i18next. Las claves escritas a mano que no vienen del resx **se conservan**.
- Los textos de esta base (login, cabecera, páginas de error y códigos de error de la API) están en `common.json` y `auth.json`.

Al llamar a una traducción con parámetros: `t('Home_Greeting', { p0: me.displayName })`.

## Colores

Todos los colores están en `src/index.css` (variables `oklch` del tema, claro y oscuro). En las pantallas se usan solo clases del tema: `bg-background`, `text-muted-foreground`, `border-border`, `bg-primary`… `npm run check:colors` rechaza hex, `rgb()`, `hsl()`, `oklch()` y clases de la paleta de Tailwind (`bg-red-500`, `text-blue-700`…) fuera de ese fichero.

## PWA

`vite-plugin-pwa` genera el manifiesto y el service worker con `registerType: 'autoUpdate'`. El service worker **no cachea nada de `/api`** ni de `/openapi` (`navigateFallbackDenylist` y sin `runtimeCaching`): solo los ficheros estáticos. La app no funciona sin conexión y no guarda datos para ello. Los iconos son genéricos (una «A»), no el logo de ninguna asociación.

## Estructura

```
src/
  api/            cliente openapi-fetch, schema generado, CSRF, errores, hooks (useMe)
  app/            rutas, layout, cabecera, menú y guardas
  components/ui/  componentes de shadcn/ui (Radix + Tailwind)
  features/       pantallas por módulo (auth, home, errors y dev)
  i18n/           inicialización de i18next y cambio de idioma
  lib/            utilidades (cn, localStorage con try/catch)
  locales/        JSON de traducciones (es y ca)
  test/           setup de Vitest y ayudas compartidas
scripts/          i18n:import y check:colors, sin dependencias
public/icons/     iconos de la PWA
```

Para añadir pantallas de un módulo, sigue `docs/agentes/frontend.md`.
