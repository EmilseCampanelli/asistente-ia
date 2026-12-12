# 004 — Tareas del panel

Las tareas de API (A-02 a A-05) requieren 001-nucleo hasta N-08. Las pantallas de pádel y taller requieren sus endpoints (002 y 003).

- [ ] **A-01 [Emi]** Activar Supabase Auth y crear los usuarios de prueba (un dueño de club y uno de taller), vinculados en `staff.usuario_id`.
  *Hecho cuando:* se puede obtener un token de prueba.
- [x] **A-02 [Dev]** Autenticación JWT en la API, `UsuarioActual`, CORS y `GET /api/yo`.
  *Hecho cuando:* prueba de integración: un usuario de un negocio recibe 404 al pedir datos de otro (A1).
  *Nota:* probado con `WebApplicationFactory`, Postgres real y tokens ES256 firmados con una clave de prueba inventada (`PanelAutenticacionTests`), sin llamar a Supabase. Se agregó `Microsoft.AspNetCore.Authentication.JwtBearer` (lo nombra el plan). **Pendiente (A-01, Emi):** configurar `Auth__SupabaseUrl` (y `Panel__Url`) en Render y probar con un token real; si el proyecto firma con secreto HS256 en vez de claves asimétricas (JWKS), hay que ajustar la validación. **Pendiente (decisión de Emi):** el paquete trae como dependencia `Microsoft.Bcl.Cryptography` 10.0.2, con un aviso NU1903 de vulnerabilidad; se resuelve cuando salga una versión corregida o fijando una más nueva.
- [x] **A-03 [Dev]** Endpoints de pedidos de turno (listar, confirmar, rechazar) con control de concurrencia.
  *Hecho cuando:* criterios de A3 pasan por API.
  *Nota:* probado en `PanelPedidosTests` (Postgres real, WhatsApp simulado, JWT de prueba): lista, confirmar/rechazar, aviso por texto dentro de 24 h y por plantilla fuera, 409 con el nombre de quien resolvió, dos pedidos simultáneos (gana uno solo, un solo aviso) y 404 entre negocios. **Pendiente (P-09, Emi):** la plantilla `solicitud_actualizada` se envía con 3 parámetros de cuerpo: `{{1}}` resultado ("confirmado"/"rechazado"), `{{2}}` día y hora, `{{3}}` mensaje del staff (o "Gracias por escribirnos."); el texto enviado a Meta tiene que respetar ese orden.
- [x] **A-04 [Dev]** Endpoints de conversaciones (lista, detalle, responder, devolver al asistente).
  *Hecho cuando:* criterios de A4 pasan por API.
  *Nota:* probado en `PanelConversacionesTests` (Postgres real, WhatsApp simulado, JWT de prueba): orden de la lista (derivadas sin responder primero), detalle en orden, responder dentro de 24 h (se guarda `persona`), 422 fuera de 24 h sin enviar nada, 400 con texto vacío, devolver limpia `pausado_hasta` y 404 entre negocios. **Decisión tomada (a confirmar):** responder no cambia `pausado_hasta` (el bot sigue pausado hasta devolverla o hasta que venza); "sin responder" = derivada y sin mensaje de persona posterior al último del cliente.
- [x] **A-05 [Dev]** Endpoints de negocio, staff, contactos e importación CSV, e `/api/inicio`.
  *Hecho cuando:* criterios de A2, A6 (importación) y A9 pasan por API.
  *Nota:* probado en `PanelNegocioTests` (Postgres real, JWT de prueba). **Decisión tomada (a confirmar por Emi):** la importación CSV nunca marca `acepta_avisos`; en pádel exige la columna `acepta_avisos` (si/no), rechaza e informa las filas sin "si" y crea las demás con `acepta_avisos = false` (el consentimiento lo da el jugador por WhatsApp), así que esos jugadores no reciben avisos hasta entonces. Si Emi quiere que la declaración del club cuente como consentimiento, hay que decirlo en la spec 002/004. **Pendiente (tareas de taller):** `/api/inicio` no trae todavía las métricas de taller (avisos de service, diagnósticos, vehículos listos) y la importación en taller solo crea contactos (`telefono`, `nombre`); las columnas de vehículos se suman cuando exista la tabla (003).
- [ ] **A-06 [Dev]** Crear el frontend (Vite + React + TS + Tailwind + shadcn/ui), login con Supabase, cliente de API con el token, navegación inferior.
  *Hecho cuando:* se entra con el usuario de prueba y se ve la navegación según el rubro.
  *Avance (sin marcar):* hecho en `frontend/`: Vite + React + TS estricto + Tailwind + shadcn/ui, login con Supabase, cliente de API con el token, `/api/yo` para el rubro, barra inferior y menú lateral por rubro, pantallas pendientes como "Próximamente". Verificado: `npm run build`, `npm test` (9 pruebas: cliente de API con `fetch` doble y navegación por rubro con un `/api/yo` falso) y pantalla de login cargando en el servidor de desarrollo. **Pendiente de A-01 (Emi):** entrar con el usuario de prueba y ver la navegación real; recién ahí se marca `[x]`.
- [x] **A-07 [Dev]** Pantallas Inicio y Pedidos.
  *Hecho cuando:* se confirma y rechaza un pedido desde el celular.
  *Nota:* probado con Vitest + Testing Library y un doble de la API (`Pedidos.test.tsx`): lista con día, hora y detalle, confirmar con mensaje, rechazar sin mensaje, `avisado: false` ("El cliente no recibió el aviso, escribile vos."), 409 con "Ya lo resolvió X" (sin más acciones), vacío y error de carga; Inicio de pádel y de taller. `npm run build`, `npm test` (19) y `npm run lint` pasan. **Pendiente (A-01/A-12, Emi):** la prueba en un celular real con el login real. Inicio de taller solo muestra lo común hasta que `/api/inicio` traiga las métricas de taller (003). El detalle del pedido muestra `jugadores`, `cancha` y `motivo` si vienen; si el detalle de taller usa otras claves, se ajusta con 003.
- [x] **A-08 [Dev]** Pantallas de Conversaciones.
  *Hecho cuando:* se responde una conversación derivada y se devuelve al asistente.
- [x] **A-09 [Dev]** Pantallas de pádel: Turnos libres y Jugadores. *(Incluye la importación de jugadores por CSV (A6). Pendiente: prueba en celular real en A-12 y login real con A-01.)*
  *Hecho cuando:* criterios de A5 y A6 se cumplen desde el celular.
- [ ] **A-10 [Dev]** Pantallas de taller: Vehículos y Diagnósticos.
  *Hecho cuando:* criterios de A7 y A8 se cumplen desde el celular.
- [x] **A-11 [Dev]** Pantalla Mi negocio.
  *Hecho cuando:* un cambio de horario se refleja en la siguiente respuesta del asistente.
  *Nota:* backend: `PanelNegocioTests.Un_cambio_de_horario_...` edita el horario por `PUT /api/negocio/info` y comprueba que la siguiente respuesta (negocio leído de la base como hace `ProcesadorMensajes`, IA doble) lleva el horario nuevo y que `crear_solicitud_turno` ya valida contra él. Frontend: `paginas/MiNegocio.tsx` e `infoNegocio.ts` con 12 pruebas (`MiNegocio.test.tsx`). `npm run build`, `npm test` (51), `npm run lint` y `dotnet test` pasan. **Pendiente (A-01/A-12, Emi):** probarla en un celular real con el login real. **Decisión tomada (a confirmar):** en taller no hay formato de `info` definido (003 solo lista dirección, horario, servicios, marcas), así que se editan dirección, horario y preguntas frecuentes, y el resto como "datos de texto" con nombre libre; si 003 define claves fijas, se ajusta.
- [ ] **A-12 [Dev]** Despliegue del panel y prueba de todas las pantallas en un celular real.
  *Hecho cuando:* checklist de A10 cumplido.
