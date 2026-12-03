# 247 — Registro de exportaciones y de acciones del Admin, aviso de cambio de email y estado de la invitación

Rama `task/247-auditoria`, que sale de `react` (con 243 y 244 integradas). **Es la única tarea que puede crear una migración en este momento.** Zona: `docs/agentes/socios-plataforma.md`.

## Objetivo
Completar las protecciones que pide **`docs/roles.md`**: dejar constancia de quién exporta socios y de lo que hace el Admin, avisar al email antiguo y enseñar a la Junta si la invitación salió.

## Hay que hacer
1. **Registro de auditoría** (entidad nueva, p. ej. `AuditEntry` en `Core/Audit`: `Id`, `OccurredAtUtc`, `ActorMemberId`, `ActorRoles`, `Action` (código, no frase traducida), `TargetType`, `TargetId`, `Details` opcional sin datos personales). Una migración nueva (no edites ninguna existente). El instante sale de `TimeProvider`.
2. **Qué se registra:**
   - **Toda exportación de socios** (`GET /members/export`), la haga quien la haga.
   - **Toda acción que cambia datos hecha por alguien con el rol Admin** (en cualquier módulo). Hazlo en un solo sitio (un filtro de endpoint o middleware para los métodos que no son GET de `/api/v1`, cuando la sesión tiene el rol Admin) que guarde la ruta como plantilla (`/members/{id}`), el método y el id del objetivo; no guardes cuerpos de petición.
   - Anonimizar (cualquier rol) y cambiar el email de una persona con cargo (cualquier rol).
3. **Exportación mínima:** el CSV de `GET /members/export` lleva solo los campos necesarios para gestionar socios (número, nombre, apellidos, email, teléfono, fecha de alta, estado). Nada de notas, alias ni historial. React enseña antes de descargar un aviso: «El fichero tiene datos personales. Guárdalo solo donde haga falta y bórralo cuando ya no lo necesites. La descarga queda registrada.» (ca y es).
4. **Consultar el registro:** `GET /api/v1/audit` (`SettingsRead`: Presidente y Admin), paginado, del más reciente al más antiguo, con el nombre del actor resuelto al leer. En React, **Configuración → Registro**, en solo lectura, para `settingsRead`.
5. **Aviso al email antiguo:** cuando se cambia el email de una persona con cargo, se encola (outbox) un email al email antiguo: «Se ha cambiado el email de tu cuenta en <asociación>. Si no has sido tú, avisa a la Junta.» Textos en `.resx` ca y es.
6. **Estado de la invitación en la ficha:** la ficha del socio (`GET /members/{id}`) devuelve el estado del último email de invitación: `none`, `pending`, `sent` o `failed` (de la outbox). React lo enseña en la ficha («Invitación enviada el…», «Pendiente de envío», «No se pudo enviar»). Sin enseñar la cola.
7. **Tests:** xUnit para cada cosa que se registra y para la que no (un GET del Admin no se registra); el CSV no lleva campos de más; solo P y Admin leen el registro (403 para T, S y Socio); el aviso al email antiguo se encola; el estado de la invitación. Vitest para el aviso de exportación, la página del registro y el estado en la ficha.

## Ficheros que puede tocar
`src/Asocia.Core/{Audit,Members}/**`, `src/Asocia.Infrastructure/{Audit,Members,Persistence}/**` (incluida la migración nueva), `src/Asocia.Web/**`, `src/Asocia.Client/src/{api,features/members,features/settings,locales}/**`, `src/Asocia.Client/src/App.tsx` y `src/app/navigation.ts` (solo la entrada Registro), `tests/Asocia.Tests/**`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos; `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Audit|FullyQualifiedName~Members|FullyQualifiedName~Settings"` en verde.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
