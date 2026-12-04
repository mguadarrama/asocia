# 251 — Navegación con barra lateral plegable (estilo Claude/ChatGPT)

Rama `task/251-navegacion-lateral`, que sale de `react`. Zona: `docs/agentes/frontend.md` y `docs/agentes/interfaz.md`.

## Objetivo
Cambiar la barra de arriba por una **columna lateral a la izquierda, plegable**, como la de las apps de escritorio de Claude o ChatGPT. **Todos los roles ven la misma estructura** (también el socio sin cargo): cambia solo qué entradas salen, según los permisos que ya hay en `src/app/permissions.ts`.

El usuario ya ha elegido el diseño con una maqueta: `docs/maquetas/navegacion.html`, versión «A · estilo Claude/ChatGPT». **Ábrela y léela** (HTML suelto con datos inventados; no es código de la app): la estructura, el plegado, el menú del usuario y la barra de abajo en móvil tienen que funcionar como ahí. Los colores de la maqueta no valen: usa los del tema (variables de shadcn/Tailwind, `npm run check:colors`). Los emojis de la maqueta se cambian por iconos de `lucide-react`.

## Hay que hacer
1. **Columna lateral (escritorio, `md` en adelante):**
   - Arriba: logo/inicial y nombre de la asociación (como ahora en `Header`), y un botón para **plegar/desplegar**.
   - Plegada: solo iconos, con `title`/tooltip con el nombre. Al pulsar una sección con subpáginas estando plegada, se despliega la columna y se abre la sección.
   - El estado plegado/desplegado se recuerda en el navegador (`localStorage`, clave `asocia.sidebar.collapsed`). Es una preferencia de interfaz: nada de datos de sesión ahí.
   - Grupos con título: **Inicio** (sin título), **Mi área** (Mis cuotas, Mis datos), **Socios** (`board`), **Tesorería** (`treasuryRead`: Cuotas, Banco, Caja), **Configuración** (`settingsRead`: Ajustes). Un grupo sin entradas visibles no se pinta.
   - **Subpáginas:** la sección en la que estás se despliega y enseña sus subpáginas (las rutas hijas que ya existen en `App.tsx`: Cuotas → cargos, tipos; Banco → importar, importaciones, revisar ingresos, cuentas; Caja → movimientos, clasificar, reglas, categorías, cuentas, extracto, caja; Ajustes → asociación, roles, privacidad, auditoría, emails). Cada subpágina se ve solo con la **misma política que su ruta** en `App.tsx` (por ejemplo, Importar extracto solo con `treasury`; Emails solo con `admin`). Las secciones se pueden abrir y cerrar a mano con su flecha.
   - La entrada activa se marca (la de la ruta actual y su sección).
   - Abajo: **el usuario** (iniciales, nombre y rol). Al pulsarlo, un menú con **Mis datos**, el **idioma** (lo que hoy hace `LanguageSwitcher`) y **Salir**. Plegada, solo las iniciales.
   - Sin barra de arriba. Encima del título de cada página, una línea pequeña con dónde estás (Tesorería › Caja), como en la maqueta.
2. **Móvil (por debajo de `md`):**
   - Cabecera fina: botón ☰, título de la página y las iniciales del usuario.
   - ☰ abre la misma columna (desplegada) como panel desde la **izquierda** (`Sheet`), y se cierra al navegar.
   - **Barra de abajo** con 3-5 accesos según los permisos, como en la maqueta: sin cargo → Inicio, Mis cuotas, Mis datos; con `treasury` → Inicio, Cuotas, Banco, Caja, Más; con `board` sin `treasury` → Inicio, Socios, Cuotas, Más; Admin → Inicio, Socios, Ajustes, Más. «Más» abre el panel. Si alguien tiene varios roles, gana la primera regla que encaje en este orden: Admin, `treasury`, `board`, sin cargo.
3. **La estructura del menú, en datos:** sigue saliendo de `src/app/navigation.ts` (grupos, entradas, icono, subpáginas y política de cada una). Las pantallas no cambian; quita los enlaces internos que ahora repita el menú solo si estorban, sin perder ninguna función.
4. **Accesibilidad:** `nav` con `aria-label`, `aria-current="page"` en la entrada activa, `aria-expanded` en las secciones y en el botón de plegar, se puede usar entera con teclado, y el enlace «Saltar al contenido» sigue funcionando.
5. **Textos** nuevos en `common.json` (ca y es): Mi área, Plegar menú, Desplegar menú, Más, y los que hagan falta para las subpáginas.
6. **Componentes de shadcn/ui:** puedes añadir a `src/components/ui` el componente `sidebar` de shadcn (y `tooltip` si lo usa) **solo si no necesitan dependencias npm nuevas** (`radix-ui` ya está). Si necesitan alguna, no la añadas: haz la columna con lo que ya hay y explícalo en el informe.
7. **Tests:**
   - Vitest: por cada rol (Socio, Tesorero, Secretario, Presidente, Admin), qué grupos, entradas y subpáginas ve en la columna y qué accesos hay en la barra de abajo; el plegado se guarda y se recupera; el menú del usuario cambia el idioma y sale. Ajusta o sustituye los tests de `Header`.
   - E2E: ajusta los tests de `tests/Asocia.E2E/React/**` que dependan de la barra de arriba (navegación de escritorio y móvil).

## No hay que hacer
Nada del servidor. No cambies permisos, rutas ni pantallas (salvo quitar enlaces repetidos, punto 3). No añadas los módulos futuros (Asambleas, Documentos) al menú: en la maqueta salen solo de muestra.

## Ficheros que puede tocar
`src/Asocia.Client/src/{app,features,locales}/**`, `src/Asocia.Client/src/App.tsx`, `src/Asocia.Client/src/components/ui/**` (solo para añadir `sidebar`/`tooltip`, punto 6), `tests/Asocia.E2E/React/**`, las notas de zona.

## Ficheros que no puede tocar
`package.json`, `package-lock.json`, el cliente generado (`src/api/schema.d.ts`), nada fuera de `src/Asocia.Client` y `tests/Asocia.E2E/React`.

## Terminada cuando
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- `dotnet test tests/Asocia.E2E --filter "FullyQualifiedName~React"` en verde.
- Todo en commits. Sin push ni merges.
