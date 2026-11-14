# Zona: Tesorería

Cuotas (Fees), banco (Banking), contabilidad y caja (Ledger), e informes. Primero lee [README.md](README.md).

## Decisiones del usuario (no cambiar sin preguntar)
- **No hay concepto de «deuda» en la interfaz.** Las cuotas mensuales son **meses**: «2026-10, pendiente o pagado». Lo que debe un socio son los meses pendientes desde su fecha de alta.
- **Los movimientos del banco no se pueden borrar desde la web**, ni una línea. Sí se puede **deshacer** una asignación o una clasificación entera.
- **El mes lo decide el tesorero.** La app propone uno y el tesorero lo cambia en el desplegable: el mes de referencia y los 6 anteriores, más los pendientes más antiguos. Nunca se ofrecen meses futuros, salvo el sugerido cuando todo está pagado.
- **Cada socio puede tener su propio importe** (Member.RecurringFeeAmount): unos pagan 150 € y otros 151 o 152 €, para identificar el pago. Si está vacío, se usa el importe del tipo de cuota.
- **Pago de atrasos (tarea 050):** si el importe cubre más de un mes y hay meses pendientes anteriores al de referencia, se propone el **pendiente más antiguo**. Con una sola cuota, se propone el mes de referencia.
- **Cotitular:** es solo un dato de la ficha. No se usa para emparejar pagos: esos se asignan a mano.
- Los nombres de pagador (MemberPayerAlias) **se aprenden solos** al confirmar una asignación y se olvidan al deshacerla si ya no se usan. No hay pantalla para gestionarlos.
- No hay puntuación mínima en Revisar ingresos: se quitó a propósito.

## Cuotas mensuales
- `Core/Fees/RecurringFeePlanner.cs` es **puro**: Suggest (mes propuesto), PlanPayments (reparto de un importe: primero el mes elegido y después los pendientes por orden cronológico) y Options (el desplegable). Toda regla nueva de meses va aquí, con tests puros.
- `RecurringFeeCalendar` (dentro de `Core/Fees/IRecurringFeeService.cs`): TargetMonth tiene en cuenta FeeType.EarlyPaymentDays. Un pago hecho pocos días antes de fin de mes cuenta para el mes siguiente.
- `Infrastructure/Fees/RecurringFeeService.cs`:
  - **EnsureChargesAsync** crea los meses que faltan, desde el mes de alta hasta el **mes siguiente** al actual.
  - Se llama al arrancar y cada 24 h (RecurringFeeHostedService), al abrir Revisar ingresos y «Quién debe qué», al dar de alta o editar un socio, y al «Asignar a los socios activos sin cuota».
  - Es idempotente gracias al índice único (MemberId, FeeTypeId, PeriodStart). El concepto se guarda como `yyyy-MM`.
- **Trampa conocida:** si se adelanta una baja, los meses posteriores se **anulan**. Si después se retrasa, no se reactivan, porque «ya existen». Está pendiente.
- **Rendimiento:** EnsureChargesAsync recorre los socios uno a uno (N consultas). Revisar ingresos hace unas 500 consultas con muchos socios. ReconcilePerformanceTests mide eso: es una colección no paralela, con calentamiento y un límite de 5 s. No rompas esa prueba.
- FeeChargeStatus puede ser Pending, PartiallyPaid o Paid. Un mes puede tener varios pagos, de banco y de caja.

## Banco
- El parser es `Infrastructure/Banking/Parsers/CaixaBankXlsParser.cs` y `CaixaBankRowParser.cs`, detrás de `IBankStatementParser`. El extracto viene **del más reciente al más antiguo**.
- **Sin duplicados:** se usa TransactionFingerprint. `TransactionFingerprint.Normalize` (trim, espacios colapsados, mayúsculas y sin acentos) también sirve para las reglas de categoría. Al importar se puede indicar «desde» y «hasta».
- **Orden dentro del día:** el Id de un movimiento **no** indica su orden real. El saldo de cierre de un día se saca con `Core/Ledger/BalanceChain.cs`, que comprueba que el Balance de cada movimiento sea el anterior más su Amount. Úsalo siempre que necesites «el último saldo».
- **Emparejar:** `Infrastructure/Banking/Reconciliation/PaymentReconciliationService.cs` busca por el nombre del ordenante y el concepto (las columnas Movement y Details) y por el importe. Con cuota mensual usa TryMonthlyAllocationAsync, es decir, el planner. Pagar de más da FeeOverpaymentException, salvo que se permita.
- La página Revisar ingresos (`Pages/Banking/Reconcile.cshtml.cs`) es grande:
  - la única escritura en el GET es EnsureChargesAsync;
  - pagina de 25 en 25;
  - el buscador «Otro socio» está también ahí.
- «Asignado a» (socio y mes, o categoría) es el mismo helper en todas partes: `Pages/Ledger/MovementAssignment.cs`.

## Contabilidad y caja
- LedgerCategory tiene un Kind: Expense, Income o **Transfer**. Una categoría Transfer vale para importes positivos y negativos, en el banco y en la caja.
- CategoryRule tiene MovementKey y DetailsKey, normalizadas. Las aplica `Infrastructure/Ledger/CategorizationService.cs`.
- Al **deshacer** un movimiento Categorized se quita también la categoría (AlreadyCategorized). Ya hubo un bug con esto.
- **Caja:** está en `Infrastructure/Ledger/CashBookService.cs`.
  - Los apuntes **sí** se pueden editar y borrar.
  - Un apunte con FeePaymentId es un cobro de cuota en efectivo: no se le puede cambiar el importe ni la fecha. Al borrarlo se borra también su pago, en una transacción, y el mes vuelve a quedar pendiente.
- Un pago en efectivo **no** se puede quitar desde Cuotas: da CashPaymentRemovalException, con un texto traducido. Uno del banco da BankPaymentRemovalException. Ninguno de los dos puede acabar en un 500.
- **Estado de cuentas:** `Infrastructure/Ledger/AccountStatementReportService.cs` hace un número fijo de consultas.
  - Los traspasos (Transfer) quedan fuera de los ingresos y los gastos, pero cuentan para el saldo.
  - Se tiene que cumplir: saldo inicial + ingresos − gastos + traspasos = saldo final, en cada mes y en el total.
  - El grupo «Cuotas de socios» suma los ingresos Matched del banco y los cobros en efectivo.

## Presentación
- El dinero se muestra con `ChargePresentation.Money` y las fechas con `DateText.Format` (dd/MM/yyyy), con independencia de la cultura.
- Los campos de fecha usan `<date-input asp-for=...>`. Ninguna página usa `type="date"`, y hay un test que lo comprueba.
- Los filtros compactos van en una barra `.filters`. Las acciones de fila, en `td.row-actions` (botones pequeños). Los estados, con `.pill ok/warn/info`.

## Tests útiles
- Filtro: `FullyQualifiedName~Fees|FullyQualifiedName~Banking|FullyQualifiedName~Ledger`. La suite completa solo se ejecuta antes de pasar a main.
- Si añades una migración, los tests de la cadena de migraciones no usan nombres fijos (GetMigrations().Last()).
- Los .xls de prueba son **inventados** e imitan el formato de CaixaBank.
