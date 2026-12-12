# 002 — Pádel v1: consultas, pedidos de turno y turnos liberados

**Estado:** aprobada por Emi (2026-12-12) · **Depende de:** 001-nucleo · **Pantallas:** en 004-panel

## Por qué

Los clubes pierden plata por turnos que se liberan y nadie ocupa, y pierden tiempo respondiendo siempre lo mismo por WhatsApp. La v1 ataca las dos cosas sin integrarse con su sistema de reservas: el staff sigue teniendo la última palabra.

## Historias y criterios de aceptación

### P1 — Responder consultas
Como jugador, quiero preguntar precios, horarios, ubicación, clases o torneos y tener la respuesta al instante.

- **Dado** que el club cargó su información (`negocios.info`), **cuando** un jugador pregunta algo que está ahí, **entonces** responde correctamente en 3 o 4 líneas como máximo.
- **Dado** algo que no está cargado, **entonces** no lo inventa y ofrece derivar (N3).

### P2 — Pedir un turno
Como jugador, quiero pedir un turno por WhatsApp sin tener que esperar a que alguien me atienda.

- **Dado** un jugador que quiere reservar, **cuando** conversa con el bot, **entonces** el bot junta día, hora y cantidad de jugadores (cancha opcional) y repite el pedido para que el jugador lo confirme.
- **Dado** un pedido confirmado por el jugador, **entonces** se crea una solicitud `pendiente`, el jugador recibe "Le paso tu pedido al club, te confirmo en breve" (nunca "reservado") y el staff recibe una alerta con link al pedido en el panel.
- **Dado** que el staff confirma el pedido en el panel, **entonces** la solicitud pasa a `confirmada` y el jugador recibe la confirmación (con plantilla si pasaron más de 24 h).
- **Dado** que el staff lo rechaza en el panel, con o sin una alternativa ("¿te sirve 21:30?"), **entonces** la solicitud pasa a `rechazada` y el jugador recibe el rechazo con la alternativa.
- **Dado** un pedido para una fecha u hora pasada, o fuera del horario del club, **entonces** el bot lo dice y no crea la solicitud.

### P3 — Avisar turnos liberados
Como club, quiero que un turno que se libera se ofrezca solo a los jugadores que suelen jugar a esa hora.

- **Dado** que el staff carga en el panel un turno liberado (cancha, día y hora), **entonces** el panel le muestra cuántos jugadores coinciden antes de enviar nada: "8 jugadores suelen jugar a esa hora".
- **Dado** que el staff toca "Avisar", **entonces** se envía la plantilla `turno_liberado` con el botón "Lo quiero" a esos jugadores, hasta un máximo configurable (20 por defecto).
- **Dado** que varios tocan "Lo quiero", **entonces** el turno es solo del **primero**; ese jugador recibe "¡Es tuyo! El club te confirma en un rato" y los demás reciben "Uh, ya se ocupó. Te avisamos en la próxima".
- **Dado** que alguien lo tomó, **entonces** el staff recibe una alerta ("Juan tomó la cancha 2 del jueves 20:00. Cargalo en tu sistema") y el panel lo muestra como tomado.
- **Dado** que nadie lo toma, **entonces** el ofrecimiento vence una hora antes del turno y no se aceptan más respuestas.
- Solo reciben avisos los jugadores con `acepta_avisos` y sin baja, y como máximo **un aviso por día** por jugador (configurable).

### P4 — Sumarse a los avisos
Como jugador, quiero elegir que me avisen cuando se libere un turno en mis horarios.

- **Dado** un jugador que todavía no acepta avisos, **cuando** termina una conversación de consulta o de pedido, **entonces** el bot le pregunta una sola vez si quiere recibir avisos de turnos libres y en qué días y horarios suele jugar.
- **Dado** que acepta, **entonces** se guarda el consentimiento (con fecha) y sus preferencias.
- **Dado** que el club ya tiene una lista de jugadores, **entonces** se puede importar por CSV desde el panel, solo con jugadores que hayan dado su consentimiento.

## Casos de conversación a probar

1. "¿Cuánto sale el turno el sábado a la noche?" → precio correcto según la info cargada.
2. "¿Tienen estacionamiento?" (no cargado) → no inventa, ofrece derivar.
3. "Quiero reservar mañana a las 9 para 4" → junta datos, repite, crea solicitud pendiente.
4. "Reservame el lunes" (sin hora) → pregunta la hora.
5. Pedido a las 3 de la mañana → avisa que el club está cerrado.
6. Staff carga en el panel la cancha 1 hoy 18:30 → ve los candidatos sin enviar nada.
7. Staff cancela antes de avisar → no se envía nada.
8. Dos jugadores tocan "Lo quiero" casi a la vez → uno solo se lo queda.
9. Jugador toca "Lo quiero" después del vencimiento → "ya no está disponible".
10. Jugador escribe "BAJA" → no recibe el próximo aviso.

## Fuera de alcance (v1)

Disponibilidad real de canchas, integración con ATC o Playtomic, cobro de seña, luces, cámaras, precios dinámicos.
