# 253 — Rol de revisor de cuentas

Rama `task/253-revisor-cuentas`, que sale de `react`. Zonas: `docs/agentes/socios-plataforma.md` y `docs/agentes/frontend.md`. **Sin migración** (los roles se guardan como texto).

> **Cambio de alcance (2026-12-04):** el usuario decide **no** crear el rol de revisor de cuentas: el revisor tendrá el rol de **Tesorero**. De esta tarea queda solo el **punto 6** (Revisar ingresos en modo consulta). Los puntos 1 a 5 no se hacen.

## Contexto
Muchas cooperativas (y algunas asociaciones) tienen un **revisor de cuentas**: alguien de fuera de la Junta que tiene que poder **ver** toda la tesorería para revisarla, pero **no tocar nada**. Matriz de permisos en `docs/roles.md`.

## Hay que hacer
1. **Rol nuevo** `Auditor` en `AppRole` (al final del enum). Se asigna como los demás en **Ajustes → Roles**. Nombre en la interfaz: «Revisor/a de cuentas» (es) y «Revisor/a de comptes» (ca).
2. **Permisos:**
   - Entra en `TreasuryRead` (servidor, `Policies`/`AuthModule`, y React, `app/permissions.ts`): ve Cuotas, Banco, Caja, Revisar ingresos y Estado de cuentas en **modo consulta**.
   - **No** entra en `Treasury`, `Board`, `Secretary`, `SettingsRead` ni `Admin`: no ve el registro de socios ni la configuración, y no recibe el resumen de socios en Inicio.
   - Si un endpoint de solo lectura de tesorería devuelve datos de socios (nombre en un cobro, por ejemplo), está bien: los necesita para revisar.
3. **Inicio:** el revisor ve el bloque de cifras (el mismo que el Presidente: saldos y pendiente de cobro, con el enlace al Estado de cuentas). Mira `GET /api/v1/home/summary`.
4. **Menú:** el grupo Tesorería con sus subpáginas de consulta (sin Importar ni operar). En el móvil, su barra de abajo: Inicio, Cuotas, Banco, Caja.
5. **`docs/roles.md`:** añade la columna del revisor en todas las tablas y su flujo («Revisor: revisar las cuentas»).
6. **Revisar ingresos en modo consulta** (arregla un fallo que ya existía): la ruta `banking/reconcile` de React pide hoy `treasury`, pero según `docs/roles.md` el Secretario y el Presidente la pueden **consultar**, y la API (`GET /api/v1/reconciliation` y sus GET) ya lo permite con `TreasuryRead`. Cambia la ruta y su entrada de menú a `treasuryRead` y esconde los botones de confirmar, corregir, marcar e ignorar sin `treasury`.

## Ficheros que puede tocar
`src/Asocia.Core/Members/AppRole.cs`, `src/Asocia.Web/{Auth,Api,Modules,Resources}/**` (solo lo que pida el rol), `src/Asocia.Infrastructure/**` (solo si algo filtra por rol), `openapi/v1.json` y el cliente generado (`npm run api:gen`), `src/Asocia.Client/src/{app,features,locales}/**`, `src/Asocia.Client/src/App.tsx`, `tests/**`, `docs/roles.md`, las notas de zona.

## Terminada cuando
- `dotnet build` sin avisos.
- `dotnet test tests/Asocia.Tests --filter "FullyQualifiedName~Members|FullyQualifiedName~Api|FullyQualifiedName~Home|FullyQualifiedName~Auth"` en verde, con tests del revisor: 200 en las lecturas de tesorería, 403 en escrituras, socios y configuración.
- En `src/Asocia.Client`: `npm run build`, `npm test` (menú del revisor, modo consulta y Revisar ingresos para Secretario y Presidente) y `npm run check:colors` en verde.
- Todo en commits. Sin push ni merges.
