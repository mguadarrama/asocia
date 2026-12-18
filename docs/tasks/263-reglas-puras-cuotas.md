# 263 · Reglas de Cuotas puras en Core (hexagonal, retoque 2)

- **Módulo:** Fees · **Ejecuta:** subagente · **Rama:** `task/263-reglas-puras-cuotas` (sale de `react`)
- **Depende de:** nada. Va en paralelo con la 262 y la 264. **No crea migraciones.**

## Objetivo
Sacar de los servicios de `Infrastructure/Fees` las reglas que no necesitan base de datos y llevarlas a una clase estática pura en `Core/Fees`, con tests unitarios sin SQLite. Es lo que ya hacen `MemberRules` y `RecurringFeePlanner`.

## Contexto
Hoy están como métodos privados en `Infrastructure`:
- `FeeTypeService.Validate` (normaliza y valida un `FeeTypeCommand`);
- `FeeChargeService.EnsureAmount`, `CleanConcept`, `CleanReason` y `CleanNotes`;
- `ReceiptService.CleanReason`;
- `RecurringFeeService.EnsureInsideMembership`;
- en `FeeChargeService.CancelAsync`, la decisión de si una cuota se puede anular: si ya está anulada lanza «ya anulada», y si tiene pagos lanza `FeeRuleCode.ChargeHasPayments`. Esta decisión se puede expresar como una función pura que recibe el estado de la cuota y si tiene pagos.

## Hay que hacer
1. Crear `src/Asocia.Core/Fees/FeeRules.cs`, una clase estática con esas reglas. Que devuelva o lance exactamente los mismos códigos y excepciones que ahora.
2. Si te resulta más claro, puedes mover el record `NormalizedFeeType` a Core.
3. Hacer que los servicios llamen a `FeeRules`. Quitar los métodos privados duplicados.
4. Crear `tests/Asocia.Tests/Fees/Rules/FeeRulesTests.cs` con tests puros, sin `AsociaWebFactory` ni base de datos, que cubran cada regla: importe con más de 2 decimales, importe ≤ 0, concepto vacío o demasiado largo, motivo vacío o demasiado largo, notas, mes fuera del periodo de alta, cuota ya anulada y cuota con pagos.

## No hay que hacer
- Cambiar el comportamiento, los códigos de error, los mensajes ni la API.
- Tocar los tests de integración que ya existen. Tienen que seguir pasando sin cambios.

## Ficheros que puede tocar
- `src/Asocia.Core/Fees/**`
- `src/Asocia.Infrastructure/Fees/**`
- `tests/Asocia.Tests/Fees/Rules/**` (nuevo)

## Ficheros que no puede tocar
Todo lo demás, en particular Web, Members, Ledger, Settings, migraciones y el cliente.

## Criterios de aceptación
- Ninguno de los métodos citados sigue como `private static` en `Infrastructure/Fees`.
- `dotnet build` sin errores ni avisos.

## Tests que tienen que pasar
`dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Asocia.Tests.Fees.|FullyQualifiedName~Asocia.Tests.Api.Fees."` en verde.

## Al terminar
Hacer commit en la rama, con un mensaje en castellano. Sin push ni merge. El informe tiene que incluir:
- los ficheros cambiados;
- las reglas movidas;
- el número de tests nuevos;
- el resultado de los tests.
