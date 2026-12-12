# 002 — Tareas de pádel v1

Requiere 001-nucleo hasta N-11. Las pantallas se hacen en 004-panel.

- [x] **P-01 [Dev]** Entidades y migración de pádel; datos de prueba (club con info completa y 10 jugadores con preferencias).
  *Hecho cuando:* la migración se aplica y los datos cargan.
  *Nota:* probado con Testcontainers (migración `Padel`). **Pendiente (Emi):** aplicar la migración a Supabase cuando decida.
- [x] **P-02 [Dev]** Prompt de pádel y respuesta de consultas.
  *Hecho cuando:* casos 1 y 2 de la spec pasan en modo simulado.
  *Nota:* probado con el doble de `IChatClient` (`PadelConsultasTests`). **Pendiente (con API key):** revisar a mano con el modelo real los casos 1 y 2 (precio de "sábado a la noche" y que no invente el estacionamiento).
- [x] **P-03 [Dev]** Tool `crear_solicitud_turno` con validaciones y alerta al staff.
  *Hecho cuando:* casos 3, 4 y 5 pasan.
  *Nota:* probado con el doble de `IChatClient` y reloj fijo (`PadelSolicitudesTests`). **Pendiente (con API key):** revisar a mano con el modelo real que junte los datos, repita el pedido, espere la confirmación y no diga "reservado". **Pendiente (004-panel):** el link de la alerta apunta a `<Panel:Url>/solicitudes`; ajustar si la pantalla usa otra ruta.
- [x] **P-04 [Dev]** Tool `guardar_preferencias_avisos` y oferta de avisos al final de la conversación (P4).
  *Hecho cuando:* un jugador acepta, queda con consentimiento y preferencias, y no se le vuelve a ofrecer.
  *Nota:* probado con el doble de `IChatClient` (`PadelAvisosTests`). **Pendiente (con API key):** revisar a mano que el modelo ofrezca los avisos una sola vez, al final, y no antes de que el jugador acepte. **Pendiente (decisión de Emi):** un "no" no se guarda (no hay campo para eso), así que en otra conversación se le puede volver a ofrecer; ver `plan.md`.
- [x] **P-05 [Dev]** Cálculo de candidatos y endpoints de turnos liberados (candidatos, crear y avisar, cancelar).
  *Hecho cuando:* casos 6 y 7 pasan por API; se respetan los topes por turno y por día.
  *Nota:* probado con `WebApplicationFactory` y Postgres real (`PadelTurnosLiberadosTests`), WhatsApp simulado. **Pendiente (004-panel A-02):** los endpoints responden 401 hasta que A-02 registre su `INegocioActual` (JWT + `staff.usuario_id`); `creado_por` queda vacío hasta entonces. **Pendiente (Emi, P-09):** la plantilla `turno_liberado` tiene que declarar un botón de respuesta rápida y 3 variables (cancha, día, hora).
- [x] **P-06 [Dev]** `UPDATE` condicional para tomar el turno y botón "Lo quiero".
  *Hecho cuando:* prueba de integración con 10 intentos en paralelo deja un solo ganador (caso 8).
  *Nota:* probado con Postgres real y 10 conexiones simultáneas, repetido en 5 rondas (`PadelBotonesTests`); incluye el caso 9 a nivel de botón (vencido por `vence_en`). **Pendiente (004-panel):** el link de la alerta apunta a `<Panel:Url>/turnos-liberados`; ajustar si la pantalla usa otra ruta. **Pendiente (P-07):** la tarea de vencimiento solo cambia el estado a `vencido`; el botón ya rechaza por `vence_en` sin esperarla.
- [x] **P-07 [Dev]** Tarea programada de vencimiento.
  *Hecho cuando:* caso 9 pasa.
  *Nota:* probado con reloj fijo y Postgres real (`PadelVencimientoTests`): vence solo `ofrecido` con `vence_en` pasado, es idempotente y el servicio arranca y se detiene rápido. Sin pendientes.
- [x] **P-08 [Dev]** Endpoints de jugadores y preferencias.
  *Hecho cuando:* se listan y editan desde la API.
  *Nota:* probado con `WebApplicationFactory` y Postgres real (`PadelJugadoresTests`). **Pendiente (004-panel A-02):** responden 401 hasta que A-02 registre su `INegocioActual`. Editar preferencias nunca cambia el consentimiento ni la baja (ver `plan.md`).
- [ ] **P-09 [Emi]** Enviar a aprobación de Meta `turno_liberado`, `solicitud_actualizada` y `alerta_staff`.
  *Hecho cuando:* están aprobadas.
- [ ] **P-10 [Emi + pareja]** Cargar el club piloto real y probar una semana con el staff usando el panel.
  *Hecho cuando:* el club usó los tres flujos (consulta, pedido, turno liberado) y anotamos qué mejorar.
