# 273 · Hexagonal: Cuotas

- **Módulo:** Fees · **Rama:** `task/273-hexagonal-cuotas` · **Depende de:** la tarea anterior del [plan 270](270-hexagonal-plan.md). Va en serie, nunca en paralelo con otra tarea del plan.

## Objetivo
Llevar a `Core/Fees` los casos de uso de escritura del módulo. Solo pueden depender de puertos: repositorios, `IUnitOfWork`, `TimeProvider` y los puertos que ya existen. EF Core queda en `Infrastructure/Fees` como adaptador.

## Hay que hacer
1. **Casos de uso que pasan a Core:** FeeChargeService, FeeTypeService, ReceiptService, ReceiptSynchronizer y RecurringFeeService.
2. **Repositorios nuevos** (interfaces en Core, implementación `Ef…` en Infrastructure): IFeeChargeRepository (con sus pagos), IFeeTypeRepository, IReceiptRepository.
3. Métodos en la entidad: FeeCharge.Cancel, RecordPayment y RemovePayment, que usen FeeRules (de la 263). La numeración de recibos sigue siendo correlativa y sin huecos: ojo con la transacción.
4. Las lecturas (FeeChargeQueryService) se quedan en Infrastructure como adaptadores de lectura, implementando sus puertos de `Core`. El PDF del recibo (PDFsharp) también es un adaptador de salida, en Infrastructure y detrás de un puerto.
5. Las transacciones explícitas pasan a `IUnitOfWork.BeginTransactionAsync`. `IAssociationSettingsProvider` se sigue llamando **antes** de abrir la transacción.
6. Ampliar `ArchitectureTests` a este módulo.
7. Tests unitarios de cada caso de uso con fakes en memoria, en `tests/Asocia.Tests/Fees/UseCases/`.

## Reglas
- Sin cambios de comportamiento, API, OpenAPI, códigos de error ni migraciones. Sin dependencias nuevas.
- Los tests de integración del módulo, y los de su API, pasan **sin modificarlos**. Si alguno necesita cambios, el informe explica el motivo.
- Solo se tocan ficheros del módulo, más su registro en `Web/Modules/FeesModule.cs`, sus tests y `tests/Asocia.Tests/Architecture/`. Si hace falta tocar otro módulo, la tarea para y lo comunica.

## Al terminar
- `dotnet build` sin avisos.
- `scripts/test-cambios.sh` en verde.
- Un informe con los casos de uso movidos, los repositorios nuevos, el número de tests nuevos y los tiempos antes y después de los tests del módulo.
