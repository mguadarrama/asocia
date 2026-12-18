# 277 · Tests: unitarios sin SQLite donde baste, y SQLite solo para adaptadores y API

- **Módulo:** tests de todos los módulos · **Rama:** `task/277-tests-unitarios-sin-sqlite` · **Depende de:** 276. Plan general en [270](270-hexagonal-plan.md). Aprobada por el usuario el 2026-12-18, **incluido borrar los tests de integración que queden repetidos**.

## Objetivo
Cuando la arquitectura hexagonal esté completa, la mayoría de las reglas y los casos de uso se podrán probar con tests unitarios en memoria. El objetivo es que la batería sea más rápida sin perder cobertura: SQLite queda solo donde aporta algo que un fake no puede comprobar.

## Hay que hacer
1. **Medir antes.**
   - Tiempo y número de tests de `tests/Asocia.Tests`, separados por carpeta.
   - Cuántos usan `AsociaWebFactory`, `ApiFixture` o `TempDataPath`.
2. **Clasificar** cada clase de test con SQLite en uno de estos grupos:
   - **(a) Se queda con SQLite:**
     - adaptadores (repositorios `Ef*`, `I…QueryService`, migraciones, copias de seguridad, plantilla de base de datos);
     - la API (permisos, `ProblemDetails`, códigos de error, OpenAPI, antiforgery, cookie);
     - concurrencia y transacciones (`LastAdminConcurrencyTests`, numeración de recibos, `BEGIN IMMEDIATE`);
     - importación real de extractos;
     - `ReconcilePerformanceTests`;
     - y como mínimo **un test de punta a punta por caso de uso importante**.
   - **(b) Pasa a unitario:** comprueba reglas o caminos de un caso de uso que ya están en `Core` y que un fake reproduce fielmente.
   - **(c) Se borra:** repite exactamente lo que ya cubre un test unitario de `Rules/` o `UseCases/`.
3. **Convertir** los del grupo (b) a `tests/Asocia.Tests/<Módulo>/UseCases/` o `Rules/`, reutilizando los fakes de cada módulo. Si varios módulos los necesitan, se pasan a `tests/Asocia.Tests/Support/Fakes/`.
4. **Borrar** los del grupo (c). En el informe, cada test borrado tiene que indicar qué test unitario lo cubre.
5. **Medir después** y comparar.

## Reglas
- **No se puede perder cobertura de comportamiento.** Cada caso que se borra tiene que estar cubierto por otro test, y el informe lo demuestra con una tabla: test borrado → test que lo cubre.
- No se tocan `src/`, el cliente ni las migraciones. Si un test no se puede convertir sin cambiar el código de producción, se queda como está y se anota.
- Los tests de Playwright (`tests/Asocia.E2E`) no se tocan.
- Hazlo en commits por módulo. Así, si algo se tuerce, se puede revertir un módulo sin afectar a los demás.

## Al terminar
- `dotnet build` sin avisos.
- `scripts/test-cambios.sh` en verde. En este caso sí se pasa una vez la batería completa (`scripts/test-cambios.sh --todo`), porque la tarea cambia tests de todos los módulos.
- El informe incluye:
  - el tiempo y el número de tests antes y después;
  - la tabla de tests borrados, cada uno con el test que lo cubre;
  - la lista de los tests que siguen con SQLite, agrupados por motivo.
