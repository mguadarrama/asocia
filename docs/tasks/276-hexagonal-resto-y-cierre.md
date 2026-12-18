# 276 · Hexagonal: Resto y cierre

- **Módulo:** Auth, Email, Audit y Home · **Rama:** `task/276-hexagonal-resto-y-cierre` · **Depende de:** la tarea anterior del [plan 270](270-hexagonal-plan.md). Va en serie, nunca en paralelo con otra tarea del plan.

## Objetivo
Llevar a `Core/Auth, Email, Audit y Home` los casos de uso de escritura del módulo. Solo pueden depender de puertos: repositorios, `IUnitOfWork`, `TimeProvider` y los puertos que ya existen. EF Core queda en `Infrastructure/Auth, Email, Audit y Home` como adaptador.

## Hay que hacer
1. **Casos de uso que pasan a Core:** MagicLinkService, la cola de email (IEmailQueue y outbox), AuditLog y HomeSummaryService (lectura).
2. **Repositorios nuevos** (interfaces en Core, implementación `Ef…` en Infrastructure): IMagicLinkTokenRepository, IEmailOutboxRepository, IAuditRepository.
3. Al final: test de arquitectura estricto (ningún tipo de Infrastructure implementa un puerto de comandos de Core salvo repositorios, unidad de trabajo, consultas y adaptadores externos); actualizar AGENTS.md (estructura y sección «API y servicios»), docs/agentes/*.md y el README de tareas.
4. Las lecturas (HomeSummaryService) se quedan en Infrastructure como adaptadores de lectura, implementando sus puertos de `Core`.
5. Las transacciones explícitas pasan a `IUnitOfWork.BeginTransactionAsync`. `IAssociationSettingsProvider` se sigue llamando **antes** de abrir la transacción.
6. Ampliar `ArchitectureTests` a este módulo.
7. Tests unitarios de cada caso de uso con fakes en memoria, en `tests/Asocia.Tests/Auth, Email, Audit y Home/UseCases/`.

## Reglas
- Sin cambios de comportamiento, API, OpenAPI, códigos de error ni migraciones. Sin dependencias nuevas.
- Los tests de integración del módulo, y los de su API, pasan **sin modificarlos**. Si alguno necesita cambios, el informe explica el motivo.
- Solo se tocan ficheros del módulo, más su registro en `Web/Modules/{Auth,Email,Audit,Home}Module.cs` (los que existan), sus tests y `tests/Asocia.Tests/Architecture/`. Si hace falta tocar otro módulo, la tarea para y lo comunica.

## Al terminar
- `dotnet build` sin avisos.
- `scripts/test-cambios.sh` en verde.
- Un informe con los casos de uso movidos, los repositorios nuevos, el número de tests nuevos y los tiempos antes y después de los tests del módulo.
