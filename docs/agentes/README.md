# Notas de zona para agentes

AGENTS.md dice **cómo se trabaja** en el proyecto. Estas notas recogen **lo que se ha aprendido** en cada zona del código: reglas que no se ven a primera vista, decisiones del usuario y trampas ya encontradas. Así, un agente que empieza de cero, sin contexto, se pone al día en minutos.

| Zona | Fichero | Qué cubre |
|---|---|---|
| Interfaz (Razor) | [interfaz.md](interfaz.md) | Sistema de botones, estilo Natura, filtros, pastillas, menú y 390 px |
| Frontend (React) | [frontend.md](frontend.md) | App en `/app`: rutas, menú, traducciones, API, errores, tema, guardas y PWA |
| API | [api.md](api.md) | Base de `/api/v1`, ProblemDetails con código, CSRF, sesión por API, OpenAPI y hosting de React |
| Tesorería | [tesoreria.md](tesoreria.md) | Cuotas, banco (importación y emparejamiento), contabilidad, caja e informes |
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
