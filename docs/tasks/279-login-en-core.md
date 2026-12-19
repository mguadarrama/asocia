# 279 · El registro del inicio de sesión pasa a Core

- **Módulo:** Auth (y Members) · **Rama:** `task/279-login-en-core` · **Depende de:** 278, porque las dos tocan `IMemberRepository`, `EfMemberRepository` y `MembersFakes.cs` y van en serie. Aprobada por el usuario el 2026-12-19.
- **Ejecuta:** OpenCode (subagente implementador).

## Objetivo
`IMemberLoginService` es la última excepción del test de arquitectura: un puerto de comandos (guarda `LastLoginAtUtc`) implementado en `Infrastructure` (`src/Asocia.Infrastructure/Auth/MemberLoginService.cs`) con `AsociaDbContext`. Tiene que pasar a ser un caso de uso de `Core` que solo use puertos, y la lista `CommandPortsOutsideCore` de `ArchitectureTests` tiene que quedar vacía o desaparecer.

## Hay que hacer
1. Crear `src/Asocia.Core/Auth/MemberLoginService.cs`, que implementa `IMemberLoginService` con `IMemberRepository`, `IUnitOfWork` y `TimeProvider`:
   - **`RecordLoginAsync(member)`:**
     - Carga la ficha con seguimiento y sus roles (`members.FindWithRolesAsync(member.Id)`).
     - Pone `LastLoginAtUtc = time.GetUtcNow().UtcDateTime` en esa ficha. Si no es la misma instancia que `member`, se pone también en `member`, para que el `SignedInMember` que devuelve la web lleve el valor nuevo.
     - Guarda con `unitOfWork.SaveChangesAsync`.
     - Devuelve los roles **ordenados** (`OrderBy(r => r)`), igual que hoy.
     - Si la ficha ya no existe, devuelve una lista vacía sin guardar nada, o el comportamiento que tenga hoy el adaptador si es otro; compruébalo y deja un test.
     - Hoy `MagicLinkService` ya ha cargado la ficha en el `DbContext` del scope, así que EF devolverá la misma instancia. Comprueba que no se hace ninguna consulta de más que rompa los tests de rendimiento, si los hay.
   - **`FindAsync(memberId)`:** `members.FindWithRolesUntrackedAsync(memberId)`. Devuelve `null` si no existe, o un `SignedInMember` con los roles ordenados.
   - Si hace falta un método nuevo en `IMemberRepository`, añádelo con su comentario e impleméntalo en `EfMemberRepository` y en `FakeMemberRepository`. Intenta no necesitarlo.
2. **Borrar** `src/Asocia.Infrastructure/Auth/MemberLoginService.cs` (el usuario lo ha aprobado) y cambiar el registro en `src/Asocia.Web/Modules/AuthModule.cs` para que use la clase de `Core`.
3. En `tests/Asocia.Tests/Architecture/ArchitectureTests.cs`:
   - quitar `IMemberLoginService` de `CommandPortsOutsideCore`;
   - si la lista queda vacía, quitarla junto con su uso y su comentario;
   - actualizar el comentario del principio si habla de «la única excepción».
4. **Tests:**
   - Tests unitarios nuevos en `tests/Asocia.Tests/Auth/UseCases/`, con `FakeMemberRepository` y un `FakeUnitOfWork`, reutilizando los fakes que ya hay. Tienen que cubrir:
     - marca `LastLoginAtUtc` con la hora del `TimeProvider` y guarda;
     - devuelve los roles ordenados;
     - `FindAsync` de una ficha que no existe devuelve `null`;
     - `FindAsync` devuelve los roles ordenados.
   - `tests/Asocia.Tests/Auth/MemberLoginServiceTests.cs` (con SQLite): se queda como test de punta a punta, adaptado si hace falta. Si algún caso queda repetido exactamente por un test unitario nuevo, se puede borrar ese caso, indicando en el informe qué test lo cubre.
5. Actualizar `AGENTS.md` §5 si menciona la excepción de `IMemberLoginService`. Actualizar también cualquier documento de `docs/agentes/` que la mencione. Los `docs/tasks/27x-*.md` no se tocan.

## No se puede tocar
- Migraciones y modelo de datos.
- `MemberSignInService` (en Web) solo si hace falta, porque es el que firma la cookie y debe quedarse en Web.
- El cliente React y la API pública.

## Criterios de aceptación
- No queda ninguna clase en `Infrastructure` que implemente `IMemberLoginService`.
- `ArchitectureTests` en verde, sin excepciones de puertos de comandos fuera de `Core`.
- Entrar con un enlace mágico sigue guardando `LastLoginAtUtc` y la cookie lleva los roles ordenados (los tests de Auth existentes en verde).

## Al terminar
- `dotnet build` sin avisos ni errores.
- `scripts/test-cambios.sh` en verde. No hace falta la batería completa.
- Commits en castellano en la rama de la tarea. **Sin push ni merge.**
- Un informe corto con: ficheros cambiados y borrados, tests añadidos o borrados (con qué los cubre) y el resultado de los tests.
