# 271 · Hexagonal: contratos comunes y piloto con Ajustes

- **Módulo:** Common y Settings · **Rama:** `task/271-hexagonal-base-y-ajustes` · **Depende de:** 262, 263 y 264. Plan general en [270](270-hexagonal-plan.md).

## Objetivo
Dejar en `main` los contratos comunes de la hexagonal y probarlos con el módulo más pequeño.

## Hay que hacer
1. Crear `Core/Common/IUnitOfWork.cs`, con `SaveChangesAsync` y `BeginTransactionAsync`. Este último devuelve un `IUnitOfWorkTransaction` con `CommitAsync` y `DisposeAsync`.
2. Implementarlo en `Infrastructure/Persistence/EfUnitOfWork.cs`, que es scoped y comparte el `AsociaDbContext` del scope. Registrarlo en el módulo de plataforma. Este es el único cambio permitido en `PlatformModule.cs`.
3. **Settings**:
   - crear repositorios para `AssociationSettings` y los roles: `IAssociationSettingsRepository` e `IMemberRoleRepository`;
   - mover a `Core/Settings` los casos de uso de escritura: `AssociationSettingsService` (la parte que guarda), `PrivacySettingsService` y `RoleAssignmentService`;
   - las lecturas y `DbAssociationSettingsProvider` (caché singleton) se quedan en `Infrastructure`.
4. Crear `tests/Asocia.Tests/Architecture/ArchitectureTests.cs`, con reflexión y sin paquetes nuevos:
   - ningún tipo de `Asocia.Core` referencia `Microsoft.EntityFrameworkCore` ni `Microsoft.AspNetCore`;
   - ningún tipo de `Asocia.Web` fuera de `Asocia.Web.Modules` tiene un constructor que reciba `AsociaDbContext`;
   - en `Asocia.Infrastructure.Settings` no quedan clases que implementen interfaces de comandos de Settings. Esta comprobación se amplía en cada tarea.
5. Escribir tests unitarios con fakes en memoria en `tests/Asocia.Tests/Settings/UseCases/`.

## Reglas
- Sin cambios de comportamiento, API ni migraciones. Sin dependencias nuevas.
- Los tests de `Settings`, `Api.Settings` y `ApiOpenApiTests` existentes tienen que pasar sin cambios.

## Al terminar
- `dotnet build` sin avisos.
- Los tests de Settings, Architecture y OpenAPI en verde.
- Un informe que diga cuántos casos de uso se han movido y si los contratos han hecho falta ajustarlos.
