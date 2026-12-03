# 208 — Arreglos de la revisión 209 en el cliente React

Rama `task/208-arreglos-revision-cliente`, que sale de `react`. **Solo React** (`src/Asocia.Client`). **Método obligatorio:** en cada punto, primero un test de Vitest que reproduzca el fallo (en rojo), después el arreglo (en verde).

## 1. Cierre de sesión aparente cuando falla la red (media)
- `src/features/auth/useLogout.ts` (líneas 13 y 18) limpia el estado y lleva al login aunque el `POST /api/v1/auth/logout` falle. La cookie del servidor sigue viva y la persona cree que ha salido.
- **Arreglo:** limpia el estado y navega solo si la respuesta es correcta, o si es un 401 (ya no había sesión). Si falla, muestra un error traducido y deja reintentar.

## 2. Caché de datos privados compartida entre identidades (media)
- `src/features/fees/useMyFees.ts` (líneas 9 y 35), `src/api/queryClient.ts` (8) y `src/features/auth/VerifyPage.tsx` (62): si en la misma pestaña entra otra persona (verify o logout seguido de login), TanStack Query puede enseñar los datos de la anterior durante el `staleTime`.
- **Arreglo:**
  - en **cada cambio de identidad** (verify correcto, logout, y un 401 que limpia la sesión): `queryClient.cancelQueries()` y `queryClient.clear()`, y vuelta a pedir `me`. Hazlo en un único sitio (por ejemplo, `src/api/session.ts`) que usen login, verify, logout y el manejador de 401;
  - las claves de las consultas privadas del socio (`['fees','my']`…) incluyen además el `memberId`.
- Test: con la sesión de A, se cargan sus cuotas; se hace verify como B; no se ven las cuotas de A en ningún momento.

## 3. Filtros con datos personales guardados en localStorage (media)
- `src/app/guards/RequireRole.tsx` (23), `src/features/members/MembersListPage.tsx` (69), `src/features/auth/LoginPage.tsx` (29) y `src/lib/storage.ts` (27): la ruta de vuelta (`returnTo`) se guarda en `localStorage` con su *query string*. Si se ha buscado un nombre en Socios, ese nombre se queda guardado.
- **Arreglo:**
  - guarda la ruta de vuelta **sin parámetros** (solo el `pathname` interno, validado como ahora);
  - mejor en `sessionStorage` que en `localStorage`;
  - bórrala al usarla.
  - Revisa que nada más guarde datos personales en el almacenamiento del navegador. Lo único permitido es el idioma.

## Ficheros que puedes tocar
`src/Asocia.Client/src/**`, `src/Asocia.Client/vite.config.ts` (solo el bloque `test`) (salvo `src/api/schema.d.ts` y `src/components/ui`) y `docs/agentes/frontend.md` (una sección «Sesión y caché» con la regla del punto 2).

## Terminada cuando
- En `src/Asocia.Client` pasan `npm run build`, `npm test` y `npm run check:colors`.
- Todo está en commits. No hagas push ni merges.

## 4. Tests de Vitest que fallan por tiempo con la máquina cargada
Con toda la suite (188 tests), `MemberFormPage.test.tsx` falla a veces por el límite de 5 s, y pasa si se ejecuta solo. Varias tareas han agrupado tests para esquivarlo.
- Sube `testTimeout` en la configuración de Vitest (`vite.config.ts`, bloque `test`) a 15 s.
- Ejecuta `npm test` tres veces seguidas: tiene que pasar las tres.
- Para eso puedes tocar `vite.config.ts`, pero solo el bloque `test`.

## 5. Accesos de Inicio
Los accesos directos de Inicio (`src/features/home`) todavía apuntan a las páginas Razor (`/Members`, `/Fees`, `/Banking`, `/Ledger`, `/Settings`…). Todas esas pantallas ya existen en React. Cámbialos por rutas internas de React (`/members`, `/fees`, `/banking`, `/ledger`, `/settings`), con los mismos roles, y ajusta sus tests.
