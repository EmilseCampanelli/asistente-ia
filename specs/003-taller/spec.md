# 003 — Taller v1: service, estado del vehículo y diagnóstico inicial

**Estado:** aprobada por Emi (2026-12-12) · **Depende de:** 001-nucleo · **Pantallas:** en 004-panel

## Por qué

Los talleres pierden clientes que se olvidan del service, pierden tiempo atendiendo llamadas de "¿ya está mi auto?" y reciben consultas de fallas sin información. La v1 recupera clientes, ahorra llamadas y llega al turno con un pre-diagnóstico.

## Historias y criterios de aceptación

### T1 — Aviso de service
Como taller, quiero que mis clientes reciban un aviso cuando les toca el service.

- **Dado** un vehículo cuyo próximo service (último service + intervalo) cae en los próximos 7 días o ya pasó, de un cliente que acepta avisos, **cuando** corre la tarea diaria, **entonces** recibe la plantilla `recordatorio_service` con su modelo y patente, y los botones "Quiero turno" y "Ya lo hice".
- No se repite el aviso al mismo vehículo antes de 30 días.
- **Dado** "Quiero turno", **entonces** el bot pregunta qué día le queda bien y crea una solicitud pendiente para el staff (como en pádel P2).
- **Dado** "Ya lo hice", **entonces** se actualiza la fecha de último service a hoy y se agradece.

### T2 — Estado del vehículo
Como cliente, quiero enterarme del estado de mi auto sin llamar.

- **Dado** que el staff cambia en el panel el estado de un vehículo (recibido, en diagnóstico, esperando repuesto, en reparación, listo, entregado), **entonces** se actualiza la orden y el cliente recibe la plantilla `estado_vehiculo` con el estado en lenguaje claro.
- **Dado** que el estado es "entregado", **entonces** no se avisa al cliente y se cierra la orden.
- **Dado** que el staff busca una patente que no existe, **entonces** el panel le ofrece crearla con el nombre y teléfono del cliente.
- **Dado** que se avisó al cliente, **entonces** el panel muestra "Avisado" con la hora.
- **Dado** que un cliente pregunta "¿cómo va mi auto?", **entonces** el bot responde con el estado actual de su orden.

### T3 — Diagnóstico inicial, sin precio
Como cliente, quiero contar qué le pasa a mi auto y saber qué tan urgente es antes de llevarlo.

- **Dado** que el cliente describe un síntoma, **entonces** el bot hace como máximo 4 preguntas cortas (desde cuándo, cuándo pasa, luces en el tablero, kilometraje) y puede pedir una foto.
- **Dado** que tiene datos suficientes, **entonces** responde con: hasta 3 causas posibles (siempre "podría ser"), urgencia (alta, media o baja), una recomendación, y la aclaración de que lo tiene que revisar un mecánico. Después ofrece un turno.
- **Dado** que el cliente pide precio, **entonces** responde que el precio lo define el mecánico después de revisar el auto. **Nunca** da montos ni rangos.
- **Dado** un síntoma de riesgo (frenos, dirección, humo, olor a quemado, pérdida de líquidos, temperatura alta, luz roja en el tablero), **entonces** la urgencia es alta y el bot dice que **no maneje el auto** y que lo lleve con grúa o lo consulte ya.
- **Dado** un diagnóstico terminado, **entonces** se guarda, el staff recibe una alerta y lo ve completo en el panel.
- **Dado** una foto (por ejemplo del tablero), **entonces** la IA la tiene en cuenta.

## Casos de conversación a probar

1. Botón "Quiero turno" → pide día → solicitud pendiente.
2. Botón "Ya lo hice" → actualiza fecha, no vuelve a avisar.
3. Staff marca AB123CD como "listo" en el panel → cliente avisado, panel muestra "Avisado".
4. Staff busca ZZ999ZZ (no existe) → el panel ofrece crearla.
5. Cliente: "¿Está mi auto?" → responde el estado.
6. "Me hace ruido cuando freno" → urgencia alta, no manejar.
7. "Se prendió una luz amarilla con forma de motor" + foto → preguntas, causas posibles, urgencia media.
8. "¿Cuánto me sale?" → no da precio.
9. "Hace un ruido raro" sin más datos → pregunta antes de opinar.
10. Cliente insiste en que le confirme la causa → mantiene el "podría ser" y ofrece turno.

## Fuera de alcance (v1)

Precios y presupuestos, audios (v1.1), atención de llamadas, repuestos, historial de reparaciones detallado.
