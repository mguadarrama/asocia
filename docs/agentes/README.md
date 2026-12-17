# Notas de zona para agentes

AGENTS.md dice **cómo se trabaja** en el proyecto. Estas notas recogen **lo que se ha aprendido** en cada zona del código: reglas que no se ven a primera vista, decisiones del usuario y trampas ya encontradas. Así, un agente que empieza de cero, sin contexto, se pone al día en minutos.

| Zona | Fichero | Qué cubre |
|---|---|---|
| Interfaz (Razor) | [interfaz.md](interfaz.md) | Sistema de botones, estilo Natura, filtros, pastillas, menú y 390 px |
| Frontend (React) | [frontend.md](frontend.md) | App en `/app`: rutas, menú, traducciones, API, errores, tema, guardas y PWA |
| API | [api.md](api.md) | Base de `/api/v1`, ProblemDetails con código, CSRF, sesión por API, OpenAPI y hosting de React |
| Tesorería | [tesoreria.md](tesoreria.md) | Cuotas, banco (importación y emparejamiento), contabilidad, caja e informes |
| Encargo de los workers | [plantilla-encargo.md](plantilla-encargo.md) | El texto que se pega a cada worker al lanzarlo |
| Socios y plataforma | [socios-plataforma.md](socios-plataforma.md) | Socios, roles, login, ajustes, RGPD, emails y despliegue |

## Cómo se usan
- **Al empezar una tarea:** lee AGENTS.md y después las notas de la zona de tu tarea. Si la tarea toca dos zonas, lee las dos.
- **Al terminar una tarea**, antes de enviar el informe, actualiza las notas de tu zona en el mismo commit que el código:
  - añade lo que hayas aprendido y no se deduzca leyendo el código por encima;
  - corrige o quita lo que ya no sea verdad.
- **Qué va aquí:** reglas del dominio, invariantes, decisiones del usuario con su motivo, por qué el código es como es, trampas y los tests que conviene ejecutar.
- **Qué no va:** el listado de ficheros completo, la historia de cada tarea (eso está en git) ni nada que repita AGENTS.md.
- **Nunca:** datos reales de socios, extractos, IBAN, emails ni importes reales (AGENTS.md, sección 4).
- Breve: si una nota pasa de unas 150 líneas, resume.

## Lecciones para todos los workers
Se aprendieron en la migración a React. Valen para cualquier tarea.
- **No dejes procesos en segundo plano esperando un aviso.** No te despiertan: tu turno termina y la tarea se queda parada. Ejecuta `dotnet test` y `npm test` en primer plano, con un timeout amplio, y si hace falta guarda la salida en un fichero (`> ../salida.log 2>&1; tail -5 ../salida.log`).
- **No ejecutes la suite completa en local salvo que el usuario lo pida.** Pasa solo los tests de tu tarea: `scripts/test-cambios.sh react` los elige según los ficheros cambiados (`--ver` enseña cuáles son sin ejecutarlos), o usa el filtro que diga la tarea. La completa la pasa la CI de GitHub en cada push.
- **Antes de crear una constante, un tipo o un helper, busca si ya existe** (`grep -rn`). Sobre todo los conjuntos de roles, los formatos de dinero y fecha y las ayudas de tests. Dos tareas en paralelo que crean lo mismo chocan al integrarlas.
- **Si no se puede cumplir una condición de la tarea** (falta una pantalla, una API o un permiso), pregunta con `orca orchestration ask`. No lo resuelvas por tu cuenta tocando ficheros que la tarea no permite.
- **Si encuentras un fallo fuera de tu tarea,** no lo arregles: descríbelo en el informe con los pasos para reproducirlo.
- **Arrancar la app en los tests es caro.** `AsociaWebFactory` ya copia una base de datos migrada y evita watchers de ficheros; en las clases que solo comprueban permisos, comparte la app con `IClassFixture<SharedApiFixture>` (un arranque por clase). Los tests que escriben datos siguen con su `ApiFixture` por caso.
