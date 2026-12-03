# 242b — Retirar las páginas Razor y htmx

Rama `task/242b-retirar-razor`, que sale de `react`. Zona: `docs/agentes/socios-plataforma.md` y `docs/agentes/frontend.md`.

## Objetivo
Desde la tarea 240, React es la interfaz. Las páginas Razor siguen compiladas y comparten las políticas de permisos con la API, así que cada cambio de permisos habría que hacerlo dos veces. Esta tarea **borra Razor y htmx** (el usuario lo ha aprobado el 2026-12-03, incluido el borrado de ficheros) y deja la API y React como única interfaz. La tarea 243 cambia después las políticas: **no cambies ninguna política aquí**.

## Hay que hacer
1. **Antes de borrar, mueve lo que siga en uso** fuera de `src/Asocia.Web/Pages/`:
   - `Pages/Members/MemberInvitationService.cs` y cualquier otro servicio, DTO o helper de `Pages/**` que use la API, los emails o los trabajos en segundo plano. Llévalo a `src/Asocia.Web/<Modulo>/` o a `Asocia.Infrastructure/<Modulo>/` si encaja allí (sin cambiar su lógica) y ajusta los `namespace`.
   - Los `.resx` que usan los emails o la API se quedan. Borra solo las claves y ficheros que ya no usa nadie (comprueba con grep).
2. **Aviso de privacidad público en React.** Hoy solo existe `Pages/Privacy.cshtml`. Crea la ruta pública `/privacy` en React (sin sesión, dentro de `AuthShell` o un layout público equivalente) que muestre el texto del aviso y el email de contacto. Si `GET /api/v1/settings/public` no trae lo necesario, añade un endpoint anónimo de solo lectura (`GET /api/v1/privacy-notice`) con su DTO y regenera el cliente (`npm run gen:api` o el script que use el proyecto). Enlázalo desde la pantalla de login y el pie.
3. **Borra:** `src/Asocia.Web/Pages/**`, `src/Asocia.Web/Navigation/**` (el menú de Razor; los badges solo si nadie más los usa), `wwwroot/css`, `wwwroot/js`, `wwwroot/lib` (htmx) y `wwwroot/fonts` si solo los usa Razor (compruébalo: React tiene los suyos en `wwwroot/app`). Quita `AddRazorPages`, `MapRazorPages`, las convenciones de carpetas, `SetCulture`, los registros de menú en `Modules/*Module.cs` y el middleware que existía solo para Razor.
4. `GET /` sigue redirigiendo a `/app/`. Las rutas antiguas de Razor (`/Members`, `/Fees`…) pueden dar 404.
5. **Todos los enlaces que salen en emails** (enlace mágico, invitación, avisos) apuntan a `/app/...`. Busca `Auth/Login`, `Auth/Verify` y rutas Razor en el código y en los `.resx`.
6. **Tests:**
   - Borra los tests de xUnit y de Playwright que prueban páginas Razor (`tests/Asocia.E2E/{Banking,Fees,Ledger,Members,Settings,Shared,Email}`, `tests/Asocia.E2E/Auth` si son de Razor, y los de `tests/Asocia.Tests` que piden HTML de Razor). Los tests de servicios y de la API se quedan.
   - Antes de borrar cada fichero de test, mira qué flujo cubre. Si es un flujo importante y no hay test de React que lo cubra (login con enlace mágico, alta de socio, baja, anonimizar, importar extracto, revisar un ingreso, clasificar, caja), añade un test de Playwright en `tests/Asocia.E2E/React/`. Pon en el informe la lista: fichero borrado → test que lo cubre ahora.
   - Test de la página `/privacy` sin sesión (Vitest y un E2E corto).
7. Actualiza `AGENTS.md` solo en la estructura de carpetas y en la tabla de decisiones: quita «Razor Pages + htmx, que se mantiene solo hasta terminar la migración», `Pages/<Modulo>/`, htmx de la lista de dependencias y la excepción de «páginas Razor de un CRUD sencillo». Nada más de `AGENTS.md`.

## No hay que hacer
- No cambies políticas ni permisos (es la tarea 243).
- No toques migraciones ni el modelo.
- No cambies `Dockerfile`, `compose.yml` ni `.github/`. Si el `Dockerfile` copia algo de `Pages/` o `wwwroot/lib`, **para y pregunta**.

## Ficheros que puede tocar
`src/Asocia.Web/**`, `src/Asocia.Infrastructure/**` (solo para recibir servicios movidos), `src/Asocia.Client/src/{features/privacy,features/auth,app,api,locales}/**`, `src/Asocia.Client/src/App.tsx`, `tests/**`, `AGENTS.md` (solo lo dicho), `docs/agentes/{socios-plataforma,frontend}.md`.

## Terminada cuando
- `git grep -n "MapRazorPages\|AddRazorPages\|htmx"` en `src/` no encuentra nada.
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests` en verde (aquí sí la del proyecto de tests unitarios entero, porque se borran muchos tests) y `dotnet test tests/Asocia.E2E --filter "FullyQualifiedName~React"` en verde.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo está en commits (puedes hacer varios). No hagas push ni merges.
