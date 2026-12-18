# 275 · Hexagonal: Banco

- **Módulo:** Banking · **Rama:** `task/275-hexagonal-banco` · **Depende de:** la tarea anterior del [plan 270](270-hexagonal-plan.md). Va en serie, nunca en paralelo con otra tarea del plan.

## Objetivo
Llevar a `Core/Banking` los casos de uso de escritura del módulo. Solo pueden depender de puertos: repositorios, `IUnitOfWork`, `TimeProvider` y los puertos que ya existen. EF Core queda en `Infrastructure/Banking` como adaptador.

## Hay que hacer
1. **Casos de uso que pasan a Core:** BankStatementImporter, PaymentReconciliationService y ReconciliationReviewService.
2. **Repositorios nuevos** (interfaces en Core, implementación `Ef…` en Infrastructure): IBankMovementRepository, IBankImportRepository.
3. Los parsers (IBankStatementParser) ya son adaptadores y no se tocan. ReconcilePerformanceTests no puede empeorar: si un repositorio añade consultas N+1, se arregla con métodos por lotes.
4. Las lecturas (lo que alimenta Revisar ingresos) se quedan en Infrastructure como adaptadores de lectura, implementando sus puertos de `Core`.
5. Las transacciones explícitas pasan a `IUnitOfWork.BeginTransactionAsync`. `IAssociationSettingsProvider` se sigue llamando **antes** de abrir la transacción.
6. Ampliar `ArchitectureTests` a este módulo.
7. Tests unitarios de cada caso de uso con fakes en memoria, en `tests/Asocia.Tests/Banking/UseCases/`.

## Reglas
- Sin cambios de comportamiento, API, OpenAPI, códigos de error ni migraciones. Sin dependencias nuevas.
- Los tests de integración del módulo, y los de su API, pasan **sin modificarlos**. Si alguno necesita cambios, el informe explica el motivo.
- Solo se tocan ficheros del módulo, más su registro en `Web/Modules/BankingModule.cs`, sus tests y `tests/Asocia.Tests/Architecture/`. Si hace falta tocar otro módulo, la tarea para y lo comunica.

## Al terminar
- `dotnet build` sin avisos.
- `scripts/test-cambios.sh` en verde.
- Un informe con los casos de uso movidos, los repositorios nuevos, el número de tests nuevos y los tiempos antes y después de los tests del módulo.
