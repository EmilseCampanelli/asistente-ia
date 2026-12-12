# Asistente IA por WhatsApp — pádel y talleres

Un asistente por WhatsApp, con IA, para dos tipos de negocio:

- **Clubes de pádel:** responde consultas, toma pedidos de turno y avisa a jugadores habituales cuando se libera un turno.
- **Talleres mecánicos:** avisa cuándo toca el service, avisa el estado del vehículo y hace un diagnóstico inicial, sin precio.

Estado: **v1 en diseño.** Todavía no hay código.

## Cómo trabajamos: SDD (Spec-Driven Development)

Nada se programa sin una spec aprobada. Cada funcionalidad tiene su carpeta en `specs/` con tres archivos, que se escriben en este orden:

1. **`spec.md` — qué y por qué.** Historias de usuario, criterios de aceptación y lo que queda afuera. No habla de tecnología.
2. **`plan.md` — cómo.** Tablas, flujos, funciones, decisiones técnicas.
3. **`tasks.md` — en qué orden.** Tareas chicas, cada una con su "hecho cuando".

Si al programar aparece algo que la spec no contempla, **primero se actualiza la spec**, después el código.

## Orden de lectura

1. `docs/constitucion.md` — los principios que no se negocian.
2. `docs/arquitectura.md` — la foto general.
3. `specs/001-nucleo/` — lo que comparten pádel y taller. **Se construye primero.**
4. `specs/002-padel/` — la v1 para clubes.
5. `specs/003-taller/` — la v1 para talleres. Usa `docs/taller-fallas-comunes.md`, que completa quien conoce el oficio.
6. `specs/004-panel/` — el panel web del dueño.

`CLAUDE.md` tiene las reglas para los agentes que trabajan en este repositorio.

## La organización

`organizacion/` tiene el Brief del negocio, el Tablero, el CRM y las instrucciones de los agentes. Empezá por `organizacion/README.md`. El Arquitecto y el Dev Senior son subagentes de Claude Code (`.claude/agents/`); el resto son proyectos de Claude.

## Stack

- **API en .NET 10:** recibe el webhook de WhatsApp, habla con la IA y expone los endpoints del panel.
- **Panel web en React:** para el dueño o el staff, pensado para el celular.
- **Supabase:** base de datos Postgres y login del panel.
- **WhatsApp Cloud API** (Meta) y **IA intercambiable** (Claude en la v1).

## Para arrancar

- .NET 10 SDK, Node 20+ y Docker (para las pruebas de integración).
- Proyecto en Supabase (base y login).
- Cuenta de desarrollador en Meta con una app de WhatsApp (sirve el número de prueba que da Meta).
- API key personal de Anthropic.
- Mientras no esté aprobado WhatsApp, se prueba con `WhatsApp__Modo=simulado` y `scripts/simular-webhook.http`.
