# 249 — Reponer los tests de tesorería que se perdieron al retirar Razor

Rama `task/249-tests-tesoreria`, que sale de `react`. Zona: `docs/agentes/tesoreria.md`. **Solo tests**: si un test nuevo destapa un fallo de verdad, no lo arregles; déjalo marcado con `Skip = "BUG: …"` y explícalo en el informe.

## Contexto
La revisión 248 (Codex) comparó los tests que borró la 242b con los que hay ahora. Estos casos de dinero se quedaron **sin cobertura**. Escríbelos contra los servicios o la API (`tests/Asocia.Tests/{Banking,Fees,Ledger}/`), no contra React. Para ver cómo eran, `git show 2fff74e:<ruta del test antiguo>`.

## Casos que hay que cubrir
1. **Confirmar una mensualidad con importe de varios meses** (doble, o varios atrasos desde el más antiguo): comprueba el saldo pendiente de **cada** mes tras confirmar. Antes: `tests/Asocia.Tests/Banking/Reconciliation/RecurringReconcileTests.cs`.
2. **Socio sin mensualidad con una sola deuda puntual:** el flujo de revisión la cobra.
3. **Confirmación masiva con mensualidades que compiten:** paga exactamente el mes sugerido y no arrastra un mes anterior.
4. **Cuota virtual:** confirmar un mes posterior a la baja se rechaza y no crea cargo; si la confirmación falla por sobrante, **se revierte el cargo virtual recién creado** (no queda en la base de datos).
5. **Reasignar un ingreso a otro socio y otro mes**, con persistencia (el pago queda en la cuota del otro socio).
6. **Deshacer un movimiento ya clasificado** (ingreso y gasto): se rechaza y conserva la categoría. Antes: `UndoCategorizedTests.cs`.
7. **Deshacer una conciliación que pagó dos cuotas** desde el detalle de la cuota: restaura las dos deudas.
8. **Rendimiento:** con muchos ingresos pendientes, la revisión y la lista de movimientos hacen un número de consultas acotado (que no crezca por fila). Antes: `ReconcilePerformanceTests.cs` e `IndexTableTests.cs`. Reutiliza el contador de consultas que usaban, si existía.
9. **Estado de cuentas:** el cierre del banco sigue la cadena de saldos cuando los ids no están en orden (si `OpeningBalance_SameDayInIdOrder_UsesBalanceChain` no cubre el cierre, añade el caso del cierre).
10. **Movimientos:** la fecha valor distinta de la fecha se devuelve bien; las descripciones del banco con `<script>` o `&` vuelven tal cual en la API (sin escapar ni romper el JSON) y la pantalla de React las pinta como texto (un test de Vitest en `MovementsPage.test.tsx` y en la caja).

## Ficheros que puede tocar
`tests/Asocia.Tests/{Banking,Fees,Ledger}/**`, `src/Asocia.Client/src/features/{banking,ledger}/*.test.tsx` y `*.cases.tsx`, `docs/agentes/tesoreria.md`.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Banking|FullyQualifiedName~Fees|FullyQualifiedName~Ledger"` en verde (salvo los `Skip = "BUG…"`, que van en el informe).
- `npm test` en verde en `src/Asocia.Client`.
- Todo en commits. Sin push ni merges.
