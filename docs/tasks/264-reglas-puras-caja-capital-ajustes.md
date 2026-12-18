# 264 · Reglas puras de Caja, Capital, Socios y Ajustes en Core (hexagonal, retoque 3)

- **Módulos:** Ledger, Members y Settings · **Ejecuta:** subagente · **Rama:** `task/264-reglas-puras-caja-capital-ajustes` (sale de `react`)
- **Depende de:** nada. Va en paralelo con la 262 y la 263. **No crea migraciones.**

## Objetivo
Igual que la 263, pero para los demás módulos: las reglas que no necesitan base de datos pasan de métodos privados en `Infrastructure` a clases estáticas puras en `Core/<Módulo>`, con tests unitarios sin SQLite.

## Contexto
Métodos privados que hoy están en `Infrastructure`:
- **Ledger:**
  - `CashAccountService`: `CleanName`, `ValidateOpeningBalance` y `ValidateOpeningDate`;
  - `LedgerCategoryService.CleanName`;
  - `CashBookService`: `CleanDescription` y `ValidateAmount`;
  - `LedgerExportService.ValidateRange`;
  - `SupportingDocumentService`: `CleanSenderEmail` y `CleanNotes`.
- **Members:**
  - `CapitalContributionService`: `ValidateAmount` y `ValidateConcept`;
  - `MemberRegistryService`: `EnsureNotAnonymized`, `Normalize`, `CheckRequired` y `CheckOptional`. Ya existe `Core/Members/MemberRules.cs`: amplíala en lugar de crear otra clase.
- **Settings:** `AssociationSettingsService.ValidateLogo`.

## Hay que hacer
1. Crear `Core/Ledger/LedgerRules.cs`, `Core/Members/CapitalContributionRules.cs` (o meter estas reglas en `MemberRules`) y `Core/Settings/AssociationSettingsRules.cs`, con las reglas citadas. Que devuelvan o lancen exactamente los mismos códigos y excepciones que ahora.
2. Hacer que los servicios las llamen. Quitar los métodos privados duplicados.
3. Escribir tests puros, sin `AsociaWebFactory` ni base de datos:
   - `tests/Asocia.Tests/Ledger/Rules/LedgerRulesTests.cs`;
   - `tests/Asocia.Tests/Members/Rules/*.cs`;
   - `tests/Asocia.Tests/Settings/Rules/*.cs`.

   Que cubran los casos límite: vacío, demasiado largo, importes con más de 2 decimales, fechas y rangos invertidos, y logo con un formato o un tamaño no válidos.

## No hay que hacer
- Cambiar el comportamiento, los códigos de error ni la API.
- Tocar los tests de integración que ya existen.

## Ficheros que puede tocar
- `src/Asocia.Core/Ledger/**`, `src/Asocia.Core/Settings/**`
- `src/Asocia.Core/Members/MemberRules.cs` y `src/Asocia.Core/Members/CapitalContribution*.cs`
- `src/Asocia.Infrastructure/Ledger/**`, `src/Asocia.Infrastructure/Settings/AssociationSettingsService.cs`
- `src/Asocia.Infrastructure/Members/CapitalContributionService.cs`, `src/Asocia.Infrastructure/Members/MemberRegistryService.cs`
- Los tests nuevos en `tests/Asocia.Tests/{Ledger,Members,Settings}/Rules/**`

## Ficheros que no puede tocar
- Fees, que es de la 263.
- Auth, Web y `MemberInvitation*`, que son de la 262.
- Migraciones y el cliente.

## Criterios de aceptación
- Ninguno de los métodos citados sigue como `private static` en `Infrastructure`.
- `dotnet build` sin errores ni avisos.

## Tests que tienen que pasar
`dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Asocia.Tests.Ledger.|FullyQualifiedName~Asocia.Tests.Members.|FullyQualifiedName~Asocia.Tests.Settings.|FullyQualifiedName~Asocia.Tests.Api.Ledger.|FullyQualifiedName~Asocia.Tests.Api.Members.|FullyQualifiedName~Asocia.Tests.Api.Settings."` en verde.

## Al terminar
Hacer commit en la rama, con un mensaje en castellano. Sin push ni merge. El informe tiene que incluir:
- los ficheros cambiados;
- las reglas movidas;
- el número de tests nuevos;
- el resultado de los tests.
