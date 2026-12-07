# 242 — Cargar las pantallas por partes (dividir el bundle de React)

Rama `task/242-dividir-bundle`, que sale de `react`. Zona: `docs/agentes/frontend.md`. **Sin migración. Sin dependencias nuevas.**

## Contexto
`npm run build` genera hoy un único `index-*.js` de cerca de **1 MB** (sin comprimir), con todas las pantallas. La portada pública (`/`) y el login cargan también tesorería, socios, ajustes… En un móvil con mala cobertura se nota, y Vite ya avisa del tamaño.

## Hay que hacer
1. **Carga perezosa por pantalla** en el router (`App.tsx`): cada pantalla de `features/*` con `React.lazy` + `Suspense`, con un indicador de carga sencillo que use los colores del tema. La **portada pública** y el **login** deben poder pintarse sin descargar las pantallas de la intranet.
2. **Trozos de librerías** (`build.rollupOptions.output.manualChunks` en `vite.config.ts`, o lo que resulte más limpio): React + router, TanStack Query, Radix/shadcn e i18n en trozos estables que el navegador pueda guardar entre versiones.
3. **PWA:** que el service worker (`vite-plugin-pwa`, `scope /app/`) siga funcionando y precacheando los trozos; ninguna ruta se rompe al recargar en una subpágina.
4. Si un trozo falla al descargarse después de una actualización (versión nueva desplegada), recargar la página una vez en lugar de dejar la pantalla en blanco.
5. Sin cambios de comportamiento: mismas rutas, mismos permisos, mismos textos.

## Ficheros que puede tocar
`src/Asocia.Client/src/App.tsx`, `src/Asocia.Client/src/main.tsx`, `src/Asocia.Client/vite.config.ts`, `src/Asocia.Client/src/app/**` (componentes de carga y su test), tests de React que dependan de la carga síncrona, `tests/Asocia.E2E/React/**` solo si algún E2E necesita esperar a la carga, las notas de zona.

## No puede tocar
`package.json` / `package-lock.json` (sin dependencias nuevas), el cliente generado de la API ni el backend.

## Terminada cuando
- En `src/Asocia.Client`: `npm run build` sin el aviso de tamaño de Vite y con el trozo inicial (el que carga `/`) **por debajo de 300 KB** sin comprimir; `npm test` y `npm run check:colors` en verde.
- `dotnet build` sin avisos y los E2E de React en verde: `dotnet test tests/Asocia.E2E --filter "FullyQualifiedName~React"`.
- En el resumen: tamaño del trozo inicial y de los mayores, antes y después.
- Todo en commits. Sin push ni merges.
