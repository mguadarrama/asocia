# 278 · Los alias de pagador pasan a IMemberRepository

- **Módulo:** Banking y Members · **Rama:** `task/278-alias-pagador-en-socios` · **Depende de:** 277. Plan general en [270](270-hexagonal-plan.md) («Si encaja, `IPayerAliasRepository` pasa a `IMemberRepository`»). Aprobada por el usuario el 2026-12-19.
- **Ejecuta:** OpenCode (subagente implementador).

## Objetivo
`MemberPayerAlias` es un hijo del agregado `Member`: tiene `MemberId` y `Member.PayerAliases`, e `IMemberRepository` ya borra los alias (`DeletePayerAliasesAsync`). Hoy hay además un repositorio aparte, `IPayerAliasRepository`, que solo usa la conciliación. La regla del proyecto es un repositorio por agregado. Con esta tarea el agregado pasa a tener un solo puerto.

## Hay que hacer
1. Añadir a `IMemberRepository` (`src/Asocia.Core/Members/IMemberRepository.cs`) los cuatro métodos de `IPayerAliasRepository`, con nombres que digan que son alias, y su comentario:
   - `Task<bool> PayerAliasExistsAsync(int memberId, string text, CancellationToken ct = default)`
   - `Task<MemberPayerAlias?> FindPayerAliasAsync(int memberId, string text, CancellationToken ct = default)`, con seguimiento
   - `void AddPayerAlias(MemberPayerAlias alias)`
   - `void RemovePayerAlias(MemberPayerAlias alias)`
2. Implementarlos en `EfMemberRepository` con el mismo código que hoy tiene `EfPayerAliasRepository`.
3. En `PaymentReconciliationService`, quitar la dependencia `IPayerAliasRepository aliases` y usar `members` (ya lo recibe).
4. **Borrar**:
   - `IPayerAliasRepository`, en `src/Asocia.Core/Banking/Reconciliation/ReconciliationPorts.cs`;
   - `src/Asocia.Infrastructure/Banking/Reconciliation/EfPayerAliasRepository.cs`;
   - su registro en `src/Asocia.Web/Modules/BankingModule.cs`.

   El usuario ha aprobado borrar estos ficheros. Si `ReconciliationPorts.cs` menciona `EfPayerAliasRepository` en algún comentario, actualízalo.
5. **Tests:**
   - `FakeMemberRepository` (`tests/Asocia.Tests/Members/UseCases/MembersFakes.cs`) implementa los métodos nuevos en memoria y respeta el índice único `(MemberId, Text)`, igual que hoy hace `FakePayerAliasRepository`.
   - En `BankingFakes.cs`, quitar `FakePayerAliasRepository`. Los tests de Banking que miraban `Aliases` o `Removed` pasan a mirar el `FakeMemberRepository` que ya usan. `FakePaymentCandidateQueryService` lee los alias desde ahí.
   - Si los tests de Banking no usan todavía `FakeMemberRepository`, adáptalos sin duplicar el fake.
   - En `tests/Asocia.Tests/Architecture/ArchitectureTests.cs`, quitar `IPayerAliasRepository` de las aserciones de Banking.
   - Un test unitario de `FakeMemberRepository` no hace falta. Sí debe seguir habiendo tests de caso de uso que cubran aprender un alias, no duplicarlo y quitarlo al deshacer.
6. Buscar con `grep` cualquier otra mención de `IPayerAliasRepository` o `EfPayerAliasRepository` (código, tests y `docs/`) y actualizarla. **No se tocan** los documentos de tareas ya hechas (`docs/tasks/27x-*.md`).

## No se puede tocar
- Migraciones y modelo de datos: no cambia nada en la base de datos.
- El cliente React y la API pública (rutas, DTO, códigos de error).
- `IMemberLoginService` y Auth: eso es la tarea 279.

## Criterios de aceptación
- No queda ninguna referencia a `IPayerAliasRepository` ni a `EfPayerAliasRepository` en `src/` ni en `tests/`.
- La conciliación aprende, no duplica y quita alias igual que antes (los tests existentes lo comprueban).
- `ArchitectureTests` en verde.

## Al terminar
- `dotnet build` sin avisos ni errores.
- `scripts/test-cambios.sh` en verde. No hace falta la batería completa.
- Un commit (o pocos) en castellano, en la rama de la tarea. **Sin push ni merge.**
- Un informe corto con: qué ficheros has cambiado y borrado, qué tests has tocado y el resultado de los tests.
