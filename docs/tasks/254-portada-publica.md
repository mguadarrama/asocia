# 254 — Portada pública y acceso a la intranet

Rama `task/254-portada-publica`, que sale de `react`. Zonas: `docs/agentes/frontend.md`, `docs/agentes/interfaz.md` y `docs/agentes/socios-plataforma.md`. **Esta tarea crea una migración**: no puede ir en paralelo con otra que también la cree.

## Objetivo
Que cada instalación tenga en **`/`** una **portada pública** que cualquiera puede ver sin entrar, y que la aplicación de ahora quede como **intranet** en `/app`, con un botón «Acceso socios» desde la portada. Es el primer paso de la web pública de la fase 5 (`AGENTS.md`, sección 3a): solo la portada, sin noticias ni más páginas.

## Hay que hacer
1. **Contenido editable** (en `AssociationSettings` o en una entidad propia en `Core/Settings`):
   - texto de presentación (quiénes somos), en **castellano y catalán** por separado (si falta uno, se enseña el otro);
   - datos de contacto: email (por defecto el de contacto que ya existe), teléfono y dirección, opcionales;
   - un interruptor **«Portada pública activa»**: apagado, `/` lleva directamente a la intranet como ahora.
   - Se edita en **Ajustes → Portada** (página nueva; solo el Admin guarda, el Presidente lo ve en modo consulta, como el resto de Ajustes).
   - El texto es **texto plano con saltos de línea** (nada de HTML: se pinta como texto, igual que el aviso de privacidad).
2. **API:** `GET /api/v1/public/home` sin sesión (nombre, logo, texto en el idioma pedido, contacto); y la lectura y escritura para Ajustes con los permisos de siempre.
3. **La portada** (React, ruta pública fuera del layout de la intranet):
   - Cabecera con logo y nombre, selector de idioma y botón **«Acceso socios»** (a `/app/login`, o a `/app` si ya hay sesión).
   - Presentación, contacto y el enlace al aviso de privacidad. Pie con «Hecho con Asocia» y enlace al repositorio.
   - Responsive y accesible. Colores solo del tema.
   - Decide la forma más sencilla de servir `/` con lo que hay (la app de Vite está bajo `/app`): por ejemplo, que el servidor responda `/` con el `index.html` de la app y React pinte la portada, o redirigir. Explícalo en el informe. Lo que no puede pasar: que `/api`, `/app` o los ficheros estáticos dejen de funcionar, ni que la caché del PWA impida ver los cambios de la portada.
4. **Textos** de la interfaz nuevos en ca y es.

## Ficheros que puede tocar
`src/Asocia.Core/Settings/**`, `src/Asocia.Infrastructure/{Settings,Persistence}/**` (una migración nueva), `src/Asocia.Web/{Api/Settings,Api/Public,Modules,Resources}/**`, `src/Asocia.Web/Program.cs` (solo si hace falta para servir `/`), `openapi/v1.json` y el cliente generado (`npm run api:gen`), `src/Asocia.Client/src/{app,features,locales}/**`, `src/Asocia.Client/src/App.tsx`, `src/Asocia.Client/vite.config.ts` (solo si hace falta), `tests/**` de esos módulos, `tests/Asocia.E2E/React/**`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Settings|FullyQualifiedName~Api|FullyQualifiedName~OpenApi|FullyQualifiedName~Persistence"` en verde, con tests de: lectura pública sin sesión, permisos de edición, idioma de respaldo, interruptor apagado.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Un E2E: entrar en `/` sin sesión, ver la portada y llegar al login con «Acceso socios». `dotnet test tests/Asocia.E2E --filter "FullyQualifiedName~React"` en verde.
- Todo en commits. Sin push ni merges.
