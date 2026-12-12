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

Implementado en `Taller/EntidadesTaller.cs` (`Vehiculo`, `Orden`, `Diagnostico`), con RLS activado y sin políticas. Datos de prueba inventados en `Taller/DatosPruebaTaller.cs`: 10 clientes (`54911000200NN`) y 15 vehículos (patentes `ABC123` a `ABC137`) sobre el "Taller de Prueba", con services vencidos, por vencer, al día y uno sin registrar.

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
| `consultar_estado_vehiculo()` | Órdenes abiertas de los vehículos del contacto (sin parámetros; ver abajo) |
| `crear_solicitud_turno(fecha, hora?, motivo, patente?)` | Solicitud pendiente + alerta al staff |
| `guardar_diagnostico(sintomas, causas_posibles[], urgencia, resumen, patente?)` | Valida máximo 3 causas; guarda; alerta al staff |
| `derivar_a_humano(resumen)` | Del núcleo |

Implementado en T-04: `Taller/ToolsTaller.cs` y `Taller/PromptTaller.cs` (`VerticalTaller`, tipo `taller`, registrada en `Program.cs` como la de pádel; el núcleo agrega `derivar_a_humano`).

- `consultar_estado_vehiculo` no tiene parámetros: el negocio y el contacto quedan atados a la tool al crearla, así la IA no puede pedir vehículos de otro cliente (la consulta filtra por `negocio_id` y `contacto_id`). Devuelve una línea por vehículo del cliente: "Marca Modelo (PATENTE): estado en palabras" (los mismos textos del aviso de T-03) o "no tiene una orden abierta en el taller". Sin vehículos: indica no inventar y ofrecer una persona. No devuelve km, fechas de service ni datos de otros.
- El prompt de taller cubre consultas, estado del vehículo y (T-05) diagnóstico: causas posibles, sin precio, máximo 4 preguntas, formato de respuesta, riesgo, fotos. T-06 le suma el pedido de turno.
- T-05, fichas: `docs/taller-fallas-comunes.md` se copia a la salida del build (`Taller/taller-fallas-comunes.md`, ítem `Content` en el csproj) y `PromptTaller.Completo()` lo agrega al prompt tal cual. Si falta, `VerticalTaller` deja un warning. El Dockerfile no lo ve (contexto `backend/`).
- T-05, `guardar_diagnostico(sintomas, causas_posibles[], urgencia, resumen, patente?)`: el contacto y el negocio quedan atados a la tool. Valida 1 a 3 causas, urgencia válida y textos; si los síntomas o el resumen mencionan un riesgo (frenos, dirección, humo, quemado, pérdida de líquidos, temperatura, luz roja) el código fuerza `alta` aunque la IA diga otra cosa. La patente solo se asocia si es de ese cliente. Alerta al staff sin datos personales, con link `/diagnosticos`. `ToolsTaller` ahora recibe `IAlertasStaff`, `IConfiguration` y `TimeProvider`.
- T-06, `crear_solicitud_turno(fecha, hora?, motivo, patente?)`: tool propia de taller en `ToolsTaller` (no se comparte con pádel: el horario del taller tiene otras claves, `lun-vie`, `sab`, `dom`, y no hay duración de turno; así no se toca la lógica de pádel). Valida motivo (`service` o `diagnostico`), fecha `aaaa-mm-dd` futura en la zona del negocio y horario de `info.horario` (día sin clave = cerrado; con hora, antes del cierre; sin hora alcanza con que abra ese día). La patente solo se asocia si es del cliente. Crea `solicitudes` pendiente con `detalle = {motivo, vehiculo_id}` y alerta al staff (sin datos personales, link `/solicitudes`). Responde a la IA con el texto fijo "Le paso tu pedido al taller, te confirmamos el turno en breve" y la orden de no decir reservado. El prompt pide día, hora y motivo, repetir y confirmar antes de usarla.
- T-05, fotos: `ConversadorIA` baja con `DescargarMedia` solo la imagen del mensaje que está respondiendo (jpeg, png, webp o gif, hasta 5 MB) y la pasa como `DataContent`. Las fotos anteriores quedan como "[El cliente envió una imagen]". Si la descarga falla (o en modo simulado), la IA solo ve ese aviso. Aplica a todos los rubros.

## Botones (sin IA)

`Taller/BotonesTaller.cs`:

- `service_turno:<vehiculo_id>` → "¿Qué día te queda bien?" y sigue la IA.
- `service_hecho:<vehiculo_id>` → `ultimo_service = hoy` y agradecimiento.

Implementado en T-08 (`Taller/BotonesTaller.cs`, `IManejadorBotones` con `TipoNegocio = "taller"`, registrado en `Program.cs` junto al de pádel):

- Los dos botones solo actúan si el vehículo es del contacto que toca y del negocio (consulta por `id`, `negocio_id` y `contacto_id`); si no, responden "No encontramos ese vehículo..." sin tocar nada ni revelar datos. Un payload con id mal formado no se reconoce (sigue el flujo normal).
- `service_turno`: texto fijo "¡Dale! Para el service de tu Fiat Cronos (ABC123), ¿qué día te queda bien?". No crea el pedido: el modelo y la patente quedan en el historial, y la IA (prompt de turno de T-06) junta día y hora y usa `crear_solicitud_turno` con esa patente (motivo `service`). No hay tool ni tabla nueva.
- `service_hecho`: UPDATE de `ultimo_service` a hoy (zona del negocio) con el mismo criterio que `POST .../service`, sin cambiar el km; es idempotente. Responde "¡Gracias! Anotamos tu service de hoy..." (no vuelve a avisar hasta que el próximo service entre en la ventana de anticipación).

## Endpoints para el panel (`Taller/EndpointsTaller.cs`)

| Método y ruta | Hace |
|---|---|
| `GET /api/taller/vehiculos?buscar=` | Busca por patente o cliente, con la orden abierta si hay |
| `POST /api/taller/vehiculos` | Crea vehículo (y contacto si no existe) |
| `PUT /api/taller/vehiculos/{id}/estado` | Crea o actualiza la orden abierta y avisa al cliente con `estado_vehiculo` (salvo `entregado`, que cierra la orden) |
| `POST /api/taller/vehiculos/{id}/service` | Registra un service (fecha y km) |
| `GET /api/taller/diagnosticos` | Lista, más recientes primero |
| `PUT /api/taller/diagnosticos/{id}/correccion` | Guarda lo que encontró el mecánico |

Implementado en `Taller/Vehiculos.cs` y `Taller/EndpointsTaller.cs` (usuario de un negocio que no es taller: 403; vehículo de otro negocio: 404). Detalles:

- `PUT .../estado` recibe `{ "estado": "..." }`. Es un UPDATE condicional sobre la orden abierta (solo si el estado cambia); si no hay orden abierta la crea, y `entregado` sin orden abierta responde 409. Repetir el mismo estado no vuelve a avisar. Cada cambio borra `avisado_en` y lo vuelve a marcar solo si el aviso salió.
- Aviso: dentro de 24 h, texto; fuera, plantilla `estado_vehiculo` con 2 parámetros (`"Fiat Cronos (ABC123)"` y el estado en palabras, por ejemplo "está listo para retirar"), solo si el cliente aceptó avisos. Si el aviso falla, el estado queda cambiado y la respuesta trae `avisado: false`.
- `POST /api/taller/vehiculos` recibe patente y teléfono (obligatorios), nombre, marca, modelo, anio, km, ultimoService e intervaloMeses (por defecto, el de `config`). El cliente nuevo se crea con `acepta_avisos = false`.
- `POST .../service` recibe `{ fecha?, km? }` (por defecto hoy, hora de Argentina; el km solo cambia si se manda).
- La importación de vehículos por CSV (spec 004 A7) se resolvió en A-10: `POST /api/taller/vehiculos/importar` (columnas y reglas en el plan de 004).

Diagnósticos (T-09, `Taller/Diagnosticos.cs`, mismo 403 y 404 entre negocios):

- `GET /api/taller/diagnosticos`: hasta 100 del negocio, más recientes primero. Cada fila trae `id`, `sintomas`, `causasPosibles` (lista), `urgencia`, `resumen`, `correccionMecanico`, `creadoEn`, `cliente` (`id`, `nombre`, `telefono`) y `vehiculo` (`id`, `patente`, `marca`, `modelo`, o `null`). No ordena por urgencia: el panel destaca las `alta` (A8).
- `PUT /api/taller/diagnosticos/{id}/correccion` recibe `{ "correccion": "..." }` (obligatoria, sin espacios de más, hasta 2000 caracteres; si no, 400). UPDATE condicional por id y negocio sobre `correccion_mecanico` (404 si no es del negocio); reemplaza la anterior. No toca lo que guardó la IA. No hay columna de fecha ni autor de la corrección (no se agregó migración). El log no incluye el texto.

## Tareas programadas

`Tareas/RecordatoriosService`: una vez por día a las 10:00 de Argentina. Vehículos con `ultimo_service + intervalo_meses <= hoy + dias_anticipacion_service`, sin recordatorio en los últimos `dias_entre_recordatorios`, de contactos con avisos aceptados → plantilla `recordatorio_service` y actualizar `ultimo_recordatorio_en`. Como `ultimo_recordatorio_en` se actualiza en cada envío, correrla dos veces no duplica avisos.

Implementado en T-07 (`Tareas/RecordatoriosService.cs`, `BackgroundService` con `PeriodicTimer` y `TimeProvider`, como `VencerTurnosLiberados`):

- Corre al arrancar y cada hora; en cada taller activo solo actúa entre las 10:00 y las 20:00 de su zona horaria (así una caída a las 10 no pierde el día y no avisa de noche). Se apaga con `Tareas__Recordatorios__Activa=false` (las pruebas con el host completo lo hacen desde `PostgresFixture`).
- Candidatos: vehículos con `ultimo_service` cargado (sin service registrado no se avisa), cuyo contacto tiene `acepta_avisos` y no tiene baja, y `ultimo_recordatorio_en` nulo o anterior a `dias_entre_recordatorios`. En memoria se filtra `ultimo_service + intervalo_meses <= hoy + dias_anticipacion_service` (el intervalo es el del vehículo; el `intervalo_service_meses_default` solo se usa al crear el vehículo). Valores por defecto si falta o es inválida la config: 7 y 30.
- `ultimo_recordatorio_en` se reserva con un UPDATE condicional antes de enviar (no hay tabla nueva); si el envío falla o no sale por falta de consentimiento, se libera y se reintenta en la próxima hora. Dos pasadas o dos instancias no duplican.
- Plantilla `recordatorio_service` con 1 parámetro (`"Fiat Cronos (ABC123)"`) y el payload `service_turno:<vehiculo_id>` en el primer botón. T-08 extendió `ClienteWhatsApp.EnviarPlantilla` (cambio al núcleo) con `payloadsBotones` (un payload por botón, en orden, `index` 0, 1...); `payloadBoton` sigue igual para pádel. La tarea ahora manda `service_turno:<id>` y `service_hecho:<id>`. La plantilla se carga con dos botones de respuesta rápida en ese orden (T-10).

## Mejora continua

Cada dos semanas se revisan las correcciones del mecánico y se actualiza `docs/taller-fallas-comunes.md`.
