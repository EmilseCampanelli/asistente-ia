# 004 — Panel web del dueño

**Estado:** aprobada por Emi (2026-12-12) · **Depende de:** 001-nucleo · **Usa:** 002-padel, 003-taller

## Por qué

El dueño o el encargado necesita ver y resolver lo que genera el asistente (pedidos de turno, conversaciones derivadas, turnos liberados, estado de los autos) sin aprender comandos. Lo va a usar casi siempre desde el celular, entre turno y turno.

## Quiénes lo usan

- **Dueño:** ve y gestiona todo su negocio.
- **Staff:** lo mismo, salvo editar la información del negocio.

En la v1 los negocios y sus usuarios los damos de alta nosotros. No hay registro abierto.

## Historias y criterios de aceptación

### A1 — Entrar y ver solo lo mío
- **Dado** un usuario dado de alta, **cuando** entra con su email y contraseña (o link mágico), **entonces** ve el panel de su negocio.
- **Dado** un usuario de un negocio, **cuando** intenta ver datos de otro negocio (por ejemplo cambiando un id en la URL), **entonces** recibe "no encontrado".
- **Dado** que la sesión vence, **entonces** vuelve al login sin perder la página a la que quería ir.

### A2 — Inicio
- **Dado** que entra al panel, **entonces** ve primero lo que necesita acción: pedidos de turno pendientes y conversaciones derivadas sin responder, con su cantidad.
- Debajo, los números de la semana: consultas atendidas por el asistente, pedidos de turno, y según el rubro, turnos liberados que se ocuparon (pádel) o avisos de service y diagnósticos (taller).

### A3 — Pedidos de turno
- **Dado** un pedido pendiente, **entonces** ve cliente, día, hora y detalle (jugadores o motivo), y puede **Confirmar** o **Rechazar** con un mensaje opcional ("¿te sirve 21:30?").
- **Dado** que confirma o rechaza, **entonces** el cliente recibe el aviso (P2) y el pedido sale de pendientes.
- **Dado** que dos personas del staff resuelven el mismo pedido a la vez, **entonces** gana la primera y la otra ve "Ya lo resolvió [nombre]".

### A4 — Conversaciones
- **Dado** la lista de conversaciones, **entonces** ve primero las derivadas sin responder, después las más recientes.
- **Dado** una conversación, **entonces** ve todos los mensajes (cliente, asistente y personas) en orden.
- **Dado** una conversación dentro de las 24 h, **entonces** puede responder escribiendo; el mensaje sale por WhatsApp como texto.
- **Dado** una conversación de hace más de 24 h, **entonces** el panel explica que no se puede responder por WhatsApp hasta que el cliente vuelva a escribir.
- **Dado** una conversación derivada, **entonces** puede tocar **"Devolver al asistente"** y el bot vuelve a atender a ese cliente.

### A5 — Pádel: turnos liberados
- **Dado** que carga cancha, día y hora, **entonces** ve cuántos jugadores van a recibir el aviso antes de enviarlo.
- **Dado** que toca **Avisar**, **entonces** se envían los avisos (P3) y el turno aparece como "ofrecido".
- **Dado** que alguien lo toma, **entonces** el turno aparece como "tomado por [nombre]" (con actualización automática, sin recargar).
- Puede cancelar un turno ofrecido.

### A6 — Pádel: jugadores
- Ve la lista de jugadores con su consentimiento y sus días y horarios habituales; puede editarlos.
- Puede importar jugadores desde un CSV; las filas sin consentimiento se rechazan y se informan.

### A7 — Taller: vehículos
- Busca por patente o nombre del cliente.
- Cambia el estado de un vehículo con un toque; si corresponde, el cliente recibe el aviso (T2) y el panel muestra "Avisado" con la hora.
- Si la patente no existe, puede crearla con nombre y teléfono del cliente.
- Puede registrar un service (fecha y km).
- Puede importar vehículos desde un CSV.

### A8 — Taller: diagnósticos
- Ve los diagnósticos iniciales (síntomas, causas posibles, urgencia), los de urgencia alta destacados.
- Puede cargar qué encontró el mecánico después de revisar el auto.

### A9 — Mi negocio
- El dueño edita la información que usa el asistente: dirección, horarios, precios, canchas o servicios, preguntas frecuentes.
- **Dado** que guarda cambios, **entonces** el asistente los usa desde la próxima respuesta.
- Ve quiénes reciben alertas por WhatsApp.

### A10 — Pensado para el celular
- Todas las pantallas se usan en un celular de 360 px de ancho sin scroll horizontal.
- Las acciones principales (confirmar, avisar, cambiar estado) están al alcance del pulgar.
- Las listas se actualizan solas cada 30 segundos mientras la pantalla está abierta.

## Fuera de alcance (v1)

Registro abierto de negocios, invitar usuarios desde el panel, roles finos, notificaciones push del navegador, modo sin conexión, reportes exportables, cobros.
