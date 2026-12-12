# 001 — Tareas del núcleo

Marcá `[x]` al terminar. Una tarea por commit. Responsable entre corchetes.

- [ ] **N-01 [Emi]** Crear proyecto en Supabase y app de WhatsApp en Meta (número de prueba). Iniciar la verificación del negocio en Meta.
  *Hecho cuando:* hay connection string de Postgres, token de WhatsApp de prueba y secretos locales cargados (fuera del repo).
- [x] **N-02 [Dev]** Crear la solución .NET (API + pruebas) con la estructura de carpetas de `docs/arquitectura.md`, configuración por variables de entorno y `GET /salud`.
  *Hecho cuando:* `dotnet run` levanta la API y `dotnet test` corre.
- [x] **N-03 [Dev]** `AppDbContext`, entidades y primera migración del modelo del núcleo. Datos de prueba: un club y un taller con un staff cada uno.
  *Hecho cuando:* la migración se aplica en Supabase y en el Postgres de las pruebas.
- [x] **N-04 [Dev]** `ClienteWhatsApp` con modo simulado y verificación de firma.
  *Hecho cuando:* pruebas con firma válida e inválida pasan.
- [x] **N-05 [Dev]** Webhook: GET de verificación y POST que guarda, deduplica, encola y responde 200.
  *Hecho cuando:* el mismo pedido dos veces guarda un solo mensaje y responde en < 2 s (N5).
- [x] **N-06 [Dev]** `ProcesadorMensajes` con cola, orden por teléfono y reprocesamiento al arrancar.
  *Hecho cuando:* prueba de integración: un mensaje sin procesar se procesa al reiniciar (N5).
- [x] **N-07 [Dev]** Router: staff, upsert de contacto, BAJA/ALTA, botones y pausados.
  *Hecho cuando:* pruebas de N2 y N4 pasan.
- [x] **N-08 [Dev]** IA: `IChatClient` con el adaptador de Anthropic por configuración, prompt compuesto, historial, tools con tope, `uso_ia`, reintento.
  *Hecho cuando:* una pregunta sobre la info del negocio se responde bien (N1), queda registro en `uso_ia` (N7) y el proveedor se elige por configuración (N6).
  *Nota:* probada con un doble de `IChatClient`. Pendiente: probar N1 contra el modelo real cuando esté cargada `IA__ApiKey`.
- [x] **N-09 [Dev]** `derivar_a_humano` y `AlertarStaff`, con pausa de 12 h y límite de alertas.
  *Hecho cuando:* los criterios de N3 pasan.
- [x] **N-10 [Dev]** Envíos con ventana de 24 h y regla de consentimiento dentro de `EnviarPlantilla`.
  *Hecho cuando:* prueba que confirma que a un contacto dado de baja no se le envía una plantilla de aviso.
- [x] **N-11 [Dev]** `scripts/simular-webhook.http` con texto, imagen y botón.
  *Hecho cuando:* se puede tener una conversación completa en modo simulado.
- [ ] **N-12 [Dev]** Dockerfile y despliegue de la API (Railway, Render o Fly.io).
  *Hecho cuando:* `/salud` responde en la URL pública.
  *Avance:* Dockerfile, `.dockerignore` y `render.yaml` listos y probados en local; pasos en `docs/despliegue.md`. Falta que Emi despliegue en Render y verifique `/salud`.
- [ ] **N-13 [Emi]** Conectar el webhook real de Meta y probar con el número de prueba.
  *Hecho cuando:* un mensaje real desde tu celular recibe respuesta.
