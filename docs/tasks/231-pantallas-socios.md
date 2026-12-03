# 231 — Pantallas de React: Socios

Oleada 3 de la migración a API + React. Rama `task/231-pantallas-socios`, que sale de `react`. **Solo React** (`src/Asocia.Client`): no toques nada de .NET.

## Antes de empezar
Lee AGENTS.md (secciones 2, 4, 5 y 6), **`docs/agentes/frontend.md`** (convenciones obligatorias), `docs/agentes/api.md` (errores y códigos), `docs/roles.md` (quién ve qué) y las notas de zona del módulo. **Mira cómo es hoy cada pantalla en Razor** (`src/Asocia.Web/Pages/...` y su `.cshtml`): las pantallas de React tienen que hacer lo mismo, aunque con mejor experiencia de uso.

## Qué hay que hacer
Todas las pantallas de `Pages/Members`, con `/api/v1/members` (tarea 220):
- **Lista** (`/app/members`, Board): búsqueda, filtro de estado y paginación, con los mismos filtros que `Pages/Members/Index`. Desde aquí, para Secretary: exportar CSV, descargar el CSV de ejemplo e invitar a los que no han entrado nunca, con confirmación.
- **Ficha** (`/app/members/:id`, Board): los datos, el historial y las acciones según los permisos que devuelve la ficha. Cada acción, solo para el rol que la API permite:
  - Secretary: editar, dar de baja, corregir la baja, reingresar e invitar o reenviar la invitación;
  - Admin: convertir en cuenta técnica y anonimizar. **Anonimizar** pide escribir el número de socio y, si el plazo de conservación no ha pasado, marcar «El exsocio ha pedido que se borren sus datos», con el aviso.
- **Alta y edición** (`/app/members/new` y `/app/members/:id/edit`, Secretary): un formulario con los errores por campo que devuelve la API. **El email de quien tiene un rol** solo lo cambia un Admin: si la API lo dice, el campo aparece de solo lectura y con el aviso.
- **Baja, corrección de la baja y reingreso**, con el aviso de las cuotas.
- **Importar CSV** (Secretary): subir el fichero, ver la vista previa y confirmar.
- **Los menús** de la Junta llevan a estas pantallas.

## Reglas de las pantallas
- **Móvil primero:** a 390 px de ancho, todo se puede usar sin hacer scroll horizontal de la página. Las tablas pasan a tarjetas en el móvil, o se desplazan dentro de su caja.
- Usa los componentes de `src/components/ui` y los colores del tema. **Nada de colores escritos a mano** (`npm run check:colors`).
- **Textos:** del namespace `members` (ya importados del `.resx`) y de `common`. Si falta un texto, añádelo en **es y ca**.
- **Errores de la API:** con `translateApiError` y `translateFieldError`. Añade a `common.json` (es y ca), bajo `errors`, los códigos del módulo que use la pantalla (están en `docs/agentes/api.md` y en las notas de zona).
- **Datos:** TanStack Query, con claves por recurso. Después de cada acción, invalida lo que haya cambiado.
- **Estados:** carga (`skeleton`), vacío, error con reintento y acción en curso (botón desactivado).
- **Acciones destructivas o irreversibles** (anular, dar de baja, anonimizar, borrar): diálogo de confirmación con el mismo texto de aviso que la página Razor.
- **Permisos:** las rutas con `RequireRole` y los mismos roles que la política de la API. El menú (`src/app/navigation.ts`) solo muestra lo que el socio puede ver.
- **El cliente de la API es generado.** Si falta un endpoint o un campo, **no lo inventes**: para y pregunta con `ask`.

## Tests (Vitest + Testing Library)
- Por pantalla, como mínimo:
  - pinta los datos de una respuesta simulada;
  - el estado vacío;
  - un error de la API traducido;
  - cada acción llama al endpoint correcto con el cuerpo correcto.
- Simula `fetch` como en los tests que ya hay. Datos inventados.

## Ficheros que puedes tocar
`src/Asocia.Client/src/features/members/**`, `src/Asocia.Client/src/locales/{es,ca}/members.json`, `src/Asocia.Client/src/locales/{es,ca}/common.json` (solo para añadir claves), `src/Asocia.Client/src/app/App.tsx` y `src/Asocia.Client/src/app/navigation.ts` (solo tus rutas y entradas), y `docs/agentes/frontend.md` (una sección breve sobre tu módulo).

## Ficheros que NO puedes tocar
Todo .NET, `src/api/schema.d.ts` y `openapi/v1.json`, `src/components/ui` (si necesitas un componente nuevo de shadcn, pregunta), `package.json` y otros `features/*`. No hagas push ni merges.

## Terminada cuando
- En `src/Asocia.Client` pasan `npm run build` (sin errores de TypeScript), `npm test` y `npm run check:colors`.
- Todo está en commits, en castellano.

## Informe (worker_done)
- El hash del último commit.
- La lista de pantallas y rutas, con sus roles.
- Los endpoints que usa cada una.
- Lo que no se ha podido hacer, y por qué.
- Si Orca no responde, deja el informe en `TASK-231-INFORME.md`, sin commit.
