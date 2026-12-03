# 206 — Tests E2E de Playwright para la app de React

Rama `task/206-e2e-react`, que sale de `react`. Aprobado: esta tarea **sí puede tocar `tests/Asocia.E2E/Support`**.

## Objetivo
Hoy los 46 tests E2E de Playwright (`tests/Asocia.E2E`) prueban las páginas Razor. La app de React (`/app`) solo tiene tests de Vitest con la API simulada. Hacen falta tests E2E que abran **la app de React de verdad contra la API de verdad**, en un navegador, para los recorridos principales.

## Qué hay que hacer
1. **Servir React en los E2E.** La app compilada está en `src/Asocia.Web/wwwroot/app/` (`npm run build` en `src/Asocia.Client`).
   - Haz que la factoría de Kestrel de `Support` la sirva.
   - Si no está compilada, los tests de React se **saltan** con un mensaje claro: «ejecuta npm run build en src/Asocia.Client». No deben fallar de forma confusa.
   - En la CI siempre estará compilada, porque la tarea 202 compila el cliente antes de `dotnet test`. Compruébalo leyendo `.github/workflows/ci.yml`.
2. **Ayuda de login para React** en `Support`: pedir el enlace en `/app/login`, sacar el token del email falso (`FakeEmailTransport`), abrir `/app/auth/verify?token=…` y pulsar «Entrar». Y otra ayuda rápida que entre con un rol concreto sin pasar por el email, si la que ya existe (`TestAuth`) vale también para `/app`.
3. **Recorridos**, en `tests/Asocia.E2E/React/`, con datos inventados:
   - **Login completo con enlace mágico:** el token desaparece de la URL, se pulsa «Entrar», aparece Inicio con el nombre, y salir funciona.
   - **Un socio sin rol:**
     - ve «Mis cuotas» con una cuota pendiente sembrada;
     - **no ve** en el menú ni Socios ni Banco;
     - si abre `/app/members` a mano, ve «sin permiso».
   - **Secretario:** da de alta un socio, lo busca en la lista, abre su ficha y lo da de baja.
   - **Tesorero, Revisar ingresos:**
     - con un movimiento de ingreso sembrado que coincide con una cuota, lo confirma;
     - la fila cambia de estado y la cuota queda pagada (compruébalo en la ficha de la cuota o por la API).
   - **Tesorero, Caja:** cobra una cuota en efectivo y el saldo cambia.
   - **Admin:** cambia el nombre de la asociación y la cabecera muestra el nombre nuevo.
   - **Idioma:** cambia a catalán y un texto conocido sale en catalán.
   - **Móvil:** el mismo login con un viewport de 390×844. El menú se abre como `Sheet` y no hay scroll horizontal de la página: `document.documentElement.scrollWidth <= 390`.
4. **CSRF:** al menos un recorrido que haga POST después del login, para comprobar que el token se renueva al cambiar de identidad.

## Ficheros que puedes tocar
`tests/Asocia.E2E/**`, incluido `Support`. **No cambies** el comportamiento de los tests de Razor que ya existen: solo añade lo necesario. Si encuentras un fallo de verdad en la app, **no lo arregles**: descríbelo en el informe con los pasos para reproducirlo, y deja ese test marcado con `Skip = "fallo: …"`.

## Terminada cuando
- `dotnet build` termina sin avisos.
- Con el cliente compilado, pasa `dotnet test tests/Asocia.E2E` entero: los de Razor y los nuevos.
- Sin compilar el cliente, los nuevos se saltan y los de Razor pasan.
- Todo está en commits. No hagas push ni merges.
