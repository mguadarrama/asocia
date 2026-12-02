# 212 — Sacar la lógica de las páginas de Banking a servicios

Oleada 1 de la migración a API + React (ver AGENTS.md, secciones 2 y 5, «API y servicios»). Rama `task/212-servicios-banco`, que sale de `react`. Va en paralelo con otras tareas de la misma oleada, una por módulo, y con las tareas 200 y 201: **toca solo tu módulo**.

## Objetivo
Hoy las páginas Razor de **Banking** usan `AsociaDbContext` directamente y tienen lógica de negocio dentro. La tarea siguiente creará la API de este módulo, y la API no debe repetir esa lógica. Por eso hay que moverla a **servicios** (interfaz en `src/Asocia.Core/Banking`, implementación en `src/Asocia.Infrastructure/Banking`). Así la usan a la vez las páginas Razor (hasta que desaparezcan) y la futura API.

**El comportamiento no cambia.** Es una refactorización: los tests que ya existen tienen que seguir en verde sin cambiar lo que comprueban.

## Cómo hacerlo
1. Lee AGENTS.md (secciones 2, 4, 5, 6 y 6b), `docs/agentes/README.md` y las notas de zona de tu módulo. Lee también `docs/roles.md`.
2. Por cada página de Banking:
   - **Lecturas:** consultas de servicio que devuelvan *records* de lectura (DTO) pensados para mostrar, nunca entidades de EF con seguimiento. Incluye los filtros, el orden y la paginación que haga hoy la página.
   - **Acciones:** métodos que reciben un *record* de comando y hacen todo el trabajo, con sus validaciones de negocio y en su transacción.
   - Las validaciones de negocio que hoy están en la página pasan al servicio. Los errores salen como **excepciones de dominio con un código** (enum), siguiendo el patrón que ya existe (`ReconciliationException`, `CategorizationException`, `MemberAnonymizationException`…). La página captura el código y muestra el mismo texto traducido que ahora.
   - Las validaciones de **formato** (campo obligatorio, longitud, email) pueden quedarse en la página, pero el servicio también rechaza los datos inválidos.
   - **Los permisos** se siguen comprobando en la página con las políticas. Si una regla depende de quién actúa (por ejemplo, «solo un Admin puede cambiar el email de alguien con un rol»), el servicio recibe quién actúa y la aplica, como ya se hace en los servicios que existen.
   - La página queda fina: recoge la entrada, llama al servicio y prepara la vista. **No usa `AsociaDbContext`.** Si alguna lectura trivial no tiene sentido sacarla, explícalo en el informe.
3. Reutiliza los servicios que ya existen. Amplíalos en lugar de crear otros parecidos.
4. Registra los servicios nuevos en `Modules/BankingModule.cs`.
5. **Tests:** añade tests de integración de los servicios nuevos en `tests/Asocia.Tests/Banking/`, con SQLite real, como los que ya hay. Como mínimo, uno por consulta y otro por acción, además de los casos de error con su código. Datos inventados.

**Atención:** `Pages/Banking/Reconcile` es la página más grande y delicada (confirmar pagos, repartos, excesos y crear el mes). Mantén las transacciones exactamente como están ahora (todo en una), y las reglas de `docs/agentes/tesoreria.md`: un pago nunca se reparte por más de su importe, y los movimientos no se borran desde la web.

## Ficheros que puedes tocar
`src/Asocia.Core/Banking/**`, `src/Asocia.Infrastructure/Banking/**`, `src/Asocia.Web/Pages/Banking/**`, `src/Asocia.Web/Modules/BankingModule.cs`, `tests/Asocia.Tests/Banking/**`, `tests/Asocia.E2E/Banking/**` (solo si un selector cambia sin querer; lo normal es no tocarlos) y `docs/agentes/` (las notas de tu zona: añade la lista de servicios y qué hace cada uno).

## Ficheros que NO puedes tocar
- Otros módulos: si necesitas algo de otro módulo, usa su servicio público. Si no existe, para y pregunta con `ask`.
- Migraciones y modelo de datos: **sin migraciones**. Si crees que hace falta una, pregunta.
- `Program.cs`, `PlatformModule.cs`, `AuthModule.cs`, `src/Asocia.Web/Api/**`, `src/Asocia.Client/**`, `tests/*/Support`, los `.resx` (no deberían cambiar), los paquetes, el Dockerfile, la CI y AGENTS.md.
- No hagas push ni merges.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Pasa `dotnet test --filter "FullyQualifiedName~Banking|FullyQualifiedName~Persistence"` (incluye los E2E de Playwright del módulo). **No** ejecutes la suite completa.
- Ninguna página de `Pages/Banking` usa `AsociaDbContext`, o el informe explica por qué una lo sigue usando.
- Todo está en commits (en castellano), incluidas las notas de zona.

## Informe (worker_done)
- El hash del último commit, el filtro de tests y cuántos han pasado.
- Una tabla con cada página, el servicio y los métodos que usa ahora.
- Los códigos de error nuevos.
- Todo lo que no hayas podido sacar, y por qué.
- Si Orca no responde, deja el informe en `TASK-212-INFORME.md` en la raíz de tu copia de trabajo, sin commit.
