# 001 — Núcleo: WhatsApp + IA

**Estado:** aprobada por Emi (2026-12-11) · **Depende de:** nada · **Lo usan:** 002-padel, 003-taller, 004-panel

## Por qué

Pádel y taller necesitan lo mismo de base: recibir mensajes de WhatsApp, saber de qué negocio son, responder con IA usando la información del negocio, y avisar a una persona cuando la IA no puede resolver. Construirlo una vez evita duplicar trabajo.

## Quiénes lo usan

- **Cliente:** jugador del club o cliente del taller. Escribe al WhatsApp del negocio.
- **Staff:** dueño o encargado. Gestiona desde el panel (004) y recibe alertas por WhatsApp.
- **Nosotros (operadores):** damos de alta negocios y miramos costos.

## Historias y criterios de aceptación

### N1 — El cliente recibe una respuesta útil
- **Dado** un negocio con su información cargada, **cuando** un cliente pregunta algo que está en esa información, **entonces** recibe una respuesta correcta en menos de 10 segundos.
- **Dado** que pregunta algo que no está cargado, **entonces** la IA dice que no lo sabe y ofrece que lo contacte una persona. No inventa.
- **Dado** que el cliente escribió en las últimas 24 h, **cuando** vuelve a escribir, **entonces** la IA tiene en cuenta lo que se habló.

### N2 — El staff no conversa con el bot
- **Dado** un teléfono cargado como staff, **cuando** escribe al número del negocio, **entonces** recibe "Para gestionar, entrá al panel: [link]" y no se llama a la IA.

### N3 — Derivar a una persona
- **Dado** que el cliente pide hablar con alguien, o la IA no puede resolver, **cuando** se deriva, **entonces** el staff recibe una alerta con link a la conversación en el panel, y el cliente recibe "Le avisé a [negocio], te van a responder por acá".
- **Dado** un cliente derivado, **cuando** vuelve a escribir en las próximas 12 h, **entonces** el bot no conversa: el mensaje queda en el panel y se alerta al staff (como máximo una alerta cada 30 minutos por conversación).
- La respuesta del staff y la reactivación del bot se hacen desde el panel (004).

### N4 — Darse de baja
- **Dado** cualquier cliente, **cuando** escribe "BAJA" (sin importar mayúsculas o espacios), **entonces** queda sin avisos, recibe una confirmación y nunca más se le envía una plantilla de aviso.
- **Dado** un cliente dado de baja, **cuando** escribe "ALTA", **entonces** vuelve a aceptar avisos.

### N5 — Nada se pierde ni se duplica
- **Dado** que Meta reenvía el mismo mensaje, **entonces** se ignora.
- **Dado** que la API se reinicia con mensajes sin procesar, **cuando** vuelve a arrancar, **entonces** los procesa (solo los de las últimas 24 h).
- **Dado** que falla la IA o el envío, **entonces** el mensaje queda guardado con el error, el cliente recibe "Tuvimos un problema, en un rato te respondemos" (si se puede enviar) y el staff recibe una alerta.
- **Dado** un pedido al webhook sin firma válida de Meta, **entonces** se rechaza.

### N6 — IA intercambiable
- **Dado** que se cambia el proveedor o el modelo de IA en la configuración, **entonces** la API funciona igual sin cambios de código (siempre que exista el adaptador).

### N7 — Costos a la vista
- **Dado** cualquier llamada a la IA, **entonces** se registran proveedor, modelo y tokens por negocio.
- **Dado** un mes, **entonces** se puede ver por negocio: tokens de IA y plantillas enviadas.

## Requisitos no funcionales

- El webhook responde a Meta en menos de 2 segundos.
- Respuesta al cliente en menos de 10 segundos en el 95% de los casos.
- Costo de IA objetivo: menos de US$0,05 por conversación.
- Los logs no muestran el contenido de los mensajes ni datos personales.

## Fuera de alcance (v1)

Audios, pagos, otros idiomas, integraciones con sistemas de reserva o de gestión.
