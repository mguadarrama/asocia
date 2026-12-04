# 252 — Tipo de entidad y capital social de cada socio

Rama `task/252-capital-social`, que sale de `react`. Zona: `docs/agentes/socios-plataforma.md` (y `frontend.md` para React). **Esta tarea crea una migración**: ninguna otra tarea con migración puede ir en paralelo.

## Contexto
Asocia pasa a servir también a **cooperativas** (ver `AGENTS.md`, sección 1). Una cooperativa tiene que llevar en su libro de socios las **aportaciones a capital social** de cada socio (fecha e importe, y a veces devoluciones cuando alguien se va). Es un **módulo que se activa en la configuración**: una asociación no lo ve.

## Hay que hacer
1. **Tipo de entidad** en la configuración de la asociación (`AssociationSettings`): `EntityKind` con `Association` (por defecto) y `Cooperative`. Se ve y se cambia en **Ajustes → Asociación** (solo el Admin lo cambia, como el resto de la pantalla). Con `Cooperative` se activa el capital social.
2. **Movimientos de capital social** (entidad nueva en `Core/Members`, por ejemplo `CapitalContribution`):
   - socio, fecha (`DateOnly`), importe (`decimal`, positivo = aportación, negativo = devolución), concepto opcional, quién lo apuntó y cuándo (`CreatedAtUtc`, `TimeProvider`).
   - Servicio en `Core`/`Infrastructure` con alta, corrección y borrado, que deja rastro en el **historial del socio** (como el resto de cambios de la ficha, RGPD).
   - Regla: el saldo de un socio nunca puede quedar negativo (código de error propio).
3. **API** (`/api/v1/members/{id}/capital`, y un listado general `/api/v1/capital` con el total por socio y el total de la entidad):
   - Leer: `board` y el propio socio (lo suyo, también en `/me/profile` y en la exportación de Mis datos).
   - Apuntar, corregir y borrar: **Tesorero y Admin** (`treasury`).
   - Si la entidad no es cooperativa, los endpoints responden con un código propio (por ejemplo `capital.disabled`), no con 500.
4. **React:**
   - En la ficha del socio, un bloque **Capital social** con los movimientos, el saldo y los botones (según permiso) para apuntar, corregir y borrar.
   - En **Mis datos**, el capital del socio.
   - En la lista de socios, una columna con el saldo de capital (solo con cooperativa).
   - Exportar CSV de socios: añade la columna de capital cuando esté activo.
   - Nada de esto aparece si la entidad es una asociación.
   - Textos en ca y es.
5. **`docs/roles.md`:** añade el capital social a la tabla de Socios (quién lo ve y quién lo apunta).

## Ficheros que puede tocar
`src/Asocia.Core/{Members,Settings}/**`, `src/Asocia.Infrastructure/{Members,Settings,Persistence}/**` (una migración nueva), `src/Asocia.Web/Api/{Members,Settings}/**`, `src/Asocia.Web/Modules/**` (solo registrar lo nuevo), `src/Asocia.Web/Resources/**`, `openapi/v1.json` y el cliente generado (`npm run api:gen`), `src/Asocia.Client/src/{features/members,features/me,features/settings,locales}/**`, `tests/**` de esos módulos, `docs/roles.md`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Members|FullyQualifiedName~Settings|FullyQualifiedName~OpenApi|FullyQualifiedName~Persistence"` en verde, con tests de: permisos (cada rol), saldo negativo rechazado, historial, `capital.disabled` y la migración.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
