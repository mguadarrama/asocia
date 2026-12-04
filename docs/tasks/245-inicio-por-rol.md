# 245 — Inicio según el rol

Rama `task/245-inicio-por-rol`, que sale de `react` (con 243 y 244 integradas). Zona: `docs/agentes/frontend.md` y `docs/agentes/api.md`.

## Objetivo
Que la página de Inicio enseñe a cada rol lo que dice la sección «El menú y la página de Inicio» de **`docs/roles.md`**. Quien tiene varios roles ve todos sus bloques, sin repetir.

## Hay que hacer
1. **Servidor:** `GET /api/v1/home/summary` (`Member`). Devuelve solo los bloques que permiten los roles de la sesión (nunca datos de un bloque al que no tiene acceso):
   - `member`: sus cuotas pendientes (número e importe) — siempre;
   - `treasury` (Treasurer, Admin): ingresos por revisar, movimientos sin clasificar, cuotas vencidas sin pagar (número e importe) y la fecha de la última importación;
   - `secretary` (Secretary, Admin): altas y bajas de los últimos 30 días, socios activos sin email, invitaciones que no se pudieron enviar, exsocios pendientes de anonimizar;
   - `treasuryReadSummary` (Secretary, President): resumen de solo lectura — saldo del banco, saldo de caja y pendiente de cobro;
   - `president` (President): saldos y pendiente de cobro (el mismo bloque que el anterior; usa uno solo si encaja);
   - `admin` (Admin): emails fallidos y pendientes en la cola.
   El Presidente **no** recibe número de socios. Reutiliza los servicios que ya calculan estas cifras (badges, conciliación, deudas, cola); la lógica nueva en un servicio en `Core`/`Infrastructure`, el endpoint fino.
2. **React** (`src/features/home/HomePage.tsx`): un bloque por cada parte del resumen, con sus enlaces y botones (Tesorero: Importar y Revisar; Presidente: Estado de cuentas; Socio: Mis cuotas y Mis datos). Sin botones de operar para quien solo consulta. Traducciones ca y es.
3. **Retoque de la 243:** en `src/locales/{es,ca}/common.json`, renombra `errors.validation.email_requires_admin` a `email_requires_board` con el texto «Solo un cargo de la Junta puede cambiar el correo de una persona con cargo.» / «Només un càrrec de la Junta pot canviar el correu d'una persona amb càrrec.» y busca con grep si algún componente usa la clave antigua.
4. **Tests:**
   - xUnit: para cada rol, qué bloques vienen y cuáles no (el Presidente no recibe socios; el Tesorero no recibe el bloque de secretaría; el Socio solo `member`).
   - Vitest: la página pinta los bloques que llegan.

## Ficheros que puede tocar
`src/Asocia.Core/**` y `src/Asocia.Infrastructure/**` (solo un servicio de resumen nuevo), `src/Asocia.Web/Api/Home/**` (nuevo), `src/Asocia.Web/Modules/**` (solo para registrarlo), `src/Asocia.Client/src/{api,features/home,locales}/**`, `tests/Asocia.Tests/**`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos; `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Home"` en verde.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
