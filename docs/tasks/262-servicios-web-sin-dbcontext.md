# 262 · Servicios de Web sin `AsociaDbContext` (hexagonal, retoque 1)

- **Módulo:** Auth y Members · **Ejecuta:** subagente · **Rama:** `task/262-servicios-web-sin-dbcontext` (sale de `react`)
- **Depende de:** nada. Va en paralelo con la 263 y la 264. **No crea migraciones.**

## Objetivo
Que ningún servicio de `Asocia.Web` use `AsociaDbContext`. Web es un adaptador (HTTP, cookies y textos traducidos), y el acceso a datos va en `Infrastructure`, detrás de puertos definidos en `Core`.

## Contexto
Hay dos servicios que hoy incumplen la regla:
- `src/Asocia.Web/Auth/MemberSignInService.cs`: consume el enlace mágico, guarda `LastLoginAtUtc`, lee los roles y firma la cookie.
- `src/Asocia.Web/Members/MemberInvitationService.cs`: elige a qué socios invitar, compone el email con `IStringLocalizer<MembersText>` (los `.resx` viven en Web), lo encola y guarda `InvitedAtUtc`.

## Hay que hacer
1. **Sign-in.**
   - Crear un puerto en `Core/Auth`, por ejemplo `IMemberLoginService`, con dos métodos: registrar el inicio de sesión (guardar `LastLoginAtUtc` y devolver los roles ordenados) y leer un socio con sus roles.
   - Implementarlo en `Infrastructure/Auth`.
   - Mover `SignedInMember` a `Core/Auth`.
   - `MemberSignInService` se queda en Web, porque firma la cookie y necesita `HttpContext`, pero ya sin `AsociaDbContext`.
2. **Invitaciones.**
   - Mover a `Infrastructure/Members/MemberInvitationService.cs` la selección de socios, el filtro de activos y con email, el control de `PublicBaseUrl` y la marca `InvitedAtUtc`.
   - La parte que depende de los `.resx` (componer y encolar el email en el idioma correcto) pasa a un puerto nuevo en `Core/Members`, por ejemplo `IMemberInvitationEmail`, implementado en `Web/Members`. Así los textos siguen en Web.
   - Corregir el comentario de `Infrastructure/Home/HomeSummaryService.cs` que dice que `Category` está en la capa Web.
3. Actualizar el registro de servicios en `Web/Modules/AuthModule.cs` y `Web/Modules/MembersModule.cs`.

## No hay que hacer
- Cambiar el comportamiento. Los emails, la prioridad, el idioma, la cookie y la duración de la sesión siguen igual, igual que los endpoints, los DTO y el documento OpenAPI.
- Tocar `PlatformModule.cs` ni `EmailModule.cs`. Registrar el `DbContext` y los health checks es composición, no lógica.

## Ficheros que puede tocar
- `src/Asocia.Core/Auth/**`
- `src/Asocia.Core/Members/IMemberInvitation*.cs` (incluidos los que cree)
- `src/Asocia.Infrastructure/Auth/**`
- `src/Asocia.Infrastructure/Members/MemberInvitation*.cs` (nuevos)
- `src/Asocia.Infrastructure/Home/HomeSummaryService.cs` (solo el comentario)
- `src/Asocia.Web/Auth/**`, `src/Asocia.Web/Members/**`
- `src/Asocia.Web/Modules/AuthModule.cs`, `src/Asocia.Web/Modules/MembersModule.cs`
- `src/Asocia.Web/Api/Auth/**` (solo los `using`)
- Los tests de `tests/Asocia.Tests/Auth/**` y `tests/Asocia.Tests/Members/MemberInvitation*`

## Ficheros que no puede tocar
- Migraciones, `Persistence/`, `Program.cs` y `src/Asocia.Client`.
- `Core/Fees`, `Core/Ledger`, `Core/Settings` e `Infrastructure/Fees|Ledger|Settings`, que son de las tareas 263 y 264.
- `MemberRegistryService.cs` y `CapitalContributionService.cs`, que son de la 264.

## Criterios de aceptación
- `grep -rl AsociaDbContext src/Asocia.Web` devuelve solo `Modules/PlatformModule.cs` y `Modules/EmailModule.cs`.
- `dotnet build` sin errores ni avisos.

## Tests que tienen que pasar
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Asocia.Tests.Auth.|FullyQualifiedName~Asocia.Tests.Api.Auth.|FullyQualifiedName~Asocia.Tests.Members.|FullyQualifiedName~Asocia.Tests.Api.Members.|FullyQualifiedName~ApiOpenApiTests"` en verde.
- Un test nuevo del servicio de login de Infrastructure: guarda `LastLoginAtUtc` y devuelve los roles ordenados.

## Al terminar
Hacer commit en la rama, con un mensaje en castellano. Sin push ni merge. El informe tiene que incluir:
- los ficheros cambiados;
- las interfaces nuevas;
- los tests que se han pasado, con el resultado.
