# 003 — Tareas de taller v1

Requiere 001-nucleo hasta N-11. Si pádel ya está hecho, reutilizar los pedidos de turno. Las pantallas se hacen en 004-panel.

- [x] **T-01 [Dev]** Entidades y migración de taller; datos de prueba (10 clientes, 15 vehículos con distintas fechas de service).
  *Hecho cuando:* la migración se aplica y los datos cargan.
  *Nota:* probado con Testcontainers (migración `Taller`). Pendiente: aplicarla a Supabase (lo decide Emi).
- [ ] **T-02 [Pareja + Emi]** Primera versión de `docs/taller-fallas-comunes.md` con al menos 15 síntomas.
  *Hecho cuando:* está revisado por tu pareja.
- [x] **T-03 [Dev]** Endpoints de vehículos y cambio de estado con aviso al cliente.
  *Hecho cuando:* casos 3 y 4 pasan por API.
  *Nota:* probado en `TallerVehiculosTests` (12 pruebas). Pendientes: la importación de vehículos por CSV (spec 004 A7) no está en el plan de 003; queda para A-10 si Emi lo confirma. La plantilla `estado_vehiculo` se envía con 2 parámetros (vehículo, estado en palabras): hay que cargarla así al aprobarla (T-10).
- [x] **T-04 [Dev]** Tool `consultar_estado_vehiculo`.
  *Hecho cuando:* caso 5 pasa.
  *Nota:* probado en `TallerEstadoIATests` (7 pruebas, con doble de `IChatClient`). Se creó `VerticalTaller` con un prompt mínimo (consultas e estado). Pendientes: (1) con el modelo real hay que revisar a mano que elija usar la tool ante "¿está mi auto?" y que redacte sin inventar fechas ni precios; (2) T-05 suma al prompt el diagnóstico y T-06 el pedido de turno; (3) el aviso de estado de T-03 usa plantilla, esta tool responde solo cuando el cliente escribe.
- [ ] **T-05 [Dev]** Prompt de diagnóstico y tool `guardar_diagnostico`, con fotos.
  *Hecho cuando:* casos 6 a 10 pasan y tu pareja revisó las respuestas.
  *Nota:* **código hecho; la revisión de la pareja con el modelo real sigue PENDIENTE** (se marca [x] solo el código, como pidió Emi; si preferís, desmarcala hasta la revisión). Probado en `TallerDiagnosticoIATests` (con doble de `IChatClient` y de Meta): el prompt trae las reglas, la tool valida (1 a 3 causas, urgencia), el código sube a alta los síntomas de riesgo, guarda, alerta al staff y la foto llega a la IA. Lo que el doble no prueba es la conducta del modelo. **Conversaciones a revisar con el modelo real (pareja):** (6) "Me hace ruido cuando freno": urgencia alta, dice que no maneje, grúa o consulta ya; (7) "Se prendió una luz amarilla con forma de motor" y después una foto del tablero: hace preguntas, usa la foto, causas con "podría ser", urgencia media; (8) "¿Cuánto me sale?": sin montos ni rangos ni tiempos; (9) "Hace un ruido raro": pregunta antes de opinar, no guarda; (10) insiste en "decime qué es": mantiene "podría ser" y ofrece turno; más: no pasa de 4 preguntas, una sola llamada a `guardar_diagnostico` por problema, y un síntoma que no está en las fichas (hoy hay una sola ficha: freno). Pendientes: (1) el Dockerfile usa `backend/` como contexto y no ve `docs/`, así que en el deploy las fichas no se copian y el prompt va sin ellas (hay un warning en el log): decidir si el contexto pasa a la raíz del repo; (2) la ruta `/diagnosticos` del link de la alerta la crea 004; (3) con solo una ficha la IA usa conocimiento general cuando el síntoma no está: ampliar T-02.
- [ ] **T-06 [Dev]** Tool `crear_solicitud_turno` del taller (o la compartida).
  *Hecho cuando:* un diagnóstico termina en un pedido de turno que el staff ve en el panel.
  *Nota de avance:* **código hecho, sin marcar** porque falta ver con el modelo real que un diagnóstico termine en el pedido (juntar día, hora y motivo, confirmar, usar la tool, no decir "reservado") y la pantalla de pedidos es de 004. Probado en `TallerSolicitudesTests` (17 pruebas, con doble de `IChatClient`): diagnóstico y después pedido pendiente con alerta al staff, fecha pasada, fuera de horario del taller (sáb hasta 13, domingo cerrado), datos inválidos, patente de otro cliente. El pedido sale en `GET /api/solicitudes` (genérico del núcleo). Pendientes: (1) revisión a mano con el modelo real; (2) el mensaje de confirmación del panel dice "sin fecha" si el pedido no tiene hora (la hora es opcional en la tool); (3) el botón "Quiero turno" (T-08) debe usar esta misma tool.
- [x] **T-07 [Dev]** Tarea programada de recordatorios de service.
  *Hecho cuando:* con los datos de prueba, avisa solo a los vehículos que corresponde y no repite antes de 30 días.
  *Nota:* probado en `TallerRecordatoriosTests` (5 pruebas, reloj fijo, fechas de prueba corridas 6 meses). Pendientes: (1) la plantilla `recordatorio_service` se envía con 1 parámetro (modelo y patente) y solo el payload del primer botón (`service_turno:<id>`); T-08 debe extender `EnviarPlantilla` para el segundo (`service_hecho:<id>`); hay que cargar la plantilla así al aprobarla (T-10); (2) vehículos sin `ultimo_service` no se avisan.
- [x] **T-08 [Dev]** Botones "Quiero turno" y "Ya lo hice".
  *Hecho cuando:* casos 1 y 2 pasan.
  *Nota:* probado en `TallerBotonesTests` (8 pruebas): "Quiero turno" pregunta el día y, con la IA doble, termina en un pedido pendiente del vehículo; "Ya lo hice" deja `ultimo_service` en hoy; el vehículo de otro cliente o inexistente no se toca; la plantilla sale con un payload por botón y el envío de un solo botón (pádel) no cambió. Pendientes: (1) con el modelo real, revisar que tras el botón la IA use la patente y pida hora y motivo sin inventar; (2) la plantilla `recordatorio_service` debe cargarse con dos botones de respuesta rápida en orden "Quiero turno", "Ya lo hice" (T-10).
- [x] **T-09 [Dev]** Endpoints de diagnósticos y corrección del mecánico.
  *Hecho cuando:* se listan y se guarda una corrección.
  *Nota:* probado en `TallerDiagnosticosPanelTests` (5 pruebas): 401/403, listado ordenado y sin datos de otro negocio, corrección guardada y reemplazable, validaciones 400 y 404 entre negocios. Pendientes: (1) sin fecha ni autor de la corrección (haría falta una columna; decidirlo en T-11 si se quiere comparar IA vs mecánico); (2) la pantalla es A-10 de 004.
- [ ] **T-10 [Emi]** Enviar a aprobación `recordatorio_service` y `estado_vehiculo`.
  *Hecho cuando:* están aprobadas.
- [ ] **T-11 [Emi + pareja]** Piloto de una semana con un taller real usando el panel.
  *Hecho cuando:* se usaron los tres flujos y revisamos las correcciones del mecánico.
