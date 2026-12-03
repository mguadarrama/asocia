# 204 — Que los tests de /app no dependan de haber compilado React

Rama `task/204-test-webapp-independiente`, que sale de `react`. Es una tarea corta.

## Problema
`tests/Asocia.Tests/Api/ApiWebAppTests.App_WithoutIndexHtml_Returns404` da por hecho que `src/Asocia.Web/wwwroot/app/index.html` no existe. Pero en cuanto alguien ejecuta `npm run build`, ese fichero existe, y el test falla: recibe 200 en lugar de 404. En la CI pasará lo mismo, porque desde la tarea 202 el cliente se compila **antes** de `dotnet test`. Los demás tests de `ApiWebAppTests` pueden tener el problema al revés: depender de que el fichero exista o no exista.

## Qué hay que hacer
- Haz que cada test de `ApiWebAppTests` controle su propio `wwwroot`. Por ejemplo, una carpeta temporal como `WebRootPath` (con `UseWebRoot` o `UseSetting(WebHostDefaults.WebRootKey, …)` en la factoría del test), con un `app/index.html` inventado o sin él, según el caso.
- Los tests tienen que pasar igual con `src/Asocia.Web/wwwroot/app` compilado y sin compilar. Compruébalo de las dos formas: ejecuta `npm run build` en `src/Asocia.Client` y pasa los tests; después borra `src/Asocia.Web/wwwroot/app` y vuelve a pasarlos.
- No cambies el comportamiento de producción (`WebAppEndpoints.cs`), salvo que haga falta para poder probarlo. Si lo cambias, explícalo.

## Ficheros que puedes tocar
`tests/Asocia.Tests/Api/ApiWebAppTests.cs` y, si de verdad hace falta, `tests/Asocia.Tests/Api/ApiFixture.cs` y `src/Asocia.Web/Api/WebAppEndpoints.cs`.

## Terminada cuando
- Pasa `dotnet test --filter "FullyQualifiedName~Api"` con el cliente compilado y sin compilar.
- `dotnet build` termina sin avisos.
- Todo está en commits. No hagas push ni merges.
