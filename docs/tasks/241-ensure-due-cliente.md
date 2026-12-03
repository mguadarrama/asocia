# 241 — Que React genere las cuotas pendientes al abrir Cuotas y Revisar ingresos

Rama `task/241-ensure-due-cliente`, que sale de `react`. Es una tarea corta, solo de React.

## Contexto
Por la tarea 207, los GET de la lista de cuotas y de Revisar ingresos **ya no generan** las cuotas mensuales que faltan. Ahora hay que pedirlo con `POST /api/v1/fee-charges/ensure-due` (política Treasury, con CSRF, idempotente; devuelve cuántas ha creado). El trabajo diario del servidor sigue generándolas una vez al día. Mira `docs/agentes/api.md`.

## Qué hay que hacer
- Al abrir la **lista de cuotas** de la Junta (`src/features/fees`) y **Revisar ingresos** (`src/features/banking`), y solo si la sesión tiene un rol de Tesorería, llama una vez a `ensure-due`. Si ha creado alguna, invalida las consultas de cuotas y de conciliación.
- Hazlo con un hook compartido, por ejemplo `useEnsureDueCharges()` en `src/features/fees`. Que no se repita en cada render ni con StrictMode, y que un fallo no bloquee la pantalla: la lista se pinta igual.
- Tests de Vitest:
  - se llama una sola vez;
  - si devuelve más de 0, se vuelve a pedir la lista;
  - si falla, la pantalla se ve igual;
  - no se llama sin rol de Tesorería.

## Ficheros que puedes tocar
`src/Asocia.Client/src/features/{fees,banking}/**`.

## Terminada cuando
- En `src/Asocia.Client` pasan `npm run build`, `npm test` y `npm run check:colors`.
- Todo está en commits. No hagas push ni merges.
