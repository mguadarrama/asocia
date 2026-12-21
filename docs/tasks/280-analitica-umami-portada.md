# 280 · Analítica opcional (Umami) en la portada pública

- **Módulo:** Web (portada) · **Rama:** `task/280-analitica-umami-portada` · **Depende de:** 279. Aprobada por el usuario el 2026-12-21.
- **Ejecuta:** OpenCode (subagente implementador).

## Objetivo
Cada instalación tiene que poder medir las visitas de su **portada pública** (`/`) con un Umami propio, sin cookies. Se configura en el `.env` y está **desactivado por defecto**. La intranet (`/app`) tiene datos personales de socios, así que **nunca** envía datos de analítica, tampoco cuando se pasa de la portada a `/app` sin recargar la página.

## Diseño (decidido por el orquestador)
- **Opciones nuevas** `Asocia:Analytics:UmamiScriptUrl` y `Asocia:Analytics:UmamiWebsiteId`, que en el `.env` son `Asocia__Analytics__UmamiScriptUrl` y `Asocia__Analytics__UmamiWebsiteId`.
  - Si falta alguna de las dos, no se inyecta nada.
  - La URL tiene que ser absoluta y `https` (se permite `http` solo para `localhost`). Si no lo es, se ignora y se escribe un aviso en el log al arrancar.
  - El id tiene que ser un GUID. Si no lo es, se ignora con el mismo aviso.
- **Inyección en el servidor**, solo en `ServeHome` (`src/Asocia.Web/Api/WebAppEndpoints.cs`):
  - Cuando la portada está activa y hay analítica configurada, se lee `wwwroot/app/index.html` y se inyecta justo antes de `</head>`.
  - `ServeIndex` para `/app` **no cambia**: devuelve el fichero tal cual.
  - Sin analítica configurada, `/` se sirve igual que ahora (`Results.File`).
  - Los valores van con codificación HTML de atributos.
- Se inyectan dos cosas:
  1. Un `<script>` inline mínimo que define `window.asociaUmamiBeforeSend = function (type, payload) { ... }`. Devuelve `false` (o `null`) cuando la URL del evento (`payload.url`) es `/app` o empieza por `/app/`, y si no, devuelve `payload`. Así no se mide `/app` ni siquiera navegando dentro de la SPA.
  2. `<script defer src="{UmamiScriptUrl}" data-website-id="{UmamiWebsiteId}" data-before-send="asociaUmamiBeforeSend" data-do-not-track="true"></script>`.
- **Cabeceras:** se mantienen `Cache-Control: no-cache` y `text/html; charset=utf-8`.
- **Sin dependencias nuevas, sin migraciones, sin cambios en el cliente React** (`src/Asocia.Client`).

## Ficheros que se pueden tocar
- `src/Asocia.Web/Api/WebAppEndpoints.cs`.
- Una clase de opciones nueva, por ejemplo `src/Asocia.Web/Api/AnalyticsOptions.cs`, y su registro y validación donde se registran las demás opciones de la plataforma (`src/Asocia.Web/Modules/PlatformModule.cs` o `ApiModule.cs`). Fíjate en cómo se hizo `Asocia__ClientIpHeader` (commit `da689ee`) y sigue ese patrón.
- `.env.example`: una sección comentada nueva, con las dos variables vacías y una frase sobre lo que hacen.
- `docs/despliegue.md`: un apartado corto que explique que la analítica es opcional, que solo mide la portada, cómo se activa y que con Umami no hace falta banner de cookies.
- Tests nuevos en `tests/Asocia.Tests/Api/` (por ejemplo, `PublicHomeAnalyticsTests.cs`), con `AsociaWebFactory`/`ApiFixture` y un `index.html` de prueba si hace falta (mira cómo lo hacen los tests que ya existen de `/` y `/app`).

## No se puede tocar
- `compose.yml`, `Dockerfile`, `Caddyfile`, los workflows y las migraciones. El `.env` ya llega entero al contenedor con `env_file`.
- El cliente React y el `index.html` fuente.

## Criterios de aceptación (con un test para cada uno)
1. Sin configuración: `GET /` devuelve el `index.html` sin ningún `data-website-id`.
2. Con configuración y la portada activa: `GET /` lleva los dos scripts antes de `</head>`, con la URL y el id configurados.
3. Con configuración: `GET /app/` y `GET /app/socios` no llevan ningún script de analítica.
4. Con configuración y la portada apagada: `GET /` sigue redirigiendo a `/app/`.
5. Una URL no `https` o un id que no es un GUID: no se inyecta nada.
6. Los valores se codifican: un id o una URL con comillas no pueden romper el atributo. Este caso queda cubierto por la validación, pero añade igualmente un test de la función que genera el HTML.
7. Un test unitario de la función del `beforeSend`, si se puede sin navegador. Si no se puede, comprueba al menos que el texto inyectado contiene la regla de `/app`.

## Al terminar
- `dotnet build` sin avisos.
- `scripts/test-cambios.sh` en verde.
- Commits en castellano en la rama. **Sin push ni merge.**
- Un informe corto: ficheros, tests y un ejemplo del `<head>` resultante.
