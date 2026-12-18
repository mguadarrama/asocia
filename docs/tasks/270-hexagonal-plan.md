# 270–276 · Plan: arquitectura hexagonal completa

Lo decidió el usuario el 2026-12-18. Antes de este plan van los retoques 262, 263 y 264.

## Punto de partida
- `Core` no depende de nada. `Infrastructure` depende de `Core`. `Web` depende de los dos.
- Los adaptadores externos (bancos, SMTP, IMAP y reloj) ya van detrás de puertos de `Core`.
- **El problema:** los casos de uso (unos 35 servicios, unas 14.000 líneas) están en `Infrastructure` y usan `AsociaDbContext` directamente. Por eso las reglas no se pueden probar sin SQLite y el núcleo depende de EF Core.

## Arquitectura objetivo
```
Web (adaptador de entrada: Minimal APIs, cookie, textos .resx)
  │  llama a los puertos de entrada (I<Algo>Service, que ya existen en Core)
  ▼
Core/<Módulo>
  ├─ entidades con comportamiento (member.Leave(...), charge.Cancel(...), charge.RecordPayment(...))
  ├─ <Módulo>Rules: reglas puras (tareas 263 y 264)
  ├─ casos de uso: implementaciones de I<Algo>Service, que solo conocen puertos
  └─ puertos de salida: I<Agregado>Repository, IUnitOfWork, IEmailQueue, TimeProvider…
  ▲
Infrastructure/<Módulo> (adaptadores de salida)
  ├─ Ef<Agregado>Repository y EfUnitOfWork, sobre AsociaDbContext
  └─ consultas de lectura (I<Algo>QueryService) con EF, sin pasar por repositorios
```

## Decisiones del plan
1. **Las lecturas se quedan en `Infrastructure`** (CQRS ligero). Los `I…QueryService` son puertos de `Core` implementados con EF, con proyecciones a records. Pasarlas por repositorios sería más lento y no aporta nada. Solo se mueven a `Core` los **comandos**: lo que cambia estados o reparte dinero.
2. **Un repositorio por agregado**, nunca genérico: `IMemberRepository`, `IFeeChargeRepository`, `ICashMovementRepository`… Sus métodos tienen nombres del dominio: `FindActiveByEmailAsync`, `HasPaymentsAsync`…
3. **`IUnitOfWork`** en `Core/Common`, con `SaveChangesAsync` y `BeginTransactionAsync` (devuelve un `IUnitOfWorkTransaction`). Lo implementa `EfUnitOfWork`. Las 20 transacciones explícitas actuales pasan a usarlo.
4. **Las entidades siguen siendo las del mapeo de EF.** No se crean modelos de persistencia aparte: sería duplicar todo el modelo. Las configuraciones de EF siguen en `Persistence/`, fuera de `Core`. A las entidades se les añaden métodos que protegen sus invariantes, y los setters se van cerrando poco a poco cuando no rompa EF.
5. **No cambia el comportamiento.** Los endpoints, los DTO, el OpenAPI, los códigos de error y la base de datos siguen igual. **No se esperan migraciones.** Si una tarea necesita una, para y avisa.
6. **Tests:**
   - los tests de integración que ya existen siguen pasando sin cambios: son la red de seguridad;
   - cada caso de uso movido tiene tests unitarios con repositorios falsos en memoria, en `tests/Asocia.Tests/<Módulo>/UseCases/`;
   - un test de arquitectura, hecho con reflexión y **sin dependencias nuevas**, comprueba que ningún tipo de `Core` usa `Microsoft.EntityFrameworkCore` y que `Web` no usa `AsociaDbContext` fuera de `Modules/`.

## Orden (en serie: las tareas comparten `IUnitOfWork` y hay llamadas entre módulos)
| Tarea | Contenido | Depende de |
|---|---|---|
| [271](271-hexagonal-base-y-ajustes.md) | Contratos comunes (`IUnitOfWork`), `EfUnitOfWork`, test de arquitectura y piloto con **Settings** (y `RoleAssignmentService`) | 262, 263, 264 |
| [272](272-hexagonal-socios.md) | **Members**: registro, alta, anonimización, capital y cuentas técnicas | 271 |
| [273](273-hexagonal-cuotas.md) | **Fees**: cuotas, tipos, recibos y cuotas mensuales | 272 |
| [274](274-hexagonal-caja.md) | **Ledger**: caja, cuentas, categorías, clasificación, justificantes, buzón y exportación | 273 |
| [275](275-hexagonal-banco.md) | **Banking**: importación y conciliación | 273, 274 |
| [276](276-hexagonal-resto-y-cierre.md) | **Auth, Email, Audit y Home**, test de arquitectura estricto, documentación y AGENTS.md | 275 |

Cada tarea es un PR revisable por sí solo y deja la aplicación funcionando. Si una tarea sale demasiado grande, el subagente la divide en commits por servicio, y en ningún caso deja un módulo a medias entre dos tareas.
