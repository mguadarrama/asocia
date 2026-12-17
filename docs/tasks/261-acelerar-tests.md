# 261 — Acelerar los tests de .NET

Rama `task/261-acelerar-tests`, que sale de `react`. Zona: `docs/agentes/api.md` y `docs/agentes/README.md`. **No crea migraciones.** Va en paralelo con la 260.

## Contexto
`tests/Asocia.Tests` (unos 1.300 tests) tarda más de 20 minutos, en local y en la CI. En local usa unos 3,5 de 32 hilos. En la CI, muchos tests de permisos de la API tardan 7 u 8 segundos cada uno. Además, en una máquina con `fs.inotify.max_user_instances=128` fallan unos 500 tests con «The configured user limit (128) on the number of inotify instances has been reached».

Indicios, **sin confirmar**: casi cada caso crea su `ApiFixture` o su `AsociaWebFactory`, que arranca la aplicación entera y aplica todas las migraciones sobre una base de datos vacía.

## Hay que hacer
1. **Medir primero.** Averiguar en qué se va el tiempo (arranque, migraciones, espera por bloqueos, recolección de basura, paralelismo de xUnit) y anotar los números en el informe. No optimizar a ciegas.
2. **Corregir lo que la medición señale.** Opciones probables:
   - una base de datos plantilla, ya migrada, que se crea una vez por ejecución y se copia para cada test;
   - compartir la aplicación entre los casos de una misma clase cuando solo comprueban permisos y no cambian datos;
   - ajustar el paralelismo.
3. **Quitar la dependencia de inotify** en los tests, sin pedir cambios en la configuración del sistema: que la configuración no se recargue al cambiar los ficheros cuando la aplicación arranca desde un test.

## No hay que hacer
- Borrar, saltar ni debilitar tests. El número de tests no puede bajar.
- Cambiar código de `src/`. Si la causa está ahí, pregunta con `orca orchestration ask`.
- Compartir estado entre tests que escriben datos.
- Los tests de migraciones y de copias de seguridad siguen usando migraciones reales, no la plantilla.

## Ficheros que puede tocar
`tests/Asocia.Tests/**` (incluida `Support/`, solo en esta tarea), `tests/Asocia.E2E/Support/**` y las notas de zona. No crees ni cambies tests de `Fees`: los está tocando la 260. Si una ayuda de `Support/` cambia, mantén su forma de uso para que los tests de la 260 sigan compilando.

## Terminada cuando
- `dotnet build` sin avisos.
- Las clases que cambies, y una muestra representativa (`Api.Ledger`, `Api.Members` y `Banking`), en verde **dos veces seguidas**, sin variables de entorno especiales y con el límite de inotify en 128. La suite completa la pasa la CI de GitHub.
- El informe da el tiempo antes y después, y el número de tests antes y después.
- Todo en commits. Sin push ni merges.
