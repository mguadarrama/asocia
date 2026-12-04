# 248 — Revisión de cobertura tras retirar Razor (SOLO LECTURA)

**Eres revisor, no implementador.** No edites ningún fichero, no hagas commits y no crees ramas. Tu único entregable es el informe en `worker_done` (o, si Orca no responde, en `TASK-248-INFORME.md` sin commit). Esta regla manda sobre cualquier otra instrucción del encargo.

## Contexto
La tarea 242b borró las páginas Razor y, con ellas, muchos tests que las usaban (mira `git show 4c0ec9f --stat` y `git diff 2fff74e 4c0ec9f -- tests/`). Algunos de los borrados probaban **reglas de negocio** a través de la página, no solo HTML. Por ejemplo: `RecurringReconcileTests`, `UndoCategorizedTests`, `MonthlyFeeTypeTests`, `RecurringFeeMemberTests`, `MemberImportTests`, `PrivacySettingsTests`, `AssociationCultureTests`, `ReconcilePerformanceTests`, `MemberViolationTextTests` y `AccessStatusTests`/`LoginValidationTests`. También la 243 cambió los permisos (`docs/roles.md`).

## Qué hay que hacer
1. Para cada fichero de test borrado en la 242b, lee su versión antigua (`git show 2fff74e:<ruta>`) y lista los **casos de negocio** que comprobaba (no los de maquetación).
2. Para cada caso, busca si hoy lo cubre un test de servicio, de API, de Vitest o de Playwright. Cita el test que lo cubre o di «SIN COBERTURA».
3. Revisa que cada «no puede» de `docs/roles.md` tiene un test 403 en `tests/Asocia.Tests` (tarea 243). Lista los que falten.
4. Informe: una tabla «caso → test actual o SIN COBERTURA», ordenada por riesgo (dinero y permisos primero), y una propuesta corta de los tests que habría que reponer, agrupados por módulo.

No ejecutes la suite completa. Puedes ejecutar `dotnet test --filter` sobre un test concreto si necesitas comprobar algo.
