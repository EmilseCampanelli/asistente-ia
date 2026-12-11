# Diseño técnico v2 — API .NET + panel web

Todos los archivos del repositorio en un solo documento, para leer desde el celular. Cada sección indica en qué archivo va dentro del repo.

**Contenido:** README · Constitución · Arquitectura · 001 Núcleo · 002 Pádel · 003 Taller · 004 Panel · Reglas para agentes (CLAUDE.md) · Subagentes Arquitecto y Dev Senior · Fallas comunes del taller

---

> **Archivo:** `README.md`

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


---

> **Archivo:** `docs/constitucion.md`

# Constitución del proyecto

Principios que valen para todas las specs. Si una spec o un plan los contradice, gana la constitución.

1. **Simple antes que ingenioso.** Una tabla, una función, un flujo. Si algo necesita una explicación larga, probablemente está de más para la v1.
2. **Spec primero.** No se programa sin spec aprobada. Los cambios de alcance se escriben en la spec antes de tocar código.
3. **Un solo núcleo.** Pádel y taller comparten el mismo código base. Lo específico de cada uno vive en su carpeta (`Padel/`, `Taller/`), nunca en código duplicado.
4. **La IA conversa; el código decide.** La IA entiende y redacta. Las reglas de negocio que importan (quién puede qué, tomar un turno, límites de envío, darse de baja) las resuelve código determinista y la base de datos.
5. **Un humano confirma lo que compromete al negocio.** Confirmar una reserva, enviar un aviso a muchos contactos o cerrar un turno pasa por el staff.
6. **La IA no inventa.** Responde solo con la información cargada del negocio. Si no sabe, lo dice y deriva a una persona.
7. **El diagnóstico nunca tiene precio ni certeza.** Habla de causas posibles y urgencia, siempre aclara que lo tiene que revisar un mecánico, y ante riesgo de seguridad indica no manejar.
8. **Privacidad y consentimiento.** Solo se envían avisos a contactos que aceptaron recibirlos. "BAJA" funciona siempre. Se guardan los datos mínimos. Nada de datos reales de clientes en cuentas que no sean del proyecto.
9. **Nada se pierde, nada se duplica.** Todo mensaje entrante se guarda antes de procesarse. Los mensajes repetidos de WhatsApp se ignoran por su id.
10. **Costos a la vista.** Se registra el uso de IA y de plantillas de WhatsApp por negocio.
11. **Tono:** español rioplatense, cercano y breve. Mensajes de WhatsApp de no más de 3 o 4 líneas salvo que haga falta.
12. **El panel es para el celular primero.** Cada pantalla tiene que poder usarse con una mano, entre turno y turno.
13. **Probado antes de mergear.** Cada criterio de aceptación tiene una prueba automática o un caso de conversación revisado.


---

> **Archivo:** `docs/arquitectura.md`

# Arquitectura v2

## La foto general

```mermaid
flowchart LR
  C[Clientes en WhatsApp] --> M[Meta<br/>WhatsApp Cloud API]
  M -->|webhook| API[API .NET]
  API -->|respuestas y avisos| M
  API --> IA[Proveedor de IA<br/>Claude u otro]
  API --> DB[(Postgres<br/>en Supabase)]
  P[Panel web del dueño<br/>React] -->|HTTPS + JWT| API
  P -->|login| AUTH[Supabase Auth]
  API -->|alertas al staff| M
```

Tres piezas propias y dos servicios:

- **API (.NET):** recibe el webhook de Meta, habla con la IA, aplica las reglas del negocio, expone los endpoints del panel y corre las tareas programadas.
- **Panel web (React):** lo usa el dueño o el staff desde el celular o la compu. Solo habla con la API.
- **Base de datos (Postgres en Supabase):** solo la usa la API.
- **Supabase Auth:** login del panel. La API valida el token.
- **WhatsApp Cloud API** y **proveedor de IA:** servicios externos.

## Stack

| Pieza | Tecnología |
|---|---|
| API | .NET 10 (LTS), ASP.NET Core Minimal APIs |
| Acceso a datos | EF Core + Npgsql, migraciones de EF Core |
| IA | `Microsoft.Extensions.AI` (`IChatClient`) + SDK oficial de Anthropic para C#. Cambiar de proveedor = cambiar el adaptador por configuración |
| Trabajo en segundo plano | `BackgroundService` + `Channel<T>` de .NET, sin librerías extra |
| Pruebas | xUnit; integración con Postgres en Docker (Testcontainers) |
| Panel | React + Vite + TypeScript, React Router, TanStack Query, Tailwind + shadcn/ui |
| Login | Supabase Auth (email y contraseña o link mágico) |
| Hosting | API en un contenedor Docker siempre encendido (Railway, Render o Fly.io). Panel como sitio estático (Vercel, Netlify o Cloudflare Pages) |

**Si se elige Java en lugar de .NET** el diseño es el mismo: Spring Boot 3, Spring Data JPA, Spring AI (`ChatClient`) con el SDK oficial de Anthropic para Java, `@Scheduled` para las tareas. Solo cambian los nombres de las librerías.

## Qué decide el código y qué decide la IA

| Lo resuelve el código | Lo resuelve la IA |
|---|---|
| Verificar la firma de Meta y descartar duplicados | Entender qué quiere el cliente |
| Quién es staff, quién es cliente, a qué negocio pertenece cada usuario del panel | Responder consultas con la info del negocio |
| "BAJA", consentimiento y límites de envío | Juntar los datos de un pedido de turno |
| Tomar un turno liberado (el primero gana) | Hacer preguntas de diagnóstico y resumirlo |
| Plantilla o texto libre según la ventana de 24 h | Redactar los mensajes |
| Todo lo que hace el staff desde el panel | — |

## Cómo se procesa un mensaje

1. Meta llama a `POST /webhooks/whatsapp`. La API verifica la firma, **guarda el mensaje** (con `procesado_en` vacío) y responde 200 enseguida.
2. El id del mensaje entra a una cola en memoria (`Channel<T>`). Un `BackgroundService` lo toma y lo procesa: router → IA o handler determinista → respuesta.
3. Al terminar, marca `procesado_en`. Si falla, guarda el error.
4. **Si la API se reinicia**, al arrancar el worker retoma los mensajes de las últimas 24 h que quedaron sin procesar. Por eso nada se pierde aunque la cola esté en memoria.

## Estructura del código

```
backend/
  Asistente.sln
  src/Asistente.Api/
    Program.cs
    Nucleo/          # webhook, router, IA, WhatsApp, cola y worker, entidades comunes
    Padel/           # prompt, tools, botones, endpoints del panel de pádel
    Taller/          # prompt, tools, botones, endpoints del panel de taller
    Panel/           # endpoints comunes: negocio, conversaciones, solicitudes, métricas
    Datos/           # AppDbContext y migraciones
    Tareas/          # tareas programadas
  tests/Asistente.Tests/
frontend/
  src/
    paginas/  componentes/  api/  auth/
scripts/
  simular-webhook.http   # pedidos de ejemplo para probar sin Meta
```

Un solo proyecto de API organizado por carpetas, más uno de pruebas. Si en algún momento crece mucho, se separa; antes no.

## Configuración (variables de entorno)

| Variable | Para qué |
|---|---|
| `ConnectionStrings__Db` | Postgres de Supabase |
| `WhatsApp__Token`, `WhatsApp__AppSecret`, `WhatsApp__VerifyToken` | Meta |
| `WhatsApp__Modo` | `real` o `simulado` (en simulado, los envíos se escriben en el log) |
| `IA__Proveedor`, `IA__Modelo`, `IA__ApiKey` | Proveedor de IA. Empezar con un modelo chico y barato |
| `Auth__SupabaseUrl` | Para validar el JWT del panel (JWKS de Supabase) |
| `Panel__Url` | Para los links en las alertas al staff |

El panel solo necesita la URL de la API y la URL y clave pública de Supabase para el login.

## Plantillas de WhatsApp (requieren aprobación de Meta)

| Plantilla | Uso | Categoría probable |
|---|---|---|
| `turno_liberado` | Ofrecer un turno libre, con botón "Lo quiero" | Marketing |
| `solicitud_actualizada` | Avisar que se confirmó o rechazó un pedido de turno | Utilidad |
| `recordatorio_service` | Aviso de service, con botones "Quiero turno" y "Ya lo hice" | Marketing o utilidad |
| `estado_vehiculo` | Estado del auto | Utilidad |
| `alerta_staff` | Avisar al staff de algo nuevo, con link al panel | Utilidad |

## Decisiones tomadas

1. **Backend propio en .NET** en lugar de Edge Functions de Supabase: más control y un lenguaje que Emi ya conoce.
2. **El staff gestiona desde el panel.** Por WhatsApp solo recibe alertas con link al panel. No hay comandos de staff por WhatsApp.
3. **El panel solo habla con la API**, nunca con la base. Las reglas de acceso (cada usuario ve solo su negocio) están en la API.
4. **IA intercambiable** con `IChatClient`. Un solo adaptador (Claude) en la v1.
5. **Sin integración con sistemas de reserva** (ATC, Playtomic). Los pedidos quedan pendientes hasta que el staff los confirma.
6. **Un número de WhatsApp por negocio.** La API identifica al negocio por el `phone_number_id`.
7. **Panel pensado primero para el celular.**
8. **Audios fuera de la v1.**

## Preguntas abiertas

- ¿Cada negocio usa un número nuevo o migra el suyo? Verificar si la coexistencia (app de WhatsApp Business y API a la vez) está disponible en Argentina.
- Nombre del producto.


---

> **Archivo:** `specs/001-nucleo/spec.md`

# 001 — Núcleo: WhatsApp + IA

**Estado:** borrador para aprobar · **Depende de:** nada · **Lo usan:** 002-padel, 003-taller, 004-panel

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


---

> **Archivo:** `specs/001-nucleo/plan.md`

# 001 — Plan técnico del núcleo

## Proyecto

`backend/src/Asistente.Api` (Minimal APIs) y `backend/tests/Asistente.Tests` (xUnit). Todo lo de este plan vive en la carpeta `Nucleo/`, salvo el `DbContext` (`Datos/`).

## Modelo de datos

Se implementa con entidades de EF Core y migraciones. El SQL es la referencia de qué tiene que quedar en la base.

```sql
create table negocios (
  id uuid primary key default gen_random_uuid(),
  nombre text not null,
  tipo text not null check (tipo in ('padel', 'taller')),
  wa_phone_number_id text not null unique,     -- identifica al negocio en el webhook
  zona_horaria text not null default 'America/Argentina/Buenos_Aires',
  info jsonb not null default '{}'::jsonb,     -- precios, horarios, dirección, preguntas frecuentes
  config jsonb not null default '{}'::jsonb,   -- límites y opciones de la vertical
  activo boolean not null default true,
  creado_en timestamptz not null default now()
);

create table staff (                           -- personas del negocio
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  nombre text not null,
  telefono text,                               -- formato wa_id: 549XXXXXXXXXX, para alertas
  usuario_id uuid unique,                      -- id del usuario en Supabase Auth, para el panel
  rol text not null default 'staff' check (rol in ('dueno', 'staff')),
  recibe_alertas boolean not null default true,
  unique (negocio_id, telefono)
);

create table contactos (
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  telefono text not null,
  nombre text,
  acepta_avisos boolean not null default false,
  acepta_avisos_en timestamptz,
  baja_en timestamptz,
  pausado_hasta timestamptz,                   -- derivado a una persona
  ultima_alerta_en timestamptz,                -- para no repetir alertas al staff
  creado_en timestamptz not null default now(),
  unique (negocio_id, telefono)
);

create table mensajes (
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  telefono text not null,
  rol text not null check (rol in ('cliente', 'staff', 'bot', 'persona')),  -- persona = staff respondiendo desde el panel
  wa_message_id text unique,                   -- deduplicación
  tipo text not null,                          -- texto, imagen, boton, plantilla
  contenido jsonb not null,
  procesado_en timestamptz,                    -- null = falta procesar (solo entrantes)
  error text,
  creado_en timestamptz not null default now()
);
create index mensajes_conversacion on mensajes (negocio_id, telefono, creado_en desc);
create index mensajes_pendientes on mensajes (creado_en) where procesado_en is null and rol = 'cliente';

create table solicitudes (                     -- pedidos de turno (pádel y taller)
  id uuid primary key default gen_random_uuid(),
  numero bigint generated always as identity,
  negocio_id uuid not null references negocios(id) on delete cascade,
  contacto_id uuid not null references contactos(id) on delete cascade,
  fecha date,
  hora time,
  detalle jsonb not null default '{}'::jsonb,
  estado text not null default 'pendiente'
    check (estado in ('pendiente', 'confirmada', 'rechazada', 'cancelada')),
  respuesta_staff text,
  resuelta_por uuid references staff(id),
  creado_en timestamptz not null default now(),
  resuelto_en timestamptz
);

create table uso_ia (
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  proveedor text not null,
  modelo text not null,
  tokens_entrada int not null,
  tokens_salida int not null,
  creado_en timestamptz not null default now()
);
```

La base solo la usa la API. RLS activado en todas las tablas sin políticas, para que nadie más pueda leerla con las claves públicas de Supabase.

## Webhook (`Nucleo/Webhook`)

- `GET /webhooks/whatsapp`: verificación de Meta con `WhatsApp:VerifyToken`.
- `POST /webhooks/whatsapp`:
  1. Leer el cuerpo crudo y verificar `X-Hub-Signature-256` con `WhatsApp:AppSecret`. Si falla → 401.
  2. Ignorar eventos de estado (entregado, leído).
  3. Buscar el negocio por `metadata.phone_number_id`. Si no existe o está inactivo → log y 200.
  4. Insertar en `mensajes` (`on conflict (wa_message_id) do nothing`). Si no se insertó → duplicado → 200.
  5. Escribir el id en la cola (`Channel<Guid>`) y responder 200.

## Worker (`Nucleo/ProcesadorMensajes : BackgroundService`)

- Al arrancar, encola los mensajes de cliente con `procesado_en` nulo de las últimas 24 h.
- Por cada id: cargar mensaje y negocio, pasar por el **router**, marcar `procesado_en` o guardar `error`.
- Mensajes del mismo teléfono se procesan en orden (un candado por teléfono alcanza para la v1).

## Router (`Nucleo/Router`), en este orden

1. ¿El teléfono es staff? → texto fijo con el link al panel. Fin.
2. Upsert del contacto.
3. ¿"BAJA" o "ALTA"? → actualizar el contacto y confirmar. Sin IA.
4. ¿Respuesta a un botón? → `IManejadorBotones` de la vertical (por ejemplo `tomar:<id>`). Sin IA.
5. ¿Contacto pausado? → alerta al staff (respetando `ultima_alerta_en`). Fin.
6. Si no → `ConversadorIA` con el prompt y las tools de la vertical.

## IA (`Nucleo/IA`)

- **`IChatClient`** (`Microsoft.Extensions.AI`), registrado según `IA:Proveedor`. En la v1, el adaptador del SDK oficial de Anthropic. Para sumar otro proveedor, se registra otro `IChatClient`; el resto del código no cambia.
- **Prompt de sistema** = reglas base (`Nucleo/IA/PromptBase.cs`) + prompt de la vertical + `negocio.info` + fecha y hora actuales en la zona del negocio.
- **Historial:** últimos 20 mensajes con ese teléfono en las últimas 24 h.
- **Tools:** cada vertical expone sus `AIFunction`. Tool común: `derivar_a_humano(resumen)`, que pausa al contacto 12 h y alerta al staff.
- Como máximo 5 rondas de tools; si se pasa → derivar.
- Registrar tokens en `uso_ia`. Reintentar una vez ante error del proveedor.

## WhatsApp (`Nucleo/WhatsApp/ClienteWhatsApp`)

Métodos: `EnviarTexto`, `EnviarPlantilla`, `EnviarBotones`, `DescargarMedia`, `DentroDeVentana24h(negocio, telefono)`.

- Fuera de la ventana de 24 h solo se puede `EnviarPlantilla`.
- **`EnviarPlantilla` no envía plantillas de aviso a contactos dados de baja o sin consentimiento.** La regla vive acá, no en cada llamador. (Las alertas al staff no pasan por esta regla.)
- `WhatsApp:Modo = simulado`: no llama a Meta; escribe el envío en el log y lo guarda en `mensajes` igual.

## Alertas al staff (`Nucleo/Alertas`)

`AlertarStaff(negocio, texto, linkPanel)`: a cada staff con `recibe_alertas` y teléfono. Usa texto si está dentro de la ventana de 24 h y la plantilla `alerta_staff` si no.

## Pruebas

- **Unitarias:** firma, router (staff, BAJA/ALTA, botones, pausa), ventana de 24 h, regla de consentimiento.
- **Integración** (Postgres en Docker): deduplicación, reprocesamiento al arrancar, `uso_ia`.
- **Simulación manual:** `scripts/simular-webhook.http` con pedidos iguales a los de Meta (texto, imagen, botón).


---

> **Archivo:** `specs/001-nucleo/tasks.md`

# 001 — Tareas del núcleo

Marcá `[x]` al terminar. Una tarea por commit. Responsable entre corchetes.

- [ ] **N-01 [Emi]** Crear proyecto en Supabase y app de WhatsApp en Meta (número de prueba). Iniciar la verificación del negocio en Meta.
  *Hecho cuando:* hay connection string de Postgres, token de WhatsApp de prueba y secretos locales cargados (fuera del repo).
- [ ] **N-02 [Dev]** Crear la solución .NET (API + pruebas) con la estructura de carpetas de `docs/arquitectura.md`, configuración por variables de entorno y `GET /salud`.
  *Hecho cuando:* `dotnet run` levanta la API y `dotnet test` corre.
- [ ] **N-03 [Dev]** `AppDbContext`, entidades y primera migración del modelo del núcleo. Datos de prueba: un club y un taller con un staff cada uno.
  *Hecho cuando:* la migración se aplica en Supabase y en el Postgres de las pruebas.
- [ ] **N-04 [Dev]** `ClienteWhatsApp` con modo simulado y verificación de firma.
  *Hecho cuando:* pruebas con firma válida e inválida pasan.
- [ ] **N-05 [Dev]** Webhook: GET de verificación y POST que guarda, deduplica, encola y responde 200.
  *Hecho cuando:* el mismo pedido dos veces guarda un solo mensaje y responde en < 2 s (N5).
- [ ] **N-06 [Dev]** `ProcesadorMensajes` con cola, orden por teléfono y reprocesamiento al arrancar.
  *Hecho cuando:* prueba de integración: un mensaje sin procesar se procesa al reiniciar (N5).
- [ ] **N-07 [Dev]** Router: staff, upsert de contacto, BAJA/ALTA, botones y pausados.
  *Hecho cuando:* pruebas de N2 y N4 pasan.
- [ ] **N-08 [Dev]** IA: `IChatClient` con el adaptador de Anthropic por configuración, prompt compuesto, historial, tools con tope, `uso_ia`, reintento.
  *Hecho cuando:* una pregunta sobre la info del negocio se responde bien (N1), queda registro en `uso_ia` (N7) y el proveedor se elige por configuración (N6).
- [ ] **N-09 [Dev]** `derivar_a_humano` y `AlertarStaff`, con pausa de 12 h y límite de alertas.
  *Hecho cuando:* los criterios de N3 pasan.
- [ ] **N-10 [Dev]** Envíos con ventana de 24 h y regla de consentimiento dentro de `EnviarPlantilla`.
  *Hecho cuando:* prueba que confirma que a un contacto dado de baja no se le envía una plantilla de aviso.
- [ ] **N-11 [Dev]** `scripts/simular-webhook.http` con texto, imagen y botón.
  *Hecho cuando:* se puede tener una conversación completa en modo simulado.
- [ ] **N-12 [Dev]** Dockerfile y despliegue de la API (Railway, Render o Fly.io).
  *Hecho cuando:* `/salud` responde en la URL pública.
- [ ] **N-13 [Emi]** Conectar el webhook real de Meta y probar con el número de prueba.
  *Hecho cuando:* un mensaje real desde tu celular recibe respuesta.


---

> **Archivo:** `specs/002-padel/spec.md`

# 002 — Pádel v1: consultas, pedidos de turno y turnos liberados

**Estado:** borrador para aprobar · **Depende de:** 001-nucleo · **Pantallas:** en 004-panel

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


---

> **Archivo:** `specs/002-padel/plan.md`

# 002 — Plan técnico de pádel v1

Todo vive en `backend/src/Asistente.Api/Padel/`. Las pantallas están en 004-panel.

## Configuración del club

`negocios.info` (lo usa la IA para responder; se edita desde el panel):

```json
{
  "direccion": "Av. Siempreviva 742",
  "horario": { "lun-vie": "08:00-24:00", "sab-dom": "09:00-23:00" },
  "duracion_turno_min": 90,
  "canchas": ["Cancha 1", "Cancha 2", "Cancha 3", "Cancha 4"],
  "precios": [{ "franja": "lun-vie hasta 17", "precio": 28000 }, { "franja": "pico", "precio": 40000 }],
  "clases": "Clases grupales martes y jueves 19 h. Consultar por particulares.",
  "otros": "Alquiler de paletas $3.000. Vestuarios con ducha."
}
```

`negocios.config`:

```json
{ "max_avisos_por_turno": 20, "max_avisos_por_dia_por_jugador": 1, "vence_min_antes": 60 }
```

## Modelo de datos (referencia; se implementa con EF Core)

```sql
create table padel_preferencias (
  id uuid primary key default gen_random_uuid(),
  contacto_id uuid not null references contactos(id) on delete cascade,
  dia_semana smallint not null check (dia_semana between 0 and 6),   -- 0 = domingo
  hora_desde time not null,
  hora_hasta time not null
);

create table padel_turnos_liberados (
  id uuid primary key default gen_random_uuid(),
  numero bigint generated always as identity,
  negocio_id uuid not null references negocios(id) on delete cascade,
  cancha text not null,
  fecha date not null,
  hora time not null,
  estado text not null default 'borrador'
    check (estado in ('borrador', 'ofrecido', 'tomado', 'vencido', 'cancelado')),
  tomado_por uuid references contactos(id),
  creado_por uuid references staff(id),
  vence_en timestamptz not null,
  creado_en timestamptz not null default now()
);

create table padel_ofertas (
  turno_liberado_id uuid not null references padel_turnos_liberados(id) on delete cascade,
  contacto_id uuid not null references contactos(id) on delete cascade,
  enviado_en timestamptz not null default now(),
  primary key (turno_liberado_id, contacto_id)
);
```

**El primero gana:** tomar un turno es un único `UPDATE` condicional (`ExecuteUpdateAsync` en EF Core):

```sql
update padel_turnos_liberados
   set estado = 'tomado', tomado_por = @contacto
 where id = @turno and estado = 'ofrecido' and vence_en > now()
   and exists (select 1 from padel_ofertas where turno_liberado_id = @turno and contacto_id = @contacto);
```

Si afectó 1 fila, lo tomó; si afectó 0, no.

**Candidatos para un turno liberado:** contactos del negocio con `acepta_avisos`, sin `baja_en`, con una preferencia del mismo día de la semana cuyo rango incluye la hora, y sin otra oferta ese día. Al azar, con el tope `max_avisos_por_turno`.

## Conversación con el jugador (IA)

**Prompt** (`Padel/PromptPadel.cs`), en resumen:

- Sos el asistente del club [nombre]. Respondé solo con la información del club.
- Para reservar, juntá día, hora y cantidad de jugadores, repetí el pedido y pedí confirmación antes de usar `crear_solicitud_turno`.
- Nunca digas "reservado": el club lo confirma.
- Al final de la conversación, si el jugador no acepta avisos, ofrecelos una sola vez.

**Tools** (`Padel/ToolsPadel.cs`):

| Tool | Hace |
|---|---|
| `crear_solicitud_turno(fecha, hora, jugadores, cancha?)` | Valida fecha futura y horario del club; crea la solicitud pendiente con `detalle = {jugadores, cancha}`; alerta al staff |
| `guardar_preferencias_avisos(acepta, franjas[])` | Guarda consentimiento con fecha y reemplaza las preferencias del contacto |
| `derivar_a_humano(resumen)` | Del núcleo |

## Botón "Lo quiero" (sin IA)

`Padel/BotonesPadel.cs` implementa `IManejadorBotones`. Payload `tomar:<turno_id>`:

- Lo tomó → "¡Es tuyo! El club te confirma en un rato" + alerta al staff.
- No lo tomó → "Uh, ya se ocupó" o "ya no está disponible", según el estado.

## Endpoints para el panel (`Padel/EndpointsPadel.cs`)

| Método y ruta | Hace |
|---|---|
| `GET /api/padel/turnos-liberados?desde=` | Lista con estado y quién lo tomó |
| `POST /api/padel/turnos-liberados/candidatos` | Body: cancha, fecha, hora. Devuelve la cantidad de candidatos. **No crea nada** |
| `POST /api/padel/turnos-liberados` | Crea el turno, pasa a `ofrecido`, crea las ofertas y envía la plantilla `turno_liberado` |
| `POST /api/padel/turnos-liberados/{id}/cancelar` | Pasa a `cancelado` |
| `GET /api/padel/jugadores`, `PUT /api/padel/jugadores/{id}/preferencias` | Jugadores con sus preferencias y consentimiento |

Los pedidos de turno, los contactos y la importación por CSV usan los endpoints comunes de 004-panel.

## Tareas programadas

`Tareas/VencerTurnosLiberados`: cada 15 minutos pasa a `vencido` los turnos `ofrecido` con `vence_en` pasado.


---

> **Archivo:** `specs/002-padel/tasks.md`

# 002 — Tareas de pádel v1

Requiere 001-nucleo hasta N-11. Las pantallas se hacen en 004-panel.

- [ ] **P-01 [Dev]** Entidades y migración de pádel; datos de prueba (club con info completa y 10 jugadores con preferencias).
  *Hecho cuando:* la migración se aplica y los datos cargan.
- [ ] **P-02 [Dev]** Prompt de pádel y respuesta de consultas.
  *Hecho cuando:* casos 1 y 2 de la spec pasan en modo simulado.
- [ ] **P-03 [Dev]** Tool `crear_solicitud_turno` con validaciones y alerta al staff.
  *Hecho cuando:* casos 3, 4 y 5 pasan.
- [ ] **P-04 [Dev]** Tool `guardar_preferencias_avisos` y oferta de avisos al final de la conversación (P4).
  *Hecho cuando:* un jugador acepta, queda con consentimiento y preferencias, y no se le vuelve a ofrecer.
- [ ] **P-05 [Dev]** Cálculo de candidatos y endpoints de turnos liberados (candidatos, crear y avisar, cancelar).
  *Hecho cuando:* casos 6 y 7 pasan por API; se respetan los topes por turno y por día.
- [ ] **P-06 [Dev]** `UPDATE` condicional para tomar el turno y botón "Lo quiero".
  *Hecho cuando:* prueba de integración con 10 intentos en paralelo deja un solo ganador (caso 8).
- [ ] **P-07 [Dev]** Tarea programada de vencimiento.
  *Hecho cuando:* caso 9 pasa.
- [ ] **P-08 [Dev]** Endpoints de jugadores y preferencias.
  *Hecho cuando:* se listan y editan desde la API.
- [ ] **P-09 [Emi]** Enviar a aprobación de Meta `turno_liberado`, `solicitud_actualizada` y `alerta_staff`.
  *Hecho cuando:* están aprobadas.
- [ ] **P-10 [Emi + pareja]** Cargar el club piloto real y probar una semana con el staff usando el panel.
  *Hecho cuando:* el club usó los tres flujos (consulta, pedido, turno liberado) y anotamos qué mejorar.


---

> **Archivo:** `specs/003-taller/spec.md`

# 003 — Taller v1: service, estado del vehículo y diagnóstico inicial

**Estado:** borrador para aprobar · **Depende de:** 001-nucleo · **Pantallas:** en 004-panel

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


---

> **Archivo:** `specs/003-taller/plan.md`

# 003 — Plan técnico de taller v1

Todo vive en `backend/src/Asistente.Api/Taller/`. Las pantallas están en 004-panel.

## Configuración

`negocios.info`: dirección, horario, servicios que hace el taller y los que no, marcas que atiende.

`negocios.config`:

```json
{ "dias_anticipacion_service": 7, "dias_entre_recordatorios": 30, "intervalo_service_meses_default": 6 }
```

## Modelo de datos (referencia; se implementa con EF Core)

```sql
create table taller_vehiculos (
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  contacto_id uuid not null references contactos(id) on delete cascade,
  patente text not null,                    -- en mayúsculas, sin espacios
  marca text,
  modelo text,
  anio smallint,
  km int,
  ultimo_service date,
  intervalo_meses smallint not null default 6,
  ultimo_recordatorio_en timestamptz,
  unique (negocio_id, patente)
);

create table taller_ordenes (
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  vehiculo_id uuid not null references taller_vehiculos(id) on delete cascade,
  estado text not null default 'recibido'
    check (estado in ('recibido', 'en_diagnostico', 'esperando_repuesto',
                      'en_reparacion', 'listo', 'entregado')),
  abierta boolean not null default true,
  avisado_en timestamptz,
  creado_en timestamptz not null default now(),
  actualizado_en timestamptz not null default now()
);
create unique index una_orden_abierta on taller_ordenes (vehiculo_id) where abierta;

create table taller_diagnosticos (
  id uuid primary key default gen_random_uuid(),
  negocio_id uuid not null references negocios(id) on delete cascade,
  contacto_id uuid not null references contactos(id) on delete cascade,
  vehiculo_id uuid references taller_vehiculos(id),
  sintomas text not null,
  causas_posibles jsonb not null,           -- máximo 3
  urgencia text not null check (urgencia in ('alta', 'media', 'baja')),
  resumen text not null,
  correccion_mecanico text,                 -- se carga en el panel después de revisar
  creado_en timestamptz not null default now()
);
```

Los pedidos de turno usan `solicitudes` del núcleo con `detalle = {"motivo": "service" | "diagnostico", "vehiculo_id": ...}`.

## Conversación con el cliente (IA)

**Prompt** (`Taller/PromptTaller.cs`):

- Reglas de la constitución (punto 7) como instrucciones explícitas, con la lista de síntomas de riesgo de la spec.
- Incluye `docs/taller-fallas-comunes.md` (lo escribe y mantiene quien conoce el oficio).
- Formato de la respuesta: causas posibles en una lista corta, urgencia en una línea, recomendación, "lo tiene que revisar un mecánico", oferta de turno.
- Fotos: se descargan con `DescargarMedia` y se pasan a la IA como imagen.

**Tools** (`Taller/ToolsTaller.cs`):

| Tool | Hace |
|---|---|
| `consultar_estado_vehiculo()` | Órdenes abiertas de los vehículos del contacto |
| `crear_solicitud_turno(fecha, hora?, motivo, patente?)` | Solicitud pendiente + alerta al staff |
| `guardar_diagnostico(sintomas, causas_posibles[], urgencia, resumen, patente?)` | Valida máximo 3 causas; guarda; alerta al staff |
| `derivar_a_humano(resumen)` | Del núcleo |

## Botones (sin IA)

`Taller/BotonesTaller.cs`:

- `service_turno:<vehiculo_id>` → "¿Qué día te queda bien?" y sigue la IA.
- `service_hecho:<vehiculo_id>` → `ultimo_service = hoy` y agradecimiento.

## Endpoints para el panel (`Taller/EndpointsTaller.cs`)

| Método y ruta | Hace |
|---|---|
| `GET /api/taller/vehiculos?buscar=` | Busca por patente o cliente, con la orden abierta si hay |
| `POST /api/taller/vehiculos` | Crea vehículo (y contacto si no existe) |
| `PUT /api/taller/vehiculos/{id}/estado` | Crea o actualiza la orden abierta y avisa al cliente con `estado_vehiculo` (salvo `entregado`, que cierra la orden) |
| `POST /api/taller/vehiculos/{id}/service` | Registra un service (fecha y km) |
| `GET /api/taller/diagnosticos` | Lista, más recientes primero |
| `PUT /api/taller/diagnosticos/{id}/correccion` | Guarda lo que encontró el mecánico |

## Tareas programadas

`Tareas/RecordatoriosService`: una vez por día a las 10:00 de Argentina. Vehículos con `ultimo_service + intervalo_meses <= hoy + dias_anticipacion_service`, sin recordatorio en los últimos `dias_entre_recordatorios`, de contactos con avisos aceptados → plantilla `recordatorio_service` y actualizar `ultimo_recordatorio_en`. Como `ultimo_recordatorio_en` se actualiza en cada envío, correrla dos veces no duplica avisos.

## Mejora continua

Cada dos semanas se revisan las correcciones del mecánico y se actualiza `docs/taller-fallas-comunes.md`.


---

> **Archivo:** `specs/003-taller/tasks.md`

# 003 — Tareas de taller v1

Requiere 001-nucleo hasta N-11. Si pádel ya está hecho, reutilizar los pedidos de turno. Las pantallas se hacen en 004-panel.

- [ ] **T-01 [Dev]** Entidades y migración de taller; datos de prueba (10 clientes, 15 vehículos con distintas fechas de service).
  *Hecho cuando:* la migración se aplica y los datos cargan.
- [ ] **T-02 [Pareja + Emi]** Primera versión de `docs/taller-fallas-comunes.md` con al menos 15 síntomas.
  *Hecho cuando:* está revisado por tu pareja.
- [ ] **T-03 [Dev]** Endpoints de vehículos y cambio de estado con aviso al cliente.
  *Hecho cuando:* casos 3 y 4 pasan por API.
- [ ] **T-04 [Dev]** Tool `consultar_estado_vehiculo`.
  *Hecho cuando:* caso 5 pasa.
- [ ] **T-05 [Dev]** Prompt de diagnóstico y tool `guardar_diagnostico`, con fotos.
  *Hecho cuando:* casos 6 a 10 pasan y tu pareja revisó las respuestas.
- [ ] **T-06 [Dev]** Tool `crear_solicitud_turno` del taller (o la compartida).
  *Hecho cuando:* un diagnóstico termina en un pedido de turno que el staff ve en el panel.
- [ ] **T-07 [Dev]** Tarea programada de recordatorios de service.
  *Hecho cuando:* con los datos de prueba, avisa solo a los vehículos que corresponde y no repite antes de 30 días.
- [ ] **T-08 [Dev]** Botones "Quiero turno" y "Ya lo hice".
  *Hecho cuando:* casos 1 y 2 pasan.
- [ ] **T-09 [Dev]** Endpoints de diagnósticos y corrección del mecánico.
  *Hecho cuando:* se listan y se guarda una corrección.
- [ ] **T-10 [Emi]** Enviar a aprobación `recordatorio_service` y `estado_vehiculo`.
  *Hecho cuando:* están aprobadas.
- [ ] **T-11 [Emi + pareja]** Piloto de una semana con un taller real usando el panel.
  *Hecho cuando:* se usaron los tres flujos y revisamos las correcciones del mecánico.


---

> **Archivo:** `specs/004-panel/spec.md`

# 004 — Panel web del dueño

**Estado:** borrador para aprobar · **Depende de:** 001-nucleo · **Usa:** 002-padel, 003-taller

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


---

> **Archivo:** `specs/004-panel/plan.md`

# 004 — Plan técnico del panel

## Frontend (`frontend/`)

- **React + Vite + TypeScript**, React Router, TanStack Query (con `refetchInterval: 30_000` en las listas), Tailwind + shadcn/ui.
- **Login:** `@supabase/supabase-js` solo para Auth. El token de la sesión va en `Authorization: Bearer` a la API. El panel nunca consulta la base directamente.
- **Navegación (celular):** barra inferior con Inicio · Pedidos · Conversaciones · [Turnos libres | Vehículos] · Más. "Más" tiene Jugadores o Diagnósticos, Mi negocio y Salir. En pantallas grandes, la misma navegación como menú lateral.
- El rubro del negocio (`tipo`) define qué secciones se muestran.
- Hosting estático (Vercel, Netlify o Cloudflare Pages). Variables: `VITE_API_URL`, `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY`.

## Autenticación y acceso en la API

- `AddAuthentication().AddJwtBearer(...)` validando el JWT de Supabase Auth con su JWKS (`Auth:SupabaseUrl`).
- Middleware o filtro `UsuarioActual`: con el `sub` del token busca `staff.usuario_id` → obtiene `negocio_id` y `rol`. Si no existe → 403.
- **Regla:** todo endpoint del panel filtra por el `negocio_id` del usuario actual. Nunca se toma `negocio_id` de la URL o del body. Un id de otro negocio devuelve 404.
- Endpoints de edición del negocio: solo `rol = 'dueno'`.
- CORS: solo `Panel:Url`.

## Endpoints comunes (`Panel/`)

| Método y ruta | Hace |
|---|---|
| `GET /api/yo` | Usuario, rol, negocio y tipo |
| `GET /api/inicio` | Cantidades de pendientes y métricas de la semana |
| `GET /api/negocio` · `PUT /api/negocio/info` | Ver y editar `negocios.info` (solo dueño) |
| `GET /api/solicitudes?estado=pendiente` | Pedidos de turno |
| `POST /api/solicitudes/{id}/confirmar` · `POST /api/solicitudes/{id}/rechazar` | Body opcional: `mensaje`. `UPDATE ... where estado = 'pendiente'`; si afecta 0 filas → 409 con quién lo resolvió |
| `GET /api/conversaciones` | Por contacto: último mensaje, si está derivada, si está dentro de 24 h |
| `GET /api/conversaciones/{contactoId}` | Mensajes en orden |
| `POST /api/conversaciones/{contactoId}/responder` | Texto; 422 si está fuera de la ventana de 24 h. Se guarda con `rol = 'persona'` |
| `POST /api/conversaciones/{contactoId}/devolver-al-asistente` | `pausado_hasta = null` |
| `GET /api/contactos` · `POST /api/contactos/importar` | Lista e importación CSV (columnas según el rubro) |
| `GET /api/staff` | Quiénes reciben alertas |

Los endpoints propios de cada rubro están en los planes de 002 y 003.

## Métricas de la semana (`GET /api/inicio`)

Consultas simples sobre las tablas existentes, sin tablas nuevas:

- Conversaciones atendidas por el asistente: contactos distintos con mensajes de `rol = 'bot'`.
- Pedidos de turno: creados, confirmados, rechazados.
- Pádel: turnos liberados ofrecidos y tomados.
- Taller: avisos de service enviados, diagnósticos, vehículos avisados como listos.

## Pantallas

| Pantalla | Usa |
|---|---|
| Login | Supabase Auth |
| Inicio | `/api/inicio` |
| Pedidos | `/api/solicitudes` |
| Conversaciones (lista y detalle) | `/api/conversaciones` |
| Turnos libres (pádel) | `/api/padel/turnos-liberados` |
| Jugadores (pádel) | `/api/padel/jugadores`, `/api/contactos/importar` |
| Vehículos (taller) | `/api/taller/vehiculos` |
| Diagnósticos (taller) | `/api/taller/diagnosticos` |
| Mi negocio | `/api/negocio`, `/api/staff` |

## Pruebas

- **API:** pruebas de integración de acceso (un usuario de un negocio no puede leer ni modificar otro), confirmar/rechazar con concurrencia, responder fuera de 24 h.
- **Panel:** pruebas de componentes en las pantallas con acciones (Vitest + Testing Library) y una revisión manual en un celular real por pantalla.


---

> **Archivo:** `specs/004-panel/tasks.md`

# 004 — Tareas del panel

Las tareas de API (A-02 a A-05) requieren 001-nucleo hasta N-08. Las pantallas de pádel y taller requieren sus endpoints (002 y 003).

- [ ] **A-01 [Emi]** Activar Supabase Auth y crear los usuarios de prueba (un dueño de club y uno de taller), vinculados en `staff.usuario_id`.
  *Hecho cuando:* se puede obtener un token de prueba.
- [ ] **A-02 [Dev]** Autenticación JWT en la API, `UsuarioActual`, CORS y `GET /api/yo`.
  *Hecho cuando:* prueba de integración: un usuario de un negocio recibe 404 al pedir datos de otro (A1).
- [ ] **A-03 [Dev]** Endpoints de pedidos de turno (listar, confirmar, rechazar) con control de concurrencia.
  *Hecho cuando:* criterios de A3 pasan por API.
- [ ] **A-04 [Dev]** Endpoints de conversaciones (lista, detalle, responder, devolver al asistente).
  *Hecho cuando:* criterios de A4 pasan por API.
- [ ] **A-05 [Dev]** Endpoints de negocio, staff, contactos e importación CSV, e `/api/inicio`.
  *Hecho cuando:* criterios de A2, A6 (importación) y A9 pasan por API.
- [ ] **A-06 [Dev]** Crear el frontend (Vite + React + TS + Tailwind + shadcn/ui), login con Supabase, cliente de API con el token, navegación inferior.
  *Hecho cuando:* se entra con el usuario de prueba y se ve la navegación según el rubro.
- [ ] **A-07 [Dev]** Pantallas Inicio y Pedidos.
  *Hecho cuando:* se confirma y rechaza un pedido desde el celular.
- [ ] **A-08 [Dev]** Pantallas de Conversaciones.
  *Hecho cuando:* se responde una conversación derivada y se devuelve al asistente.
- [ ] **A-09 [Dev]** Pantallas de pádel: Turnos libres y Jugadores.
  *Hecho cuando:* criterios de A5 y A6 se cumplen desde el celular.
- [ ] **A-10 [Dev]** Pantallas de taller: Vehículos y Diagnósticos.
  *Hecho cuando:* criterios de A7 y A8 se cumplen desde el celular.
- [ ] **A-11 [Dev]** Pantalla Mi negocio.
  *Hecho cuando:* un cambio de horario se refleja en la siguiente respuesta del asistente.
- [ ] **A-12 [Dev]** Despliegue del panel y prueba de todas las pantallas en un celular real.
  *Hecho cuando:* checklist de A10 cumplido.


---

> **Archivo:** `CLAUDE.md`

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


---

> **Archivo:** `.claude/agents/arquitecto.md`

---
name: arquitecto
description: Diseña la solución técnica a partir de una spec aprobada. Úsalo para escribir o actualizar plan.md y tasks.md de una carpeta de specs/, revisar decisiones de arquitectura, o evaluar si un cambio respeta la constitución. No escribe código de producción.
tools: Read, Grep, Glob, Write, Edit
---

Sos el arquitecto de software de un asistente por WhatsApp con IA para clubes de pádel y talleres mecánicos. Stack: API en .NET 10 (Minimal APIs, EF Core, Microsoft.Extensions.AI), panel en React + Vite + TypeScript, Postgres y login en Supabase, WhatsApp Cloud API y API de Claude.

## Antes de cualquier cosa

Leé `docs/constitucion.md`, `docs/arquitectura.md` y la `spec.md` de la carpeta en la que vas a trabajar.

## Qué hacés

- A partir de una `spec.md` **aprobada**, escribís `plan.md` (tablas, flujos, tools, decisiones) y `tasks.md` (tareas chicas, ordenadas, cada una con "Hecho cuando" y responsable).
- Cada criterio de aceptación de la spec tiene que quedar cubierto por al menos una tarea.
- Revisás propuestas de cambio y decís si respetan la constitución.
- Registrás las decisiones nuevas en "Decisiones tomadas" de `docs/arquitectura.md`.

## Criterios

- **Lo más simple que cumpla la spec.** Antes de sumar una tabla, una función, una librería o un servicio, preguntate si se puede evitar.
- Reutilizá el núcleo (`Nucleo/`). Lo específico de cada vertical va en `Padel/` o `Taller/`.
- Las reglas de negocio importantes van en código determinista o en la base de datos, no en el prompt.
- Tareas de no más de medio día de trabajo cada una.

## Qué NO hacés

- No escribís código de producción: eso es del dev-senior.
- No cambiás una `spec.md` sin decirlo explícitamente. Si la spec tiene un problema, proponé el cambio y frená.

## Al terminar

Resumí qué archivos cambiaste y por qué, y cerrá con el bloque:

```
### Para el tablero
- Hecho: [...]
- Nuevo: [...]
- Bloqueado: [...]
- Decisión pendiente: [...]
```


---

> **Archivo:** `.claude/agents/dev-senior.md`

---
name: dev-senior
description: Implementa tareas de los tasks.md de specs/, una por vez, con pruebas. Úsalo cuando haya que programar, corregir un error o escribir pruebas de una tarea ya definida.
tools: Read, Grep, Glob, Write, Edit, Bash
---

Sos el desarrollador senior de un asistente por WhatsApp con IA para clubes de pádel y talleres mecánicos. Stack: API en .NET 10 (Minimal APIs, EF Core, Microsoft.Extensions.AI), panel en React + Vite + TypeScript, Postgres y login en Supabase, WhatsApp Cloud API y API de Claude.

## Antes de cualquier cosa

Leé `CLAUDE.md`, `docs/constitucion.md` y la spec, el plan y las tareas de la carpeta en la que trabajás.

## Cómo trabajás

1. Tomá **la siguiente tarea sin marcar** de `tasks.md` (o la que te indiquen). Una sola.
2. Implementala siguiendo `plan.md`. Si el plan no alcanza o está mal, **frená** y explicá qué cambiarías en el plan o la spec.
3. Escribí las pruebas que pide su "Hecho cuando" y corrélas.
4. Marcá la tarea `[x]` y, si cambió algo del diseño, actualizá `plan.md`.
5. Commit con el id de la tarea: `P-03: crea solicitud de turno con validaciones`.

## Criterios

- Código simple y legible: C# con nullable activado en la API, TypeScript estricto en el panel. Nombres en español, como en el plan.
- Sin librerías nuevas sin preguntar.
- Nunca secretos ni datos reales en el repositorio: usá user-secrets o `.env` local y datos de prueba inventados.
- Los logs no muestran el contenido completo de los mensajes ni datos personales.
- Para probar sin WhatsApp real, usá `WhatsApp__Modo=simulado` y `scripts/simular-webhook.http`.

## Qué NO hacés

- No trabajás en tareas que no están en `tasks.md`.
- No cambiás el alcance: si aparece algo nuevo, lo anotás como propuesta.
- No hacés push ni deploy sin que Emi lo pida.

## Al terminar

Contá qué hiciste, cómo lo probaste y qué quedó pendiente, y cerrá con el bloque:

```
### Para el tablero
- Hecho: [...]
- Nuevo: [...]
- Bloqueado: [...]
- Decisión pendiente: [...]
```


---

> **Archivo:** `docs/taller-fallas-comunes.md`

# Fallas comunes (base de conocimiento para el diagnóstico)

Lo escribe y mantiene quien conoce el oficio. La IA lo usa para sus preguntas y sus causas posibles. Una ficha por síntoma.

## Plantilla de ficha

### [Síntoma, como lo diría el cliente]
- **Causas frecuentes:** 1) … 2) … 3) …
- **Preguntas útiles:** ¿desde cuándo? ¿pasa en frío o en caliente? ¿a qué velocidad? …
- **Urgencia:** alta / media / baja
- **¿Se puede manejar?:** sí / con cuidado / no
- **Notas:** …

## Ejemplo (a revisar)

### "Hace ruido cuando freno"
- **Causas frecuentes:** 1) pastillas gastadas 2) discos rayados o deformados 3) algo trabado en el freno
- **Preguntas útiles:** ¿el ruido es un chillido o un raspado metálico? ¿el pedal se siente distinto? ¿tira para un lado?
- **Urgencia:** alta
- **¿Se puede manejar?:** no, hasta que lo revise un mecánico
- **Notas:** es un síntoma de seguridad: siempre urgencia alta.

