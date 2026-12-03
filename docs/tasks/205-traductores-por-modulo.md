# 205 — Traductores de excepciones por módulo (no globales)

Rama `task/205-traductores-por-modulo`, que sale de `react`. **Es urgente:** hoy hay 5 tests rojos en `react`.

## Problema
`IApiExceptionTranslator` es **global**: el registro prueba todos los traductores en orden y gana el primero que reconoce la excepción.
- `SettingsExceptionTranslator` (tarea 222) traduce `MemberAnonymizationException` y `KeyNotFoundException`.
- Como Settings se registra antes que Members, en los endpoints de `/api/v1/members` esas excepciones salen como `settings.member_not_found`, `settings.confirmation_mismatch`, etc., en lugar de `members.*`.

Fallan estos tests:
- `MembersWriteEndpointsTests`: `Invite_SystemAccount_Returns404`, `Anonymize_WrongConfirmation_ReturnsCode`, `Anonymize_WithoutSuppressionRequest_ReturnsRetentionCode` y `Anonymize_ActiveMember_ReturnsConflictCode`.
- `MembersMissingMemberTests.ActionOnMissingMember_Returns404`.

Con Banco (223) y Caja (224) pasará más: varias excepciones genéricas (`KeyNotFoundException`, `InvalidOperationException`, `ArgumentException`) son comunes a todos los módulos.

## Qué hay que hacer
- **Cada traductor se aplica solo a los endpoints de su módulo.** La forma recomendada:
  - el traductor se asocia al **grupo de rutas** del módulo con metadatos de endpoint, por ejemplo una extensión `group.WithApiExceptionTranslator<MembersExceptionTranslator>()` o un atributo de metadatos;
  - el middleware lee el endpoint actual (`HttpContext.GetEndpoint()`) y usa **solo** los traductores de sus metadatos, en orden;
  - si ninguno reconoce la excepción, se aplica lo común (`request.invalid` o `internal.error`).
- Si encuentras una forma más sencilla que deje el mismo resultado (solo los traductores del módulo del endpoint), vale. Explícalo.
- Adapta a ese mecanismo los traductores que ya existen: Members, Fees y Settings con Email y Privacy. **Sin cambiar sus códigos.**
- Actualiza `docs/agentes/api.md` (sección «Añadir un módulo», paso 4) con la nueva forma de registrarlos. Añade también una línea que diga que los tests de `ApiWebAppTests` usan su propio `wwwroot`.
- Añade tests en `tests/Asocia.Tests/Api/`: la misma excepción lanzada en dos módulos con traductores distintos da el código de cada módulo, y una excepción sin traductor da `internal.error`.

## Ficheros que puedes tocar
`src/Asocia.Web/Api/*.cs` (la base: `ApiExceptionTranslator.cs`, `ApiExceptionMiddleware.cs` y los helpers), `src/Asocia.Web/Api/{Members,Fees,Settings,Email,Privacy}/**` (solo el registro de sus traductores), `src/Asocia.Web/Modules/{ApiModule,MembersModule,FeesModule,SettingsModule,EmailModule}.cs` (solo el registro), `tests/Asocia.Tests/Api/**` y `docs/agentes/api.md`.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Pasa `dotnet test --filter "FullyQualifiedName~Api"`, con los 5 tests de arriba en verde.
- Todo está en commits. No hagas push ni merges.
