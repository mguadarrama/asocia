# 000 · Esqueleto del proyecto

- **Fase:** 1 · **Módulo:** todos · **Ejecuta:** subagente OpenCode (en serie, nadie más trabaja a la vez) · **Revisa:** orquestador · **Rama:** `task/000-esqueleto`, que sale de `fase-1`
- **Depende de:** nada

## Objetivo

Dejar una solución .NET 10 que compila, arranca, sirve una portada en catalán y castellano, aplica migraciones al arrancar (haciendo antes una copia de la base de datos) y tiene un test de cada tipo en verde: unitario, integración y Playwright. Sin lógica de negocio.

## Contexto

`AGENTS.md`, secciones 2 (decisiones), 5 (estructura y convenciones) y 7 (despliegue: carpeta `/data` y copia antes de migrar).

## Alcance

### Hay que hacer

**Solución y proyectos**
- `Asocia.slnx` con los cinco proyectos de la sección 5 del `AGENTS.md`. Las referencias van así: `Web → Infrastructure → Core`, y los dos proyectos de tests referencian a `Web`.
- `Directory.Build.props` en la raíz con `net10.0`, `Nullable=enable`, `ImplicitUsings=enable`, `TreatWarningsAsErrors=true` y `AnalysisLevel=latest`.
- `Directory.Packages.props` con la gestión centralizada de versiones y **solo** los paquetes aprobados en la sección 2.
- `global.json` que fije el SDK 10.0.x.
- `.editorconfig` con estilo C# estándar.
- En el `.gitignore`, añadir `.data/` y una excepción para los ficheros inventados de los tests: `!tests/**/Fixtures/**`. Ahora mismo `*.xls` y `*.pdf` se ignoran en todo el repositorio. El resto del `.gitignore` se queda igual, incluidas `datos-reales/` y `privado/`.

**Arranque (`Program.cs`)**
- `Program.cs` solo llama a un método por módulo: `AddSettings()`, `AddEmail()`, `AddMembers()`, `AddAuth()`, `AddFees()` y `AddBanking()`, y a sus `MapXxx()`. Cada método vive en `src/Asocia.Web/Modules/<Modulo>Module.cs` y en esta tarea está **vacío**. Así ninguna tarea posterior tiene que tocar `Program.cs`.
- `public partial class Program;` para que lo pueda usar `WebApplicationFactory`.

**Datos**
- Opción `Asocia:DataPath`, por defecto `/data`. En `appsettings.Development.json` apunta a `./.data` (que va en el `.gitignore`).
- `AsociaDbContext` vacío en `Infrastructure/Persistence/`, con la base de datos en `<DataPath>/app.db`.
- `DatabaseInitializer` que se ejecuta al arrancar:
  1. activa `PRAGMA journal_mode=WAL`;
  2. si el fichero ya existe **y** hay migraciones pendientes, hace una copia con `VACUUM INTO '<DataPath>/backups/app-<versión>-<yyyyMMdd-HHmmss>.db'`, que es seguro con WAL (copiar el fichero a mano no lo es);
  3. ejecuta `Database.Migrate()`.

  La versión sale de `AssemblyInformationalVersion`.
- Claves de Data Protection guardadas en `<DataPath>/keys`. Si no se guardan, las sesiones se perderían en cada reinicio del contenedor.

**Interfaz**
- `_Layout.cshtml` con cabecera, menú (vacío de momento) y selector de idioma, que guarda la elección en la cookie de cultura estándar.
- CSS propio y sencillo en `wwwroot/css/site.css`: responsive, legible en el móvil y con buen contraste. Sin frameworks CSS.
- htmx 2.x copiado en `wwwroot/lib/htmx/htmx.min.js`, con su licencia al lado. Se sirve desde la propia app, nunca desde un CDN.
- Portada `Pages/Index.cshtml` con un texto de bienvenida.
- Localización: `AddLocalization` y `RequestLocalization` con las culturas `es` y `ca`. Por ahora la cultura por defecto sale de `Asocia:DefaultCulture` (por defecto `es`); la tarea 010 hará que salga de la base de datos.
- Textos comunes en `Resources/Shared/SharedText.resx` (castellano) y `SharedText.ca.resx` (catalán), con la clase marcadora `SharedText`.
- Crear las carpetas vacías de cada módulo (`Pages/<Modulo>/`, `Resources/<Modulo>/`, `Core/<Modulo>/`, `Infrastructure/<Modulo>/`, `tests/*/<Modulo>/`) con un `.gitkeep`.

**Tests**
- `tests/Asocia.Tests`: un test unitario trivial y un test de integración con `WebApplicationFactory`, que comprueba que `/` responde 200 y que con la cookie de cultura `ca` sale el texto en catalán. Cada test usa una carpeta temporal como `DataPath`.
- `tests/Asocia.E2E`: un fixture que arranca la app en un puerto real (`WebApplicationFactory` con `UseKestrel()`, disponible en .NET 10) y un test de Playwright que abre la portada, cambia de idioma y comprueba que el texto cambia.
- En el `README.md`, cómo instalar los navegadores de Playwright (`pwsh tests/Asocia.E2E/bin/Debug/net10.0/playwright.ps1 install chromium`).

### No hay que hacer
- Entidades, interfaces de dominio ni migraciones (son de la tarea 001).
- Dockerfile, compose ni workflows.

## Ficheros que puede tocar
Todo el repositorio, salvo lo de la lista siguiente.

## Ficheros que no puede tocar
`LICENSE`, `AGENTS.md`, `docs/`, `.github/`, `Dockerfile`, `compose.yml`, `Caddyfile`. Si la estructura de la sección 5 del `AGENTS.md` no se puede seguir, para y explica por qué.

## Criterios de aceptación
1. `dotnet build` sin avisos y `dotnet test` en verde desde la raíz.
2. `dotnet run --project src/Asocia.Web` sirve la portada en castellano. Al cambiar el idioma a catalán, se ve en catalán, y la elección se mantiene al recargar. *(Playwright)*
3. La primera vez que arranca, crea `<DataPath>/app.db` en modo WAL y la carpeta `keys/`. *(integración)*
4. Con una base de datos que ya existe y migraciones pendientes, se crea una copia en `backups/` antes de migrar. Sin migraciones pendientes, no se crea ninguna. *(integración, con una migración de prueba en el propio proyecto de tests o probando el `DatabaseInitializer` por separado)*
5. Ningún texto visible en el HTML de la portada está escrito a mano en `.cshtml` o `.cs`: todo sale del `.resx`.

## Tests que tienen que pasar
- `Asocia.Tests`: `Smoke/HomePageTests`, `Persistence/DatabaseInitializerTests`.
- `Asocia.E2E`: `Smoke/LanguageSwitchTests`.

## Al terminar
Lista de comprobación del `docs/tasks/README.md`.
