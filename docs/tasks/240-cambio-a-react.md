# 240 — Cambio a React (sin borrar todavía Razor)

Rama `task/240-cambio-a-react`, que sale de `react`. Todas las pantallas ya existen en React (`/app`). Esta tarea hace que **React sea la entrada por defecto**. Las páginas Razor **siguen existiendo** y funcionando en sus rutas: se borrarán en otra tarea, cuando la persona responsable lo apruebe. **No borres ningún fichero.**

## Qué hay que hacer
1. **Enlace mágico:**
   - el email del login (`src/Asocia.Web/Auth/LoginRequestConsumer.cs`) enlaza a `{baseUrl}/app/auth/verify?token=…`, no a `/Auth/Verify`;
   - el texto del email no cambia;
   - comprueba que `VerifyPage` de React quita el token de la URL y pide pulsar «Entrar», como la página Razor.
2. **Portada:** `GET /` redirige (302) a `/app/`. Las páginas Razor no se tocan y siguen respondiendo en sus rutas (`/Members`, `/Fees`…).
3. **Login por defecto:** `AuthSchemes.LoginPath` y las redirecciones de login de las rutas que **no** son `/api` (`AuthModule.cs`) llevan a `/app/login` (con `returnTo` si React lo admite). Las de `/api` siguen respondiendo 401/403 sin redirigir.
4. **Tests de Razor:**
   - Si un test de Razor dependía de que el email enlazara a `/Auth/Verify`, adáptalo:
     - el token es el mismo, así que puede abrir `/Auth/Verify?token=…` a mano;
     - **o** puede usar el login rápido de `Support`.
   - No borres tests.
   - Los recorridos completos de login deben quedar cubiertos por los tests de React de `tests/Asocia.E2E/React/`.
5. **Documentación:** en `docs/agentes/api.md` y `docs/agentes/frontend.md`, una nota «React es la entrada por defecto; Razor sigue hasta su retirada».

6. **Enlaces a Razor que quedan en React.**
   - `src/Asocia.Client/src/features/banking/MovementsPage.tsx` (hacia la línea 87) y `ReconcilePage.tsx` (hacia la 674) enlazan a `/Ledger/Classify` y `/Banking/Reconcile`. Cámbialos por rutas internas de React (`/ledger/classify` y `/banking/reconcile`) con `Link`, y ajusta sus tests.
   - Busca con grep si queda algún otro enlace a una ruta Razor (que empiece por mayúscula) en `src/Asocia.Client/src`.

## Ficheros que puedes tocar
`src/Asocia.Web/Auth/**`, `src/Asocia.Web/Modules/{AuthModule,PlatformModule,ApiModule}.cs` (solo el login y la redirección de `/`), `src/Asocia.Web/Api/WebAppEndpoints.cs`, `tests/Asocia.Tests/**`, `tests/Asocia.E2E/**`, `src/Asocia.Client/src/features/**` (solo los enlaces del punto 6 y sus tests) y `docs/agentes/*.md`.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Con el cliente compilado (`npm run build` en `src/Asocia.Client`), pasan `dotnet test --filter "FullyQualifiedName~Auth|FullyQualifiedName~Api"` y `dotnet test tests/Asocia.E2E`.
- En `src/Asocia.Client` pasan `npm run build` y `npm test`.
- Todo está en commits. No hagas push ni merges.
