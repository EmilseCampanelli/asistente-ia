# Reglas para los agentes en este repositorio

Este proyecto se trabaja con **SDD (Spec-Driven Development)**. Leé `docs/constitucion.md` antes de cualquier cambio.

## Flujo

1. **Spec** (`specs/NNN-*/spec.md`): qué y por qué. La escribe o ajusta el Estratega o el PM; la aprueba Emi.
2. **Plan** (`plan.md`): cómo. Lo escribe el Arquitecto a partir de la spec aprobada.
3. **Tareas** (`tasks.md`): las arma el Arquitecto; el PM las ordena y sigue.
4. **Código:** el Dev implementa **una tarea por vez**, en el orden de `tasks.md`.

## Subagentes

- `arquitecto` (`.claude/agents/arquitecto.md`): escribe `plan.md` y `tasks.md`.
- `dev-senior` (`.claude/agents/dev-senior.md`): implementa una tarea por vez.

El contexto del negocio está en `organizacion/brief-del-negocio.md`.

## Reglas

- No escribas código que no corresponda a una tarea de `tasks.md`.
- Si la spec no alcanza o tiene un error, frená y proponé el cambio en la spec. No lo resuelvas solo en el código.
- Al terminar una tarea: marcala `[x]` en `tasks.md`, y si cambió algo del diseño, actualizá `plan.md` en el mismo commit.
- Cada criterio de aceptación de la spec tiene que tener su prueba (`tests/`) o su caso de conversación revisado.
- Mantenelo simple: si una solución necesita una librería nueva, una tabla nueva o una función nueva que el plan no menciona, preguntá antes.
- Nunca subas secretos ni datos reales de clientes al repositorio. Usá datos de prueba inventados.
- Mensajes de commit en español, cortos, con el id de la tarea: `N-03: guarda mensajes entrantes`.
