# 224 — API de Ledger (/api/v1/cash-accounts`, `/api/v1/cash-entries`, `/api/v1/ledger-categories`, `/api/v1/category-rules` y `/api/v1/account-statement)

Oleada 2 de la migración a API + React. Rama `task/224-api-caja`, que sale de `react`. Va en paralelo con la API de otros módulos: **toca solo tu módulo**.

## Antes de empezar
Lee AGENTS.md (secciones 2, 4, 5, 6 y 6b), **`docs/agentes/api.md`** (convenciones obligatorias de la API), `docs/roles.md` (quién puede hacer qué) y las notas de zona de tu módulo en `docs/agentes/`.

## Objetivo
Exponer por la API **todo lo que hoy se puede hacer desde las páginas Razor de `Pages/Ledger`**, usando los servicios que se sacaron en la oleada 1 (`src/Asocia.Core/Ledger` y `src/Asocia.Infrastructure/Ledger`). Con esta API, la oleada 3 hará las pantallas de React sin tocar .NET.

## Cómo hacerlo
1. **Haz un inventario** de cada página de `Pages/Ledger`: qué muestra (lecturas, filtros, orden, paginación, exportaciones) y qué acciones tiene (los `OnPost…`). Pon la tabla en el informe.
2. **Por cada lectura y cada acción, un endpoint** en `src/Asocia.Web/Api/Ledger/` (`LedgerEndpoints.cs` y los DTO como `record`), con las convenciones de `docs/agentes/api.md`:
   - rutas `/api/v1/cash-accounts`, `/api/v1/cash-entries`, `/api/v1/ledger-categories`, `/api/v1/category-rules` y `/api/v1/account-statement/...`, en plural y kebab-case;
   - `WithName` (único y con prefijo del módulo), `WithTags("Ledger")` y sus `Produces` y `ProducesProblem`.
3. **Endpoints finos:** validan la forma de la entrada (`validation.failed` con códigos por campo), comprueban la política y llaman al servicio. **Nada de lógica de negocio en el endpoint**, y nada de `AsociaDbContext` salvo lecturas triviales que ya hagan así los servicios. Si falta algo en un servicio, amplíalo en `Core/Ledger` y `Infrastructure/Ledger`.
4. **Permisos exactamente iguales que en las páginas:** la misma política (`Policies.*`) y las mismas reglas por persona que aplican los servicios (por ejemplo, quién puede cambiar qué). Compruébalo con `docs/roles.md`. **Por cada endpoint, un test de 403** con un rol que no debe poder.
5. **Errores de dominio:** crea un `IApiExceptionTranslator` en `Api/Ledger/` que convierta las excepciones con código del módulo en ProblemDetails con `code` estable (`<modulo>.<codigo_en_snake_case>`, por ejemplo `fees.type_has_charges`) y el estado HTTP que toque (404, 409 o 400). Tradúcelas también si el módulo todavía lanza `ArgumentException`, `KeyNotFoundException` o `InvalidOperationException` que conoces (mira las notas de zona). **No cambies esas excepciones.** Lista todos los códigos en el informe y en las notas de zona.
6. **Ficheros** (subir un extracto, importar CSV, exportar): las subidas, con `multipart/form-data` y el mismo límite de tamaño y validación que la página. Las descargas, con `Results.File` y el mismo nombre de fichero. Las peticiones `multipart` también pasan por el CSRF del grupo.
7. **Fechas y dinero:** como dice `docs/agentes/api.md`: `DateOnly` como `"yyyy-MM-dd"` y el dinero como número JSON.
8. Registra los endpoints desde el `MapLedger()` de `Modules/LedgerModule.cs`, con `endpoints.ApiV1().MapLedgerApi()`, y el traductor de excepciones en `AddLedger()`. **No toques `ApiModule.cs`.**
9. **Regenera `src/Asocia.Client/openapi/v1.json`** con `ASOCIA_UPDATE_OPENAPI=1`, como explica api.md. **No ejecutes `npm run api:gen`**: eso lo hace el orquestador al integrar.

## Además
- Son 12 páginas. Hazlas por grupos, con un commit por grupo.
- **El Estado de cuentas** con los mismos filtros y totales que la página.
- **El nombre del socio en un apunte de caja** sale de su ficha, no de la descripción (decisión de la tarea 060).

## Tests (xUnit, en `tests/Asocia.Tests/Api/Ledger/`)
- Usa `tests/Asocia.Tests/Api/ApiFixture.cs` y no lo cambies. Si necesitas una ayuda, créala en tu carpeta.
- Por cada endpoint, como mínimo:
  - el caso feliz;
  - 401 sin sesión;
  - 403 con un rol sin permiso;
  - un error de validación o de dominio con su `code`.
- **Datos inventados.**

## Ficheros que puedes tocar
`src/Asocia.Web/Api/Ledger/**`, `src/Asocia.Web/Modules/LedgerModule.cs`, `src/Asocia.Core/Ledger/**` y `src/Asocia.Infrastructure/Ledger/**` (solo para ampliar servicios), `src/Asocia.Client/openapi/v1.json` (solo regenerarlo), `tests/Asocia.Tests/Api/Ledger/**` y `docs/agentes/` (las notas de tu zona y, en `api.md`, solo una línea en una sección «Módulos» con la ruta base y el fichero).

## Ficheros que NO puedes tocar
Las páginas Razor (siguen funcionando igual), `ApiModule.cs`, `Api/*.cs` (la base común), `ApiFixture.cs`, otros módulos, migraciones, `src/Asocia.Client` (salvo `openapi/v1.json`), paquetes y AGENTS.md. No hagas push ni merges.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Pasa `dotnet test --filter "FullyQualifiedName~Api.Ledger|FullyQualifiedName~Ledger"`.
- Pasa el test de OpenAPI con el fichero regenerado.
- Todo está en commits, en castellano.

## Informe (worker_done)
- El hash del último commit, el filtro y el número de tests.
- La tabla «página → endpoints».
- La lista de códigos de error.
- Las ampliaciones de servicios.
- Lo que no se ha podido exponer, y por qué.
- Si Orca no responde, deja el informe en `TASK-224-INFORME.md`, sin commit.

## Arreglo previo (hazlo primero, en un commit aparte)
Desde la tarea 205, cada módulo asocia su traductor de excepciones a su grupo de rutas con `WithApiExceptionTranslator<T>()` (ver `docs/agentes/api.md`). La API de Banco (223) se integró antes y no lo hace: hoy fallan 3 tests de `Api.Banking` (`Rename_UnknownAccount_ReturnsAccountNotFound`, `Confirm_AlreadyReviewed_Returns409` y `Confirm_UnknownTransaction_Returns404`), que dan 500 en lugar del código `banking.*`.
- Asocia `BankingExceptionTranslator` a los endpoints de Banco igual que lo hacen Members y Fees. Para esto puedes tocar `src/Asocia.Web/Api/Banking/**` y `Modules/BankingModule.cs`.
- Si el traductor de Banco filtraba por ruta (porque antes era global), quita ese filtro: ya no hace falta.
- Si los endpoints de confirmar capturaban a mano `FeeOverpaymentException` y `FeeChargeOutsideMembershipException`, pueden seguir así. No lo cambies si los tests pasan.
- Pasa `dotnet test --filter "FullyQualifiedName~Api.Banking"`.

En tu módulo usa desde el principio `WithApiExceptionTranslator<LedgerExceptionTranslator>()`, nunca un traductor global.
