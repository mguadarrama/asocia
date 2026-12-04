# Zona: Interfaz

Razor Pages + htmx + CSS propio (`src/Asocia.Web/wwwroot/css/site.css`), sin build de Node.
Primero lee [README.md](README.md).

## Decisiones del usuario (no cambiar sin preguntar)
- **Todo el CSS va en `site.css`**: las páginas solo usan clases, sin `<style>` ni estilos
  inline nuevos. Queda un `style` suelto en `Pages/Ledger/_ClassifyCard.cshtml` de una tarea
  anterior: está pendiente pasarlo a una clase.
- **Todas las acciones se ven igual**: una acción es un botón, navegue o envíe un formulario.
  El usuario lo pidió expresamente para que Socios no se vea distinto del resto.
- **Una acción no cambia de naturaleza**: un `<a>` sigue siendo un enlace (con aspecto de
  botón) y un `<button>` sigue siendo un botón. Nunca se convierte uno en el otro.
- **Sin dependencias de interfaz**: ni frameworks CSS, ni iconos, ni CDN. La tipografía Outfit
  se sirve desde `wwwroot/fonts/outfit` para no enviar la IP de los socios a terceros.

## Sistema de botones (tarea 053)
- `button, .button` es la base: primario (verde relleno), mismo `padding`, `line-height`,
  `border-radius`, `appearance: none` y `display: inline-flex`. Así un `<a class="button">` y
  un `<button>` miden lo mismo y comparten línea base (hay un test E2E que lo comprueba).
- Variantes, siempre con la clase base:
  - `.button`: primario. **Como máximo uno por formulario o cabecera de página**.
  - `.button.secondary`: blanco con borde verde (Cancelar, Editar, Volver, Exportar,
    Activar/Desactivar, Limpiar).
  - `.button.danger`: blanco con texto y borde rojos (Borrar, Dar de baja, Deshacer una
    asignación o una conciliación, Anonimizar, Cancelar una cuota).
  - `.button.small`: tamaño compacto de las acciones de fila y de las listas.
    En el móvil no se encoge (44 px de alto); recupera su tamaño desde 48rem.
- `button[type="submit"]` **sigue siendo primario sin clase**: el formulario ya expresa que es
  la acción principal. Por eso «Guardar» no lleva modificador.
- Varios botones van en `<div class="actions">`: flex con `gap`, `flex-wrap` y sin margen
  inferior en sus hijos. Los `<form>` en línea dentro de `.actions`, `.row` o `td.row-actions`
  son `inline-flex` con `margin: 0`, así no rompen la fila ni cambian la línea base.
- `td.row-actions` sigue siendo el contenedor de las acciones de una tabla: alinea a la
  derecha, no parte la línea y sus acciones son siempre pequeñas. Aun así se les pone
  `button secondary small` / `button danger small` para que el marcado diga qué es cada una.
  La acción peligrosa va en un `<form class="danger-action">` para que la tarjeta la
  separe de las demás, como en Caja y en las cuentas técnicas de Ajustes → Roles.
- **Sin restos del sistema antiguo** (tarea 056): las páginas ya no usan `class="secondary"`
  ni `class="danger"` a secas. En `site.css` solo quedan `.button.secondary` y
  `.button.danger`; los selectores `button.secondary` / `button.danger` se quitaron porque
  no los usaba ninguna vista.
- **Siguen siendo enlaces de texto, sin `.button`**: el texto corrido, las migas, el menú, el
  pie, el nombre de un socio u otro dato de una celda que lleva a su ficha, «Ver todos» de una
  tarjeta y la paginación. Tampoco son botones las `.pill` de estado que navegan.
- Foco visible: `:focus-visible` con contorno de 3 px; sobre botón relleno se usa el verde
  oscuro y `outline-offset: 2px` para que se separe del fondo. Contraste AA en todas las
  variantes.

## Tokens del estilo «Natura»
- En `:root`: `--primary` (#1f6b47), `--primary-dark`, `--primary-soft`, `--background`,
  `--surface`, `--card`, `--border`, `--muted`, `--foreground`, y los estados
  `--ok-*`, `--warn-*`, `--info-*`, `--error-*`. No escribas colores a mano en una página.
- Importes: `--amount-positive` (verde) y `--amount-negative` (teja). En las tablas se usan
  con `td .amount-negative` o las clases `amount-positive` / `amount-negative`.
- Radios: `--radius` (1rem, tarjetas) y `--radius-control` (0.625rem, botones y campos).
  Espaciado: `--space-1` a `--space-5`. Sombra: `--shadow`.
- La cabecera es una banda verde (`--header-bg`) con el menú dentro; los desplegables son
  tarjetas blancas (`--card`) con texto oscuro.

## Filtros y campos
- Los filtros compactos van en `<form class="filters">`: una barra con `gap`, `flex-wrap` y
  fondo `--surface`. En el móvil es una columna sin scroll (etiqueta encima del campo) y el
  botón de filtrar ocupa todo el ancho; desde 48rem vuelve a ser una sola fila.
  - `.filters__field` agrupa etiqueta y campo; `.filters__search` ocupa el resto de la fila;
    `.filters__actions` alinea a la derecha los botones (Filtrar / Limpiar).
  - Los filtros de fecha secundarios van dentro de `<details class="filters__more">` con
    `<summary>Más filtros</summary>`, abierto solo cuando la página lo decide. Las fechas
    **no** cuentan como filtro activo si no se pueden leer.
- `date-input` (tag helper) pinta un `<input type="text" class="date-input">` en dd/mm/aaaa
  con `inputmode="numeric"` y `pattern`. **Ninguna página usa `type="date"`** (el navegador
  impone el formato del idioma y confunde). Hay un test que lo comprueba. En `.filters` el
  campo se estrecha a 7rem solo desde 48rem; en el móvil ocupa el ancho de su columna.
- Los estados se muestran con `.pill` (`ok`, `warn`, `info`, o sin modificador para neutro):
  pastilla redondeada, texto oscuro sobre fondo claro. Un `.pill` puede contener un enlace
  (por ejemplo, el socio de un movimiento) sin dejar de parecer un estado.
- Las tarjetas usan `.card`; las listas de acciones de una tarjeta, `.actions`.

## Menú agrupado
- Razor y React usan menús separados. Este fichero describe el de Razor, que se retiró en la 242b; el de React está en `src/Asocia.Client/src/app/navigation.ts` y desde la tarea 251 se pinta como **columna lateral plegable** (`app/layout/Sidebar.tsx`), no como barra de arriba. Ver `frontend.md`.
- Hay **un solo `<nav>`** en el DOM (los tests buscan un único enlace): no dupliques el menú
  por breakpoint. En móvil se pliega con `<details class="site-nav">` y `<summary>`, sin
  JavaScript; en escritorio el summary se oculta y `::details-content` se fuerza visible.
- Los grupos también son `<details class="nav-group">` con su panel `.nav-panel` (tarjeta
  blanca flotante en escritorio, en flujo en móvil). El grupo y el enlace actuales se marcan
  con `nav-group--current` / `nav-link--current` y `aria-current`.
- `NavigationMenuBuilder` construye los grupos y los contadores de las `.badge`. Si añades una
  página con acción en el menú, va en `NavigationItem`, no en el `.cshtml`.

## Mobile first (tarea 054)
- **La base del CSS es el móvil** (390 px de referencia) y todo lo de pantalla grande
  está en un único `@media (min-width: 48rem)` casi al final del fichero (sección 15),
  justo antes de `@media print`. No hay `max-width` en media queries.
  Si algún día hace falta un punto intermedio, se añade otro `min-width` (64rem).
  `site.css` lleva un índice de secciones al principio; mantenlo al añadir reglas.
- **Botones con el dedo:** en la base, `button` y `.button` miden 44 px de alto como
  mínimo (`min-height: 2.75rem`) y los grupos (`.actions`, `.filters__actions`,
  `td.row-actions`, `.tx-actions`) separan sus botones 8 px (`--space-2`). Desde
  48rem las acciones de fila vuelven a ser compactas (`.button.small`, 0.3rem/0.75rem)
  y el botón genérico recupera su `padding` de escritorio. Los `summary` del menú,
  los enlaces de los paneles y los `summary` de los desplegables también miden 44 px
  en el móvil.
- **Campos:** en el móvil, inputs, selects y textareas llevan `font-size: 1rem`
  (16 px) para que iOS no haga zoom al escribir; los filtros compactos también.
- **Filtros:** `.filters` en el móvil es una columna (etiqueta encima del campo), las
  dos fechas de `details.filters__more` van de dos en dos y el botón de filtrar ocupa
  todo el ancho. Desde 48rem vuelve a ser una sola fila.
- **Acciones peligrosas:** en una tarjeta (`table.stack`), `Borrar` o `Dar de baja` se
  van al otro extremo de la fila (`margin-left: auto`). Cuando el botón va dentro de un
  `<form>` (por ejemplo el borrado de Caja), el formulario lleva la clase
  `danger-action` y es él quien se separa: el `margin-left` del botón no sirve dentro
  de un `form` en línea.
- **Tablas como tarjetas (`table.stack`):** las tablas largas de datos (Socios,
  Movimientos del banco, Caja, Quién debe qué, y las cuentas técnicas de
  Ajustes → Roles desde la tarea 056) llevan `class="stack"` y cada `<td>`
  su `data-label` **con el mismo recurso que su `<th>`**. En el móvil la fila es una
  tarjeta y cada celda enseña su etiqueta con `td::before { content: attr(data-label) }`;
  la cabecera se aparta de la vista con `position: absolute` + `clip` (no con
  `display: none`) para que el lector de pantalla siga leyendo la tabla como tabla.
  Desde 48rem todo vuelve a `display: table*` y `::before` desaparece. El importe
  (`td.num`) se destaca en la tarjeta.
- **Celdas vacías:** `table.stack td:empty` no se muestra en la tarjeta (si no, sale
  una etiqueta sin dato). Por eso, cuando una celda puede quedarse sin contenido, el
  `@if` de Razor va en la misma línea del `<td>`, sin espacios ni saltos, y se vuelve
  a mostrar en escritorio.

## 390 px (móvil de referencia)
- El ancho de referencia de los tests es **390 px**. Ninguna página puede tener scroll
  horizontal: `html` y `body` llevan `overflow-x: clip`; las tablas que no son
  `table.stack` van dentro de `.table-scroll` con su propio scroll.
- Los botones no se encogen: `white-space: nowrap`; los grupos de acciones usan
  `flex-wrap`, de modo que bajan de línea en vez de desbordar.
- Los filtros y el menú se reparten en una columna; los campos de fecha de
  `.filters` se reparten de dos en dos. Al añadir una pantalla nueva, pruébala
  también a 390 px (hay tests E2E).

## Trampas conocidas
- Un `<a>` con `.button` **no** debe llevar `role="button"`: perdería su semántica de enlace.
- No metas un `<form>` suelto entre botones sin el contenedor `.actions`: el formulario
  aporta su margen y desplaza la línea base.
- `.button` aplica a cualquier elemento con la clase, también a `<summary>`. Un summary con
  `.button` esconde el triángulo (`::marker` y `::-webkit-details-marker`).
- Al imprimir el Estado de cuentas, `button` y `.button` se ocultan: las acciones no salen en
  el PDF.
- El orden de las reglas importa: `.button.secondary` y `.button.danger` van después de
  `.button`; `td.row-actions` mantiene el aspecto secundario por defecto, pero el peligro
  gana por especificidad.
- No confundas las dos «stack»: `div.stack` (Reconciliar, Clasificar) apila tarjetas y
  `table.stack` es la tabla que se vuelve tarjetas en el móvil. La utilidad es
  `.stack:not(table)` a propósito: si no, se aplicaría a la tabla y la rompería.
- A una tabla `table.stack` los tests E2E le exigen dos cosas a la vez: en el móvil cada
  `td` con su `data-label` visible y en escritorio `display: table-cell`. Si añades una
  tabla nueva que deba ser tarjetas, copia las dos.

## Tests útiles
- Integración: `FullyQualifiedName~ActionButtonsTests` recorre las páginas principales con un
  Administrador y comprueba las clases de las acciones.
- E2E: `FullyQualifiedName~ActionButtonsTests` (en `tests/Asocia.E2E/Shared`) mide altura,
  radio y línea base de un enlace y un botón contiguos, y comprueba que a 390 px no hay scroll.
- E2E: `FullyQualifiedName~MobileFirstTests` (en `tests/Asocia.E2E/Shared`) comprueba a
  390 px que las pantallas principales no desbordan, que Movimientos y Caja son tarjetas
  con la etiqueta de cada celda, que los botones miden 44 px y los campos 16 px de letra,
  y a 1280 px que las mismas tablas son tablas normales con acciones compactas.
- Filtro de la zona: `FullyQualifiedName~Shared|FullyQualifiedName~Navigation`. La suite
  completa solo se ejecuta antes de pasar a `main`.
