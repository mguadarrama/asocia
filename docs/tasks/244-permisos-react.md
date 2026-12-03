# 244 — Menú, rutas y modo consulta en React según la matriz nueva

Rama `task/244-permisos-react`, que sale de `react`. Zona: `docs/agentes/frontend.md` y `docs/agentes/interfaz.md`.

## Objetivo
Que React enseñe a cada rol solo lo que la matriz de **`docs/roles.md`** le deja ver y hacer (léela entera). El servidor lo aplica en la tarea 243; esta tarea es solo de React.

## Hay que hacer
1. **Permisos en un solo sitio:** crea `src/app/permissions.ts` con las mismas políticas que el servidor y un hook `useCan()`:
   - `treasury` (Treasurer, Admin), `treasuryRead` (Treasurer, Secretary, President, Admin), `secretary` (Secretary, Admin), `board` (los cuatro), `settingsRead` (President, Admin), `admin` (Admin).
   - Sustituye las listas de roles que hay repartidas por las pantallas (`BOARD_ROLES`, `roles: [...]` en `navigation.ts`, `RequireRole` en `App.tsx`, comprobaciones en los componentes) por estas políticas.
2. **Menú agrupado** (`src/app/navigation.ts`, `Header`/`AppLayout`):
   - Arriba, para todos: **Inicio**, **Mis cuotas** y **Mis datos** (`/my-data`; la página es de la tarea 246: aquí solo la entrada de menú).
   - Debajo: **Socios** (`board`), **Tesorería** (`treasuryRead`) con **Cuotas** (los tipos de cuota pasan a estar dentro de Cuotas, no en el menú), **Banco** y **Contabilidad**, y **Configuración** (`settingsRead`).
   - En móvil tiene que seguir funcionando (mira los tests de `Header` y `ReactMobileTests`).
3. **Rutas:** cada ruta con la política de lectura que le toca; las de operar (importar, revisar, clasificar, nueva cuota, cobrar, nuevo socio, editar, importar socios…) con la de operar. `members/import` → `admin`, y quita su botón de la lista de socios salvo para el Admin.
4. **Modo consulta:** en las pantallas que se ven pero no se operan, no se pintan los botones ni las acciones:
   - Tesorería para Secretario y Presidente: sin Importar, Revisar, Clasificar, Nueva cuota, Cobrar, editar o borrar categorías, reglas, cuentas o apuntes de caja…
   - Socios para Tesorero y Presidente: sin Nuevo socio, Editar, Baja, Reingreso, Invitar, Exportar. **Sí** ven «Cambiar email» en la ficha de alguien con cargo y «Anonimizar» en la de un exsocio (`board`).
   - Configuración para el Presidente: los formularios en solo lectura (o como texto), sin Guardar, sin asignar roles, y sin la entrada **Emails** (cola), que es solo del Admin.
   - `useEnsureDueCharges` solo se llama con `treasury`.
5. **Cambiar el email de una persona con cargo:** en la ficha del socio, un diálogo «Cambiar email» que llama a `PUT /api/v1/members/{id}/email` (lo crea la 243). Si el cliente generado aún no lo tiene, escribe la llamada a mano en `features/members/api.ts` con un `TODO(243)` para cambiarla por el cliente generado al integrar. Traducciones en ca y es.
6. **Tests de Vitest:** para cada rol (Socio, Tesorero, Secretario, Presidente, Admin), qué entradas de menú ve; y en cada pantalla de tesorería, socios y configuración, que sin el permiso de operar no aparecen los botones. Ajusta los tests que ya existían.

## No hay que hacer
Nada del servidor. No crees la página Mis datos (es la 246) ni cambies Inicio (es la 245).

## Ficheros que puede tocar
`src/Asocia.Client/src/{app,features,locales}/**`, `src/Asocia.Client/src/App.tsx`, `tests/Asocia.E2E/React/**` (solo ajustar lo que rompa el cambio de menú), las notas de zona.

## Terminada cuando
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- `dotnet test tests/Asocia.E2E --filter "FullyQualifiedName~React"` en verde (o, si falla por algo que depende de la 243, explícalo en el informe).
- Todo en commits. Sin push ni merges.
