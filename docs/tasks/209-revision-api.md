# 209 — Revisión adversaria de la API y del cliente React (Codex, solo lectura)

**Eres revisor. No edites ningún fichero ni hagas commits.** Trabajas sobre la rama `react`.

## Qué revisar
La API `/api/v1` (`src/Asocia.Web/Api/**`, `Modules/*Module.cs`, `Auth/MemberSignInService.cs`) y el cliente React (`src/Asocia.Client/src/**`). Busca fallos reales, con un caso concreto que los reproduzca, sobre todo:
1. **Autorización:**
   - endpoints con una política más laxa que la página Razor equivalente (compara con `docs/roles.md` y con las `[Authorize]` y convenciones de las páginas);
   - un endpoint que acepte un id de otro socio donde no debe;
   - `/me/*` que filtre datos ajenos;
   - las cuentas técnicas accesibles desde rutas de socios.
2. **CSRF y sesión:**
   - un método que cambia datos y que no pasa por el filtro antiforgery;
   - GET con efectos secundarios;
   - el login y el verify (no revelar si un email existe; el token en la URL o en los logs);
   - la cookie y `SameSite`;
   - el 401/403 sin redirección.
3. **Datos personales (RGPD):**
   - respuestas que devuelven más campos de los que la pantalla necesita (email, teléfono, notas o IBAN completo donde no hace falta);
   - los mensajes de error o `detail` con datos internos;
   - los logs.
4. **Reglas de negocio** que la página aplicaba y la API se salta: transacción única al confirmar ingresos; un pago nunca se reparte por más de su importe; nunca borrar movimientos del banco; las cuentas técnicas sin cuotas; solo un Admin cambia el email de alguien con un rol; el plazo de conservación al anonimizar.
5. **Subidas de ficheros:** el tamaño, el tipo, el CSRF y los límites del logo y del extracto.
6. **Cliente:**
   - un token o datos personales en `localStorage`;
   - el *service worker* de la PWA guardando en caché respuestas de `/api`;
   - un `returnTo` que permita redirigir fuera de la app (*open redirect*);
   - XSS con `dangerouslySetInnerHTML`.

## Informe (worker_done)
- Una lista numerada de hallazgos. Para cada uno:
  - la gravedad (alta, media o baja);
  - el fichero y la línea;
  - el caso que lo reproduce;
  - el arreglo propuesto.
- Ordénalos por gravedad.
- Solo cuenta lo que hayas comprobado leyendo el código. Si algo es una sospecha, dilo como sospecha.
- Si no encuentras nada en un apartado, dilo.
