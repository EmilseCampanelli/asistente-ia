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

Implementación (N-03): entidades en `Nucleo/Entidades.cs`, `AppDbContext` y migraciones en `Datos/` (`Datos/Migraciones`). Columnas en snake_case, las columnas `jsonb` son `string` en las entidades. La migración `ModeloNucleo` también activa RLS y siembra con `HasData` un club y un taller de prueba con un staff cada uno (datos inventados).

La base solo la usa la API. RLS activado en todas las tablas sin políticas, para que nadie más pueda leerla con las claves públicas de Supabase.

## Webhook (`Nucleo/Webhook`)

- `GET /webhooks/whatsapp`: verificación de Meta con `WhatsApp:VerifyToken`.
- `POST /webhooks/whatsapp`:
  1. Leer el cuerpo crudo y verificar `X-Hub-Signature-256` con `WhatsApp:AppSecret`. Si falla → 401.
  2. Ignorar eventos de estado (entregado, leído).
  3. Buscar el negocio por `metadata.phone_number_id`. Si no existe o está inactivo → log y 200.
  4. Insertar en `mensajes` (`on conflict (wa_message_id) do nothing`). Si no se insertó → duplicado → 200.
  5. Escribir el id en la cola (`Channel<Guid>`) y responder 200.

Implementación (N-05): `Nucleo/Webhook/WebhookWhatsApp.cs` (`MapWebhookWhatsApp`) y `Nucleo/ColaMensajes.cs` (singleton que envuelve el `Channel<Guid>`; el worker de N-06 lee de `Lector`). La inserción usa SQL `insert ... on conflict (wa_message_id) do nothing` y mira las filas afectadas. Tipos guardados: `texto`, `imagen`, `boton` (botón de respuesta o de plantilla) y `otro` (audio y demás, solo con el tipo original). El `DbContext` se registra leyendo la connection string desde `IConfiguration` del proveedor de servicios, para poder reemplazarla en las pruebas. El log no incluye contenido ni teléfonos.

## Worker (`Nucleo/ProcesadorMensajes : BackgroundService`)

- Al arrancar, encola los mensajes de cliente con `procesado_en` nulo de las últimas 24 h.
- Por cada id: cargar mensaje y negocio, pasar por el **router**, marcar `procesado_en` o guardar `error`.
- Mensajes del mismo teléfono se procesan en orden (un candado por teléfono alcanza para la v1).

Implementación (N-06): `Nucleo/ProcesadorMensajes.cs`. En vez de un candado, cada (negocio, teléfono) tiene una cadena de tareas: los mensajes del mismo teléfono van en orden y los de teléfonos distintos en paralelo. El worker salta los mensajes ya procesados (duplicados en la cola). Si el router falla, se guarda en `error` solo el tipo de la excepción (sin contenido ni datos personales), `procesado_en` queda nulo y no se frena a los mensajes siguientes; se reintenta al reiniciar (dentro de las 24 h). El router se abstrae como `IRouterMensajes` (`Nucleo/Router`); el router real es `RouterMensajes` (N-07).

## Router (`Nucleo/Router`), en este orden

1. ¿El teléfono es staff? → texto fijo con el link al panel. Fin.
2. Upsert del contacto.
3. ¿"BAJA" o "ALTA"? → actualizar el contacto y confirmar. Sin IA.
4. ¿Respuesta a un botón? → `IManejadorBotones` de la vertical (por ejemplo `tomar:<id>`). Sin IA.
5. ¿Contacto pausado? → alerta al staff (respetando `ultima_alerta_en`). Fin.
6. Si no → `ConversadorIA` con el prompt y las tools de la vertical.

Implementación (N-07): `Nucleo/Router/RouterMensajes.cs`, scoped. Los pasos 4 a 6 usan interfaces de `Router/Colaboradores.cs`: `IManejadorBotones` (uno por vertical, se elige por `negocio.Tipo`; si ninguno reconoce el botón, el mensaje sigue el flujo normal), `IAlertasStaff` e `IConversadorIA`. `IAlertasStaff` lo implementa `AlertasStaff` (N-09). El router respeta `ultima_alerta_en` (una alerta cada 30 min) en el paso 5. BAJA y ALTA solo valen si el texto completo (sin espacios ni mayúsculas) es esa palabra; ALTA marca `acepta_avisos` y `acepta_avisos_en`. El link del panel sale de `Panel:Url` (por defecto `http://localhost:5173`). El staff no se crea como contacto.

## IA (`Nucleo/IA`)

- **`IChatClient`** (`Microsoft.Extensions.AI`), registrado según `IA:Proveedor`. En la v1, el adaptador del SDK oficial de Anthropic. Para sumar otro proveedor, se registra otro `IChatClient`; el resto del código no cambia.
- **Prompt de sistema** = reglas base (`Nucleo/IA/PromptBase.cs`) + prompt de la vertical + `negocio.info` + fecha y hora actuales en la zona del negocio.
- **Historial:** últimos 20 mensajes con ese teléfono en las últimas 24 h.
- **Tools:** cada vertical expone sus `AIFunction`. Tool común: `derivar_a_humano(resumen)`, que pausa al contacto 12 h y alerta al staff.
- Como máximo 5 rondas de tools; si se pasa → derivar.
- Registrar tokens en `uso_ia`. Reintentar una vez ante error del proveedor.

Implementación (N-08): `Nucleo/IA/`. Paquetes: `Anthropic` 13.20.0 (SDK oficial, trae `AsIChatClient`) y `Microsoft.Extensions.AI` 10.5.1 (la misma versión de abstracciones que usa el SDK). `FabricaChatClient.Crear(OpcionesIA)` elige el adaptador por `IA:Proveedor` (hoy solo `anthropic`; otro proveedor = un caso más); `IA:Modelo`, `IA:ApiKey` y `IA:MaxTokensSalida` (600) también salen de la configuración. El `IChatClient` es un singleton creado de forma diferida y `ConversadorIA` lo pide recién al conversar: sin `IA:ApiKey` la app arranca y solo falla al conversar con `IAConfiguracionException` (el mensaje no lleva la clave). El bucle de tools es manual (no `FunctionInvokingChatClient`) para controlar el tope: una llamada inicial más 5 rondas de tools; si sigue pidiendo tools, o la respuesta viene vacía, se deriva. Cada vertical aporta su prompt y sus `AIFunction` con `IVerticalIA` (ninguna registrada todavía). Historial: últimos 20 mensajes de cliente, bot o persona de las últimas 24 h, incluido el actual; las imágenes se indican como texto, no se interpretan. `uso_ia` guarda una fila por cada llamada al proveedor (proveedor de la configuración, modelo de la respuesta o el configurado). Un reintento ante error del proveedor; si falla de nuevo, la excepción sube al worker (queda `error` y se reintenta al reiniciar). La derivación (por tope, respuesta vacía o la tool `derivar_a_humano`) la hace `DerivadorAHumano` (N-09, ver "Alertas al staff").

## WhatsApp (`Nucleo/WhatsApp/ClienteWhatsApp`)

Métodos: `EnviarTexto`, `EnviarPlantilla`, `EnviarBotones`, `DescargarMedia`, `DentroDeVentana24h(negocio, telefono)`.

- Fuera de la ventana de 24 h solo se puede `EnviarPlantilla`.
- **`EnviarPlantilla` no envía plantillas de aviso a contactos dados de baja o sin consentimiento.** La regla vive acá, no en cada llamador. (Las alertas al staff no pasan por esta regla.)
- `WhatsApp:Modo = simulado`: no llama a Meta; escribe el envío en el log y lo guarda en `mensajes` igual.

Implementación (N-04): `Nucleo/WhatsApp/ClienteWhatsApp.cs` (con `OpcionesWhatsApp`, bind de la sección `WhatsApp`) y `FirmaWhatsApp.cs` (`Verificar(cuerpo, encabezado, appSecret)`: HMAC-SHA256 con comparación en tiempo constante). El cliente usa `HttpClient` tipado (base `https://graph.facebook.com/`, versión en `WhatsApp:VersionApi`, por defecto `v21.0`) y `TimeProvider`. En simulado el id del mensaje es `sim.<guid>`; el log no incluye contenido ni teléfono. Las reglas de ventana y consentimiento se agregaron en N-10 (abajo).

Implementación (N-10): `EnviarTexto` y `EnviarBotones` lanzan `VentanaCerradaException` si el cliente no escribió en las últimas 24 h (el mensaje entrante tiene que estar guardado antes: el webhook ya lo hace). `EnviarPlantilla` devuelve `string?`: `null` y sin guardar nada si el teléfono no es de un contacto con `acepta_avisos = true` y `baja_en` nulo (un teléfono desconocido tampoco recibe), y lo registra en el log sin datos personales. Excepción: si el teléfono es de un `staff` del negocio, la regla no se aplica (así las alertas de N-09 siguen funcionando sin que el llamador tenga que pedirlo). No hay tabla ni función nueva para "plantillas enviadas por mes" (N7): se puede sacar de `mensajes` con `tipo = 'plantilla'` y `rol = 'bot'`, agrupando por negocio y mes; la consulta queda para la spec 004 (panel), no para N-10.

## Alertas al staff (`Nucleo/Alertas`)

`AlertarStaff(negocio, texto, linkPanel)`: a cada staff con `recibe_alertas` y teléfono. Usa texto si está dentro de la ventana de 24 h y la plantilla `alerta_staff` si no.

Implementación (N-09): `Nucleo/Alertas/AlertasStaff.cs` y `DerivadorAHumano.cs`, ambos scoped. `AlertasStaff` manda `"<texto> <link>"` como texto, o la plantilla `alerta_staff` con dos parámetros (`texto`, `link`; hay que crearla y aprobarla en Meta con ese cuerpo). Si falla el envío a una persona se loguea el tipo de error y se sigue con las demás. `DerivadorAHumano.Derivar(negocio, contacto, resumen)`: pausa 12 h, fija `ultima_alerta_en` (así el router no vuelve a alertar antes de 30 min), alerta al staff con el resumen y el link del panel (`Panel:Url`) y le escribe al cliente "Le avisé a [negocio], te van a responder por acá." `CrearTool` expone `derivar_a_humano(resumen)`: `ConversadorIA` la agrega a las tools de la vertical (si la vertical define otra con ese nombre, gana la común) y, si la IA la usa, corta el ciclo sin pedir otra respuesta. El tope de rondas y la respuesta vacía derivan por el mismo camino. El link apunta al panel (`Panel:Url`), no a la conversación puntual: la ruta de conversación se define en la spec 004.

## Pruebas

- **Unitarias:** firma, router (staff, BAJA/ALTA, botones, pausa), ventana de 24 h, regla de consentimiento.
- **Integración** (Postgres en Docker): deduplicación, reprocesamiento al arrancar, `uso_ia`.
- **Simulación manual:** `scripts/simular-webhook.http` con pedidos iguales a los de Meta (texto, imagen, botón).
