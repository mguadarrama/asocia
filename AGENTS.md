# AGENTS.md — Asocia

Guía del proyecto para **agentes de IA** (Claude Code, OpenCode, Codex/ChatGPT, Gemini CLI…) y para **personas que colaboran**. Es la única fuente de verdad: no crees `CLAUDE.md` ni `GEMINI.md` aparte. Si existiera un `CLAUDE.md`, Claude Code lo leería en lugar de este fichero.

> Estado: **fase de diseño**. Las secciones marcadas como *Por decidir* aún no tienen respuesta. No inventes decisiones para rellenarlas: pregunta.

---

## 1. Qué es este proyecto

**Asocia** es una **aplicación web open source y gratuita para asociaciones sin ánimo de lucro y cooperativas**, pensada primero para entidades de España (en particular de Cataluña, reguladas por la Llei 7/1997 d'associacions, el Codi civil de Catalunya y, las cooperativas, la Llei 12/2015 de cooperatives).

- **Un solo producto para los dos tipos de entidad** (decidido el 2026-12-04). Lo propio de las cooperativas (capital social, IVA, facturas) son **módulos que se activan en la configuración** de cada instalación, no un producto aparte. Una asociación que no los use no los ve. El revisor de cuentas no es un rol aparte: se le da el rol de Tesorero (decidido el 2026-12-04).

- **Cada asociación instala su propia copia**: su servidor, su base de datos y sus datos. No hay una plataforma central ni es multi-tenant.
- **Primera asociación piloto:** Badia d'Àger, Club Multiesportiu de Natura (un antiguo camping gestionado como asociación). Sirve de caso real para validar el diseño, pero el código tiene que valer para cualquier asociación: nada de nombres, importes ni reglas de Badia d'Àger escritos a mano en el código. Todo eso va en configuración o en la base de datos.

### Conceptos del dominio (sacados de unos estatutos tipo)
- **Socios:** alta por solicitud escrita a la Junta; baja voluntaria, por impago de cuotas o por incumplir los estatutos. Los menores no votan ni pueden ser elegidos.
- **Asamblea General:** al menos una ordinaria al año. La convocatoria es individual, con un plazo mínimo de antelación (15 días en el piloto) y con orden del día, lugar, fecha y hora. El acta se pone a disposición de los socios unos días antes de la siguiente asamblea. Hay acuerdos por mayoría simple y otros reforzados (2/3). Las delegaciones de voto se acreditan con un escrito y una copia del DNI.
- **Junta Directiva:** presidente, vicepresidente, secretario, tesorero y vocales, con mandatos limitados. Lleva libro de actas.
- **Tesorería:** cuotas de ingreso, periódicas y extraordinarias; libro de caja; el ejercicio económico es el año natural.
- **Registro de socios:** lo lleva el secretario.

Los plazos, mayorías y cargos **cambian según los estatutos** de cada asociación, así que se configuran, no se fijan en el código.

---

## 2. Decisiones tomadas

| Tema | Decisión |
|---|---|
| Nombre | **Asocia** (repositorio `asocia`, imagen `ghcr.io/<usuario>/asocia`) |
| Modelo | Una instalación por entidad (asociación o cooperativa): su servidor o su contenedor, su base de datos, su dominio y sus copias. Nunca se mezclan datos de dos entidades en una misma base de datos |
| Licencia | **AGPL-3.0**: cualquiera puede usarla gratis, y quien la modifique y la ofrezca como servicio tiene que publicar sus cambios |
| Backend | ASP.NET Core sobre **.NET 10 (LTS)** |
| Interfaz | **API + React** (decidido el 2026-12-02; Razor Pages y htmx se retiraron en la tarea 242b). Backend: **Minimal APIs** de ASP.NET Core bajo `/api/v1`, documentadas con **OpenAPI**; errores en formato `ProblemDetails` con un **código** (`code`), nunca con frases traducidas. Frontend: **React + TypeScript + Vite** en `src/Asocia.Client`, con React Router, TanStack Query, **Tailwind v4 + shadcn/ui** (sobre Radix) y `react-i18next`. El cliente de la API se **genera** a partir del documento OpenAPI (`openapi-typescript` + `openapi-fetch`). Se publica como **PWA** instalable, sin datos guardados para uso sin conexión. El aspecto visual se definirá más adelante: los colores van siempre en las variables del tema, nunca escritos a mano en las pantallas |
| Login en la API | La sesión sigue siendo una **cookie** del mismo dominio (enlace mágico). Las peticiones que cambian datos llevan el token **antiforgery** en una cabecera. Nunca tokens en `localStorage`. Si un día hay app nativa, se añadirán tokens solo para ella |
| Tests | **xUnit** para tests unitarios, de integración y de la API. **Vitest** + Testing Library para componentes de React. **Playwright** (en .NET) para tests end-to-end en navegador: cada criterio de aceptación de una tarea se escribe, si es posible, como test de Playwright |
| Base de datos | **SQLite** con EF Core, modo WAL, **una sola instancia** de la app |
| Idiomas de la interfaz | **Catalán y castellano** desde el principio (localización con ficheros `.resx`). Nunca textos de interfaz escritos a mano en el código |
| Acceso de socios | Sí: los socios entran con su cuenta, no solo la Junta |
| Login | **Solo enlace mágico por email**: el socio escribe su email y recibe un enlace de un solo uso que caduca en unos 15 minutos. Solo pueden entrar los emails que estén en el registro de socios. La sesión dura semanas en cada dispositivo. **Sin contraseñas y sin Google** (se podría añadir más adelante) |
| Bancos | **CaixaBank** (su extracto `.xls`) y **Caixa d'Enginyers** (su extracto `.xls`, que en realidad es HTML; añadido el 2026-12-07). El importador va detrás de una interfaz y detecta el banco por el contenido del fichero, así que añadir otro banco es una implementación nueva |
| Exportación para la gestoría | Un fichero **CSV** (separado por `;`, UTF-8 con BOM, que Excel abre bien) con los movimientos y sus categorías, socio o proveedor, NIF y justificante, como un libro diario sencillo. **No** se genera el formato propio de A3 (`SUENLACE.DAT`, de posiciones fijas y muy frágil) salvo que una gestoría lo pida (decidido el 2026-12-04) |
| Justificantes por email | Cada instalación puede tener un **buzón dedicado** (por ejemplo `facturas@dominio`) que la app lee por **IMAP** con MailKit. Los adjuntos quedan como justificantes pendientes y la app propone con qué movimiento del banco o de caja van; una persona lo confirma. Leer el importe con IA se valorará más adelante (decidido el 2026-12-04) |
| Web pública e intranet | En `/` una **portada pública** que cualquiera puede ver, con sus textos editables desde Ajustes y un botón de acceso para socios. La aplicación es la **intranet**, en `/app` (decidido el 2026-12-04) |
| Asambleas | La web **prepara y documenta**: convocatoria, orden del día, envío a socios, asistencia, delegaciones y acta. **No hay votación online** en la primera versión (su validez legal depende de que los estatutos la prevean) |
| Despliegue | **Docker**: imagen publicada en `ghcr.io` + `compose.yml` que cada asociación configura con un `.env` |
| Email | **SMTP genérico** (con MailKit): la app no depende de ningún proveedor y cada asociación pone el suyo en el `.env`. **Proveedor de referencia: Brevo** (francés, plan gratuito de 300 emails/día). Alternativa de pago muy barata y 100 % UE: Scaleway TEM. Los envíos pasan por una **cola en la base de datos (outbox)** con un **límite de envíos por día configurable**, para que una convocatoria a muchos socios se reparta en varios días si hace falta y no se pierda ningún email. Los enlaces mágicos tienen prioridad en la cola. El dominio tiene que tener SPF, DKIM y DMARC. **Remitente y `Reply-To` configurables por separado**: muchas asociaciones ya tienen un Gmail como correo de contacto, y las respuestas de los socios tienen que llegar ahí aunque el envío salga de otro proveedor. También se puede usar el SMTP de Gmail con una contraseña de aplicación como opción sencilla para asociaciones pequeñas, pero no es la recomendada |
| Proxy / HTTPS | Caddy, con certificados automáticos de Let's Encrypt |
| Backups | Litestream → almacenamiento compatible con S3 (OVH Object Storage, Cloudflare R2 o Backblaze B2) |
| CI/CD | GitHub Actions: compilar → tests → imagen a ghcr.io. Cada asociación despliega en su servidor con su propio workflow o a mano |
| Hosting de referencia | VPS pequeño (por ejemplo OVHcloud VPS-1). Lo documentamos como opción recomendada, pero no es obligatorio |
| Dependencias aprobadas | `Microsoft.EntityFrameworkCore.Sqlite`, `Microsoft.EntityFrameworkCore.Design`, `MailKit`, `ExcelDataReader` (+ `System.Text.Encoding.CodePages` para el `.xls`), `xunit` (+ `xunit.runner.visualstudio` y `Microsoft.NET.Test.Sdk`, necesarios para ejecutarlo), `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Playwright`, `Microsoft.AspNetCore.OpenApi`, `PDFsharp` y `MigraDoc` (recibos en PDF, licencia MIT; aprobadas el 2026-12-17). **npm** (`src/Asocia.Client`): `react`, `react-dom`, `react-router`, `@tanstack/react-query`, `i18next`, `react-i18next`, `tailwindcss`, `@tailwindcss/vite`, `radix-ui`, `class-variance-authority`, `clsx`, `tailwind-merge`, `lucide-react`, `openapi-typescript`, `openapi-fetch`, `vite`, `@vitejs/plugin-react`, `typescript`, `vitest`, `@testing-library/react`, `jsdom`, `vite-plugin-pwa` y `tw-animate-css` (las animaciones que usa shadcn/ui) (y los `@types/*` y dependencias de desarrollo que estas necesiten: `@types/react`, `@types/react-dom`, `@types/node`, `@testing-library/jest-dom`, `@testing-library/user-event`). Cualquier otra dependencia hay que consultarla |

## 3. Por decidir
- **Módulos adicionales** todavía sin valorar.
- **Facturas con IVA y Verifactu.** El usuario quiere poder emitir facturas con IVA sin implementar todavía Verifactu. Pendiente de cerrar porque, con el calendario vigente (RDL 15/2025), Verifactu es obligatorio desde el **1 de enero de 2027** para quien tributa por el Impuesto sobre Sociedades (las cooperativas) y desde el 1 de julio de 2027 para el resto, y las obligaciones de los fabricantes de software ya están en vigor. Mientras no se decida, Asocia emite **recibos** y registra el IVA de los **gastos**.

## 3a. Módulos de la primera versión (decididos)

- **Socios:** registro de socios (altas, bajas, datos, número de socio, historial), área del socio (sus datos, cuotas pagadas y pendientes, documentos) y Junta y cargos (cargos, mandatos, fechas).
- **Tesorería:** cuotas y deudas (de ingreso, periódicas y extraordinarias), importación de extractos bancarios (sección 3b), libro de caja por categorías, informes anuales (balance, liquidación y presupuesto para la asamblea) y facturas y justificantes (PDF adjunto y aprobación del presidente).
- **Asambleas y Junta:** convocatorias (orden del día y envío por email con el plazo configurado), actas (redactar, publicar y aprobar), asistencia y delegaciones (con cálculo de mayorías) y reuniones de Junta con su libro de actas.
- **Comunicación:** web pública (portada, quiénes somos, noticias y contacto), avisos a socios por email (guardados en la web) y documentos con control de quién ve qué.

**Fuera de la primera versión:** solicitud de alta online, reservas de parcelas o instalaciones, voto telemático.
- **Voto telemático:** fuera de la primera versión. Se valorará en una fase posterior (solo si los estatutos de la asociación lo permiten).

### Orden de construcción (decidido)

La primera versión se construye en cinco fases. Cada fase se apoya en las anteriores. Las tareas de cada fase están en `docs/tasks/`.

**Fase 1: la base**
- Esqueleto del proyecto y contratos compartidos: entidades, interfaces, estructura de carpetas y `DbContext`.
- Infraestructura común: traducciones ca/es, configuración de la asociación (nombre, logo, idioma por defecto…), tests de Playwright y CI.
- Cola de emails (outbox) con envío SMTP, prioridad para los enlaces mágicos y límite diario. El login la necesita, y las fases 4 y 5 la reutilizan.
- Registro de socios.
- **Roles mínimos** por socio (socio, tesorero, secretario, presidente, administrador), para saber quién puede ver y hacer qué desde el primer día (RGPD). En la fase 3 se completa con la Junta, los cargos y los mandatos.
- Login con enlace mágico.
- Cuotas y deudas.
- Importación del extracto de CaixaBank y emparejamiento de cada pago con su socio y su cuota. Los movimientos que no son cuotas se quedan como «sin clasificar» hasta la fase 2.

*Por qué primero:* es lo que más tiempo le ahorra al tesorero desde el primer día, y todo lo demás depende de los socios y las cuotas.

**Fase 2: la tesorería completa**
- Libro de caja, con ingresos y gastos por categoría (incluye clasificar los movimientos importados que no son cuotas).
- Facturas y justificantes, con el PDF adjunto y la aprobación del presidente.
- Informes anuales: balance, liquidación y presupuesto para la asamblea.

*Por qué ahora:* aprovecha los movimientos que ya se importan en la fase 1 y prepara las cuentas para la asamblea anual.

**Fase 3: el área del socio**
- Que cada socio vea sus datos y sus cuotas pagadas y pendientes (y pueda exportar sus datos, RGPD).
- La Junta y sus cargos, con mandatos y fechas.
- Los documentos (estatutos, reglamento), con control de quién ve qué.

*Por qué ahora:* con los datos de las fases 1 y 2 ya hay algo útil que enseñar a los socios.

**Fase 4: el gobierno**
- Convocatorias de asamblea: orden del día y envío por email con el plazo que toque.
- Actas: redactarlas, publicarlas y aprobarlas.
- Asistencia y delegaciones, con el cálculo de mayorías.
- Reuniones de Junta y su libro de actas.

*Por qué aquí:* necesita que ya existan los socios, el envío de emails y la Junta.

**Fase 5: la cara pública**
- Web pública: portada, quiénes somos, noticias y contacto.
- Avisos por email a los socios, que también quedan guardados en la web.

*Por qué al final:* es lo menos urgente para el día a día, y mientras tanto la asociación puede seguir con lo que tenga.

## 3b. Módulo central decidido: importación de extractos bancarios

Es la pieza central de la aplicación.

**Flujo:**
1. El **tesorero** descarga el extracto de la web del banco y lo **sube** a la aplicación.
2. La app lo **importa** y guarda cada movimiento **sin duplicados**: si se sube un extracto que se solapa con uno anterior, los movimientos repetidos no se vuelven a crear.
3. La app **propone a qué socio y a qué cuota corresponde** cada ingreso, comparando el nombre del ordenante y el concepto con los datos de los socios y el importe con el de la cuota. El tesorero confirma, corrige o asigna a mano.
4. Los movimientos que no son cuotas (agua, luz, mantenimiento, ingresos de empresas…) se **clasifican por categoría** y alimentan el libro de caja.
5. Con eso cada socio ve en su área si tiene las cuotas al día, y la Junta ve quién debe qué.

**Formato del extracto de CaixaBank** (el único soportado al principio), según el fichero de ejemplo:
- Fichero `.xls` en formato Excel antiguo (no `.xlsx`).
- Fila 1: `Moviments del compte <IBAN> (CCC: ...)`. Fila 2: `Imports expressats en euros`.
- Fila 3, cabeceras en catalán: `Data`, `Data valor`, `Moviment`, `Més dades`, `Import`, `Saldo`.
- Ordenado del más reciente al más antiguo. `Import` en positivo para los ingresos y en negativo para los gastos.
- En `Moviment` va el tipo (`TRANSF AL SEU FAVOR`, `TRASPAS`, `TRANSFER IMMEDIATA`…) **o directamente el nombre del ordenante**. En `Més dades` va el concepto o el nombre. El emparejamiento tiene que mirar las dos columnas.

**Diseño:** una interfaz del tipo `IBankStatementParser`, con una implementación para CaixaBank. Otros bancos se añaden como nuevas implementaciones, sin tocar la lógica de emparejamiento. Los tests usan un `.xls` **inventado** que imita ese formato (ver sección 4).

---

## 4. Datos reales: regla obligatoria

El repositorio es **público**. **Nunca** se suben al repo:
- extractos bancarios, IBAN ni números de cuenta reales;
- nombres, emails, teléfonos, DNI ni direcciones de personas reales;
- actas, listas de socios ni documentos internos de ninguna asociación;
- secretos: `.env`, claves, tokens o credenciales de buckets.

Para tests y ejemplos se usan **datos inventados**, con el mismo formato que los reales (por ejemplo, un `.xls` falso que imite la estructura del extracto de CaixaBank). Si un agente ve datos reales en el directorio de trabajo, **no los lee para copiarlos, no los resume en ficheros del repo y avisa**.

Como la app guarda datos personales, aplica el **RGPD**: guardar solo los datos necesarios, que cada socio pueda ver y exportar los suyos, y que el acceso a los datos de otros socios dependa del cargo.

---

## 5. Convenciones

- **Idioma:**
  - Los agentes responden **en castellano**.
  - La documentación (README, este fichero, guías) va en **castellano**.
  - El código (nombres de clases, métodos, variables) va en **inglés**, como es habitual en .NET. Los términos del dominio que no tienen buena traducción se pueden dejar en castellano o catalán si así se entienden mejor (por ejemplo, `Acta`).
  - Mensajes de commit en **castellano**, cortos y en presente ("Añade importador de CaixaBank").
- **Estructura** (la define el orquestador, ver sección 6b):
  ```
  Asocia.slnx
  src/
    Asocia.Core/             núcleo: dominio y casos de uso, sin EF Core ni ASP.NET
      Common/                IUnitOfWork, IUnitOfWorkTransaction y UniqueConstraintException
      <Modulo>/              entidades con comportamiento, <Modulo>Rules (reglas puras),
                             casos de uso (implementan I<Algo>Service) y puertos:
                             de entrada (I<Algo>Service) y de salida (I<Agregado>Repository,
                             I<Algo>QueryService, email, almacenamiento, reloj…)
    Asocia.Infrastructure/   adaptadores de salida: EF Core, SMTP, IMAP, parsers de bancos y PDF
      Persistence/           AsociaDbContext, EfUnitOfWork, configuraciones y Migrations/
      <Modulo>/              Ef<Agregado>Repository, lecturas (<Algo>QueryService) y
                             adaptadores externos del módulo
    Asocia.Web/              adaptador de entrada: API y Program.cs
      Api/<Modulo>/          endpoints /api/v1 del módulo (Minimal APIs) y sus DTO
      Modules/<Modulo>Module.cs   AddXxx() / MapXxx() del módulo
      Resources/<Modulo>/    <Modulo>Text.resx (castellano) y <Modulo>Text.ca.resx (catalán): solo emails y textos del servidor
    Asocia.Client/           React + TypeScript + Vite (se compila a Asocia.Web/wwwroot/app)
      src/api/               cliente generado desde OpenAPI (no se edita a mano)
      src/components/ui/     componentes de shadcn/ui
      src/features/<modulo>/ pantallas, hooks y tests del módulo
      src/locales/<es|ca>/<modulo>.json   traducciones del módulo
  tests/
    Asocia.Tests/<Modulo>/   xUnit: unitarios e integración (SQLite)
      <Modulo>/UseCases/     casos de uso con fakes en memoria (<Modulo>Fakes.cs), sin SQLite
      Architecture/          reglas de la arquitectura hexagonal (reflexión)
    Asocia.E2E/<Modulo>/     Playwright
  ```
  Nombres de módulo (en inglés): `Settings`, `Email`, `Members`, `Auth`, `Fees`, `Banking`. Las fases siguientes añadirán `Ledger`, `Invoices`, `Reports`, `Board`, `Documents`, `Assemblies`, `PublicSite`…
- **Arquitectura hexagonal** (decidida el 2026-12-18; hecha en las tareas 262–276, plan en `docs/tasks/270-hexagonal-plan.md`):
  - `Core` es el núcleo y no depende de nada: tiene entidades con comportamiento, reglas puras (`<Modulo>Rules`), casos de uso de escritura y puertos (`I<Algo>Service` de entrada; `I<Agregado>Repository`, `IUnitOfWork`, email, almacenamiento y reloj de salida).
  - `Infrastructure` solo tiene adaptadores: repositorios EF (uno por agregado, nunca genéricos), consultas de lectura (`I…QueryService` con EF, sin repositorios), SMTP, IMAP, parsers de bancos y PDF.
  - `Web` es el adaptador de entrada: endpoints, cookie y textos `.resx`. No usa `AsociaDbContext` fuera de `Modules/`.
  - Las lecturas (`I…QueryService` y las pocas lecturas con nombre `I…Service`, como `IHomeSummaryService`) se quedan en `Infrastructure`. Si un puerto de entrada mezcla lecturas y comandos, el caso de uso de `Core` reenvía las lecturas a su `I…QueryService`.
  - Los casos de uso guardan con `IUnitOfWork` (nunca un `SaveChanges` por repositorio) y abren las transacciones con `IUnitOfWork.BeginTransactionAsync`, que admite anidamiento. «Hoy» sale de `IAssociationClock`, y se pide **antes** de abrir la transacción.
  - Las reglas que no necesitan base de datos se prueban con tests unitarios sin SQLite. Los casos de uso se prueban con repositorios falsos en memoria, en `tests/Asocia.Tests/<Modulo>/UseCases/`. `tests/Asocia.Tests/Architecture/` comprueba las reglas en todos los módulos y sus subespacios: un puerto nuevo que `Infrastructure` o `Web` implementen tiene que ser un repositorio, una lectura o un adaptador de salida conocido, o el test falla.
- **API y servicios:** los endpoints de la API son finos: validan la entrada, comprueban la política de autorización y llaman a un servicio. Nunca usan `AsociaDbContext` directamente salvo para lecturas sencillas de un solo módulo. La lógica que reutiliza otro módulo, la que reparte dinero o cambia estados, y las reglas que haya que probar sin interfaz, van en un caso de uso: interfaz e implementación en `Core/<Modulo>`, que solo usa puertos; sus repositorios y lecturas se implementan con EF en `Infrastructure/<Modulo>`. Las lecturas puras pueden implementarse directamente en `Infrastructure/<Modulo>`.
- **Dinero:** `decimal` en el dominio. En la base de datos se guarda como céntimos (`INTEGER`) con un conversor global, porque SQLite no suma ni ordena bien los `decimal`.
- **Fechas:** `DateOnly` para fechas sin hora. Los instantes se guardan como `DateTime` en UTC, con sufijo `Utc` en el nombre (`CreatedAtUtc`). La hora actual se obtiene siempre de `TimeProvider`, nunca de `DateTime.Now`, para poder controlarla en los tests.
- **Genérico:** el código vale para cualquier asociación. Ningún nombre, importe, texto, IBAN ni regla de una asociación concreta va en el código ni en los tests. Los datos de prueba son inventados.
- **Migraciones EF Core:** se aplican al arrancar (`Database.Migrate()`). **Nunca se edita una migración que ya se ha publicado**: se crea una nueva.
- **SQLite:** la base de datos vive en un volumen (`/data`), nunca dentro de la imagen.
- **Configuración por asociación** (nombre, logo, plazos de convocatoria, mayorías, cuotas…): en la base de datos o en `appsettings`/variables de entorno, nunca en el código.

## 6. Cómo trabajar (agentes y personas)

Antes de dar un cambio por terminado:
1. `dotnet build` sin errores ni avisos nuevos.
2. En local, **solo los tests de tu tarea** en verde (`scripts/test-cambios.sh` los elige según lo que has cambiado). **La batería completa la ejecuta GitHub**, con la CI de cada push; en local solo se ejecuta si la persona responsable lo pide (`scripts/test-cambios.sh --todo`). Nada llega a `main` sin la CI en verde (decidido el 2026-12-17).
3. Si cambias el modelo de datos, crea una migración nueva.
4. Si cambias textos de la interfaz, actualiza **los dos idiomas** (ca y es).

**Los agentes deben preguntar antes de:**
- hacer `git push`, abrir PRs o crear releases;
- añadir paquetes NuGet o cualquier dependencia nueva;
- modificar o borrar migraciones existentes;
- cambiar el `Dockerfile`, el `compose.yml`, el `Caddyfile`, la configuración de Litestream o los workflows de `.github/`;
- borrar ficheros;
- tomar cualquier decisión de la sección 3.

**Lo que los agentes pueden hacer sin preguntar:** leer el código, compilar, ejecutar los tests, crear ramas locales y editar código y tests dentro de lo que se les ha pedido.

## 6b. Desarrollo con varios agentes

El proyecto se desarrolla con un **agente orquestador** (Claude Code), que divide el trabajo en tareas pequeñas, y **subagentes implementadores** (OpenCode), que hacen cada tarea. Todos leen este fichero.

El orquestador **no usa sus propios subagentes** (por ejemplo, la herramienta de subagentes de Claude Code) para implementar: las tareas se lanzan siempre con OpenCode (`opencode run --worktree task/NNN-nombre`). Si OpenCode no está disponible, el orquestador pregunta antes de buscar otra vía.

**Orquestador:**
- Antes de lanzar trabajo en paralelo, define y deja en `main` los **contratos compartidos**: entidades del dominio, interfaces (`IBankStatementParser`…), estructura de carpetas y `DbContext`. Los subagentes no los cambian por su cuenta.
- Cada tarea se escribe en `docs/tasks/NNN-nombre.md` con: objetivo, ficheros que puede tocar, ficheros que no puede tocar, criterios de aceptación y tests que tienen que pasar.
- Tareas pequeñas y **verticales**: un caso de uso completo (modelo → lógica → página → test), no "todas las entidades" de golpe.
- Integra el trabajo de los subagentes: revisa el código y el informe de tests, compila y no repite en local los tests que el subagente ya ha pasado. La batería completa la pasa la CI. **El merge a `main` lo aprueba una persona.**

**Subagentes:**
- Una tarea = una rama (`task/NNN-nombre`), y si es posible un *git worktree* propio.
- Solo tocan los ficheros que dice su tarea. Si necesitan cambiar un contrato compartido, **paran y lo comunican**: no lo cambian.
- No hacen push, no hacen merge y no añaden dependencias.
- Terminan con `dotnet build` y los tests de su tarea en verde, y un resumen de lo que han hecho. No pasan la batería completa.

**Puntos de conflicto (en serie, nunca en paralelo):**
- **Migraciones de EF Core:** solo una tarea a la vez puede crear una migración. Si dos ramas generan migraciones en paralelo, el snapshot del modelo entra en conflicto.
- **Ficheros de traducciones (`.resx` y `src/locales/*/<modulo>.json`):** cada módulo tiene sus propios ficheros, para que dos tareas no editen el mismo.
- **`package.json`, `package-lock.json`, el router de React, el cliente generado de la API y `src/components/ui`:** son contratos compartidos. Solo los cambia la tarea que lo tenga indicado; el resto pide el cambio al orquestador.
- **`Program.cs` y el registro de servicios:** cada módulo se registra con su propio método de extensión (`AddTesoreria()`, `AddSocios()`…), y `Program.cs` solo los llama.

## 7. Despliegue (resumen)

```
Internet → Caddy (HTTPS) → app ASP.NET (contenedor) → /data/app.db (volumen)
                                              └→ Litestream → bucket S3
```

**Lo que publica este repositorio** en cada versión (tag `vX.Y.Z`):
- Imagen Docker en `ghcr.io` con tags de versión (`1.4.2`, `1.4`) y `latest`.
- En la *release* de GitHub: `compose.yml`, `Caddyfile`, `.env.example` y un `install.sh`.

**Lo que hace cada asociación:**
1. Contrata un VPS pequeño con Linux.
2. Ejecuta `install.sh`, que instala Docker, descarga los ficheros y le pide los datos del `.env`: dominio, datos SMTP de su proveedor de email (por ejemplo Brevo) y bucket de backups.
3. `docker compose up -d`.
4. **Fija la versión** en el `.env` (`APP_VERSION=1.4.2`), nunca `latest` en producción. Para actualizar: cambiar la versión → `docker compose pull && docker compose up -d`.
5. Opcional: desplegar automáticamente desde su propio repo privado con GitHub Actions por SSH (así lo hace la asociación piloto).

**Antes de aplicar migraciones**, la app guarda una copia de la base de datos (`/data/backups/app-<versión>-<fecha>.db`), para poder volver atrás si una actualización falla. Esto se suma a Litestream.

---

## 8. Para colaboradores humanos

- Abre un issue antes de empezar algo grande, sobre todo si toca la sección 3.
- Tu cambio tiene que pasar las mismas comprobaciones de la sección 6.
- Lee la sección 4 antes de tu primer commit: no subas datos reales nunca.
- Al contribuir, aceptas que tu código se publica bajo AGPL-3.0.
