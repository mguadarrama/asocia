# 255 — Exportación de la contabilidad para la gestoría

Rama `task/255-exportacion-gestoria`, que sale de `react`. Zona: `docs/agentes/tesoreria.md`. **Sin migración.**

## Contexto
La gestoría lleva la contabilidad oficial en su programa (normalmente A3). Ha dicho que le mandemos la información en el formato que queramos. Decisión (`AGENTS.md`, sección 2): un **CSV** ordenado, como un libro diario sencillo, y no el formato propio de A3.

## Hay que hacer
1. **Servicio** en `Core/Ledger` (interfaz) e `Infrastructure/Ledger` (implementación) que, para un **rango de fechas** (por defecto un trimestre o un año), devuelve todos los movimientos de banco y de caja con:
   fecha, cuenta (banco o caja y su nombre), concepto, importe con signo, tipo (ingreso o gasto), **categoría**, socio (número y nombre) si es una cuota, **NIF del socio** si está, estado (clasificado o sin clasificar), y la referencia del cobro de cuota si la hay.
   - Movimientos sin clasificar: salen igual, marcados, para que la gestoría vea que falta algo.
   - Al principio del fichero no va nada más que la cabecera: nada de filas de totales mezcladas.
2. **CSV:** separado por `;`, UTF-8 con BOM, fechas `dd/MM/yyyy`, importes con coma decimal y sin separador de miles (como abre Excel en España), cabeceras en el idioma de quien lo descarga (ca o es). Nombre del fichero: `contabilidad-<desde>-<hasta>.csv`.
3. **Resumen:** un segundo CSV (o un botón aparte) con los totales por categoría del mismo rango, ingresos y gastos.
4. **API:** `GET /api/v1/ledger/export?from=&to=` y `GET /api/v1/ledger/export/summary?from=&to=`, con `TreasuryRead`. Rango inválido o de más de 2 años: error de validación con código.
5. **React:** en **Caja**, una página o diálogo **«Exportar para la gestoría»** con el rango (atajos: último trimestre, año pasado, este año) y los dos botones de descarga. Entrada en el menú como subpágina de Caja (`treasuryRead`). Textos en ca y es.
6. **Doc:** un apartado corto en `docs/despliegue.md` o en una guía de uso que explique qué lleva el fichero, para enseñárselo a la gestoría.

## Ficheros que puede tocar
`src/Asocia.Core/Ledger/**`, `src/Asocia.Infrastructure/Ledger/**`, `src/Asocia.Web/{Api/Ledger,Modules,Resources}/**`, `openapi/v1.json` y el cliente generado (`npm run api:gen`), `src/Asocia.Client/src/{features/ledger,app/navigation.ts,locales}/**`, `src/Asocia.Client/src/App.tsx`, `tests/Asocia.Tests/{Ledger,Api}/**`, `docs/despliegue.md`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Ledger|FullyQualifiedName~OpenApi"` en verde, con tests de: formato (BOM, `;`, coma decimal, fechas), movimientos de banco y de caja, sin clasificar marcados, NIF, rango inválido y permisos.
- En `src/Asocia.Client`: `npm run build`, `npm test` y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
