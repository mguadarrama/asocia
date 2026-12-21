# Tareas

Cada tarea es un fichero `NNN-nombre.md` con el objetivo, los ficheros que se pueden tocar, los que no, los criterios de aceptación y los tests. Las reglas generales están en el `AGENTS.md` (secciones 4, 5, 6 y 6b) y valen para todas las tareas, aunque la tarea no las repita.

**Recordatorio para todas las tareas:** Asocia es open source y la va a usar cualquier asociación. Nada de nombres, importes, IBAN, textos ni reglas de una asociación concreta en el código o en los tests. Los datos de prueba son inventados (por ejemplo, «Marta Puig Soler», `socia1@example.org`, IBAN `ES00 0000 0000 0000 0000 0000`).

## Numeración

| Rango | Contenido |
|---|---|
| `000–009` | Base del proyecto: en serie y revisada con más cuidado antes de lanzar nada en paralelo |
| `010–019` | Fase 1: configuración, email, socios y login |
| `020–029` | Fase 1: cuotas y deudas |
| `030–039` | Fase 1: importación bancaria y emparejamiento |
| `100–` | Fase 2 (se escribirán al terminar la fase 1). Fase 3 desde `200`, y así sucesivamente |

## Fase 1: orden y dependencias

```
Ola 0 (en serie)
  000-esqueleto ──► 001-contratos ──► 002-ci (aprobada: toca .github/)

Ola 1 (en paralelo, después de 001)
  010-configuracion-y-roles
  011-email-outbox
  012-registro-socios
  020-tipos-de-cuota
  030-parser-caixabank

Ola 2 (en paralelo)
  013-login-enlace-magico   (depende de 011)
  021-deudas-y-pagos        (depende de 012 y 020)
  031-importar-extracto     (depende de 030)

Ola 3
  032-emparejamiento        (depende de 021 y 031)
```

| Tarea | Módulo | Ejecuta | Depende de | Migración |
|---|---|---|---|---|
| [000-esqueleto](000-esqueleto.md) | todos | OpenCode | — | no |
| [001-contratos](001-contratos.md) | todos | OpenCode | 000 | **sí** (`Initial`) |
| [002-ci](002-ci.md) | `.github/` | OpenCode | 001 | no |
| [003-ajustes-contratos](003-ajustes-contratos.md) | Persistence, tests/Support | OpenCode | 001 | **sí** (`AddMissingForeignKeys`) |
| [010-configuracion-y-roles](010-configuracion-y-roles.md) | Settings | OpenCode | 001 | no |
| [011-email-outbox](011-email-outbox.md) | Email | OpenCode | 001 | no |
| [012-registro-socios](012-registro-socios.md) | Members | OpenCode | 001 | no |
| [013-login-enlace-magico](013-login-enlace-magico.md) | Auth | OpenCode | 011 | no |
| [020-tipos-de-cuota](020-tipos-de-cuota.md) | Fees | OpenCode | 001 | no |
| [021-deudas-y-pagos](021-deudas-y-pagos.md) | Fees | OpenCode | 012, 020 | no |
| [030-parser-caixabank](030-parser-caixabank.md) | Banking | OpenCode | 001 | no |
| [031-importar-extracto](031-importar-extracto.md) | Banking | OpenCode | 030 | no |
| [032-emparejamiento](032-emparejamiento.md) | Banking | OpenCode | 021, 031 | no |

**Migraciones:** todo el modelo de datos de la fase 1 entra en la migración `Initial` de la tarea 001. Así ninguna tarea de las olas 1 a 3 tiene que crear migraciones y no hay conflictos con el snapshot. Si una tarea descubre que necesita cambiar el modelo, **para y lo comunica**. El orquestador decide si crea una migración nueva (una sola tarea a la vez).

**Fuera de estas tareas** (se planificarán aparte y necesitan aprobación porque tocan ficheros protegidos): `Dockerfile`, `compose.yml`, `Caddyfile`, Litestream e `install.sh`.

## Arquitectura hexagonal (270–279)

Plan y ajustes en [270-hexagonal-plan](270-hexagonal-plan.md). Van en serie: comparten `IUnitOfWork` y hay llamadas entre módulos.

| Tarea | Módulo | Ejecuta | Depende de | Migración | Estado |
|---|---|---|---|---|---|
| [270-hexagonal-plan](270-hexagonal-plan.md) | todos | orquestador | 262, 263, 264 | no | hecha |
| [271-hexagonal-base-y-ajustes](271-hexagonal-base-y-ajustes.md) | Common, Settings | subagente | 270 | no | hecha |
| [272-hexagonal-socios](272-hexagonal-socios.md) | Members | subagente | 271 | no | hecha |
| [273-hexagonal-cuotas](273-hexagonal-cuotas.md) | Fees | subagente | 272 | no | hecha |
| [274-hexagonal-caja](274-hexagonal-caja.md) | Ledger | subagente | 273 | no | hecha |
| [275-hexagonal-banco](275-hexagonal-banco.md) | Banking | subagente | 273, 274 | no | hecha |
| [276-hexagonal-resto-y-cierre](276-hexagonal-resto-y-cierre.md) | Auth, Email, Audit, Home y cierre | subagente | 275 | no | hecha |
| [277-tests-unitarios-sin-sqlite](277-tests-unitarios-sin-sqlite.md) | tests | subagente | 276 | no | hecha |
| [278-alias-pagador-en-socios](278-alias-pagador-en-socios.md) | Banking, Members | OpenCode | 277 | no | hecha |
| [279-login-en-core](279-login-en-core.md) | Auth | OpenCode | 278 | no | hecha |
| [280-analitica-umami-portada](280-analitica-umami-portada.md) | Web (portada) | OpenCode | 279 | no | pendiente |

## Plantilla

```markdown
# NNN · Título

- **Fase:** 1 · **Módulo:** X · **Ejecuta:** subagente · **Rama:** `task/NNN-nombre`
- **Depende de:** …

## Objetivo
## Contexto
## Alcance
### Hay que hacer
### No hay que hacer
## Ficheros que puede tocar
## Ficheros que no puede tocar
## Criterios de aceptación
## Tests que tienen que pasar
## Al terminar
```

## Al terminar cualquier tarea

1. `dotnet build` sin errores ni avisos nuevos.
2. Los tests de la tarea en verde (`scripts/test-cambios.sh`). La batería completa la pasa la CI de GitHub; en local, solo si el usuario lo pide.
3. Textos de interfaz en los dos idiomas: `<Modulo>Text.resx` (castellano) y `<Modulo>Text.ca.resx` (catalán).
4. Ningún dato real en el diff.
5. Commit en la rama de la tarea (sin push) y un resumen: qué se ha hecho, qué no y qué dudas han quedado.

## Cómo se ejecutan (Orca + OpenCode)

- **Orquestador** (Claude Code): escribe las tareas, lanza cada una como trabajador de Orca con el agente `opencode`, revisa el resultado y lo integra.
- **Implementadores** (OpenCode): cada uno en su propio worktree de Orca, con la rama `task/NNN-nombre` sacada de **`fase-1`**.
- **Integración:** el orquestador revisa cada rama (diff, sección 6 del `AGENTS.md`, sección 4) y la integra en `fase-1`. **El merge de `fase-1` a `main` lo aprueba una persona.** Nadie hace push.
- Si un implementador se bloquea (contrato que no encaja, paquete que falta, duda de dominio), pregunta al orquestador con `ask` de Orca y espera. No improvisa.

## Decisiones para las fases siguientes

Acordadas con la persona responsable. Hay que tenerlas en cuenta al escribir las tareas de cada fase.

- **Permisos y cargos van por separado.** Los roles de la fase 1 (socio, tesorero, secretario, presidente, administrador) son permisos. Los cargos de la Junta (presidente, vicepresidente, secretario, tesorero, vocal), con sus mandatos, llegan en la fase 3.
- **Vicepresidente:** es un cargo propio que consta en el registro y en las actas, con los mismos permisos que el presidente. No se crea un permiso nuevo.
- **Vocal:** es un cargo sin permisos especiales de gestión. Lo único que le distingue es que vota en las decisiones de la Junta.
- **No hay votación online** en la primera versión (sección 2 del `AGENTS.md`):
  - En la fase 4, las votaciones de la Junta se registran en su acta: quién vota qué y el resultado. No se vota en la web.
  - En la asamblea, el voto de todos los socios vale igual. Se registran la asistencia, las delegaciones y el resultado.
