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

**Implementación (P-01):** entidades en `Padel/EntidadesPadel.cs` y migración `Padel`. Las tres tablas tienen RLS activado sin políticas, como las del núcleo. Los datos de prueba (info y config del "Club de Prueba", 10 jugadores con consentimiento y sus preferencias) viajan como `HasData` desde `Padel/DatosPruebaPadel.cs`.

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

**Implementación (P-02):** `Padel/PromptPadel.cs` trae el prompt y `VerticalPadel` (`IVerticalIA`, registrada en `Program.cs`). Por ahora el prompt solo cubre consultas y manda a derivar los pedidos de turno; las reglas de reserva y de avisos se agregan en P-03 y P-04, junto con sus tools, para no pedirle a la IA algo que todavía no puede hacer. `VerticalPadel.Tools` devuelve vacío hasta P-03.

**Implementación (P-03):** `Padel/ToolsPadel.cs` (servicio scoped; `VerticalPadel` lo recibe por constructor). El prompt ya incluye las reglas de reserva. `crear_solicitud_turno` valida, en este orden: fecha `aaaa-mm-dd` y hora `HH:mm` válidas, jugadores de 1 a 4, fecha y hora futuras (en la zona del negocio), turno completo dentro del horario del día (`lun-vie` / `sab-dom`; empieza desde la apertura y `inicio + duracion_turno_min` no pasa del cierre; `24:00` es medianoche) y, si viene cancha, que figure en `canchas`. Si falla, devuelve a la IA un texto que empieza con "Error" (dato inválido) o "No se creó" (regla del club) y no crea nada. Si pasa, crea la solicitud `pendiente`, alerta al staff (`AlertarStaff`, link `<Panel:Url>/solicitudes`) y devuelve a la IA el texto exacto para el jugador: "Le paso tu pedido al club, te confirmo en breve." La alerta lleva número, día, hora y jugadores; no lleva nombre ni teléfono del jugador.

**Implementación (P-04):** `guardar_preferencias_avisos(acepta, franjas[])` con `franjas = [{dia, desde, hasta}]` (día en español, horas `HH:mm`, hasta 14). Valida día, horas y `desde < hasta`; con `acepta=false` o sin franjas no guarda nada. Si pasa, en una sola grabación marca `acepta_avisos`, `acepta_avisos_en` (UTC) y reemplaza las preferencias del contacto. `VerticalPadel` solo expone la tool a contactos sin `acepta_avisos` y sin `baja_en`; el prompt manda ofrecer los avisos una sola vez, al final, y solo si la tool está disponible. Así quien ya aceptó o se dio de baja no recibe más la oferta, y la baja nunca se pisa. **Limitación:** un "no" no se persiste (no hay campo para eso, y no se agregó uno): dentro de la conversación el historial evita insistir, pero en otra conversación puede volver a ofrecerse. Si Emi quiere que el "no" sea definitivo, hace falta una columna (por ejemplo `avisos_ofrecidos_en` en `contactos`).

**Tools** (`Padel/ToolsPadel.cs`):

| Tool | Hace |
|---|---|
| `crear_solicitud_turno(fecha, hora, jugadores, cancha?)` | Valida fecha futura y horario del club; crea la solicitud pendiente con `detalle = {jugadores, cancha}`; alerta al staff |
| `guardar_preferencias_avisos(acepta, franjas[])` | Guarda consentimiento con fecha y reemplaza las preferencias del contacto |
| `derivar_a_humano(resumen)` | Del núcleo |

**Implementación (P-05):** `Padel/TurnosLiberados.cs` (lógica) y `Padel/EndpointsPadel.cs` (rutas de turnos liberados; los de jugadores van en P-08). Reglas:

- *Candidatos:* preferencia del mismo día de la semana con `hora_desde <= hora < hora_hasta` (la hora de fin no incluye), consentimiento y sin baja, y menos de `max_avisos_por_dia_por_jugador` ofertas enviadas hoy (día de la zona del negocio). Al azar. `candidatos` devuelve el total y `seEnviarian` aplica el tope `max_avisos_por_turno`.
- *Crear y avisar:* valida fecha futura, hora `HH:mm` y cancha del club; `vence_en = inicio - vence_min_antes` (si ya pasó, 400); sin candidatos, 409 y no crea nada. Crea el turno `ofrecido` y las ofertas, y después envía `turno_liberado` (variables: cancha, día, hora; botón de respuesta rápida con payload `tomar:<id>`). A quien no se le pudo enviar se le borra la oferta; si no se envió a nadie, el turno queda `cancelado` (409). Solo `EnviarPlantilla`: respeta consentimiento y baja.
- *Cancelar:* solo `borrador` u `ofrecido`; si no, 409. No se avisa a los jugadores ya ofertados (no está en la spec). El estado `borrador` no se usa en el flujo normal: "cancelar antes de avisar" es no tocar "Avisar" después de ver los candidatos.
- *Cambio en el núcleo:* `ClienteWhatsApp.EnviarPlantilla` recibe `payloadBoton` opcional para el botón de respuesta rápida.
- *Acceso:* el negocio sale de `INegocioActual` (`Panel/NegocioActual.cs`). La implementación registrada es `NegocioActualJwt` (004-panel A-02): lee el JWT de Supabase y `staff.usuario_id`; sin token responde 401. Un id de otro negocio devuelve 404.

## Botón "Lo quiero" (sin IA)

`Padel/BotonesPadel.cs` implementa `IManejadorBotones`. Payload `tomar:<turno_id>`:

- Lo tomó → "¡Es tuyo! El club te confirma en un rato" + alerta al staff.
- No lo tomó → "Uh, ya se ocupó" o "ya no está disponible", según el estado.

**Implementación (P-06):** `BotonesPadel` (scoped, registrado como `IManejadorBotones` en `Program.cs`). Un payload que no empieza con `tomar:` o con un id inválido devuelve `false` (el router sigue su flujo). El `UPDATE` condicional es el del plan, con dos ajustes: también exige `negocio_id` (un id de otro negocio no se toma) y compara `vence_en` con el `TimeProvider` en vez de `now()` de la base, para poder probarlo con reloj fijo. Después lee el estado para elegir el texto: `tomado` por otro, "Uh, ya se ocupó. Te avisamos en la próxima."; cualquier otro caso (vencido, cancelado, sin oferta, inexistente), "Ese turno ya no está disponible. Te avisamos en la próxima."; si el que toca es el propio ganador (doble toque), se le repite "¡Es tuyo!" sin nueva alerta. La alerta al staff lleva el nombre del jugador (o "Un jugador"), cancha, día y hora, como en la spec; si falla, no deshace la toma. Los logs solo llevan número de turno y negocio.

## Endpoints para el panel (`Padel/EndpointsPadel.cs`)

| Método y ruta | Hace |
|---|---|
| `GET /api/padel/turnos-liberados?desde=` | Lista con estado y quién lo tomó |
| `POST /api/padel/turnos-liberados/candidatos` | Body: cancha, fecha, hora. Devuelve la cantidad de candidatos. **No crea nada** |
| `POST /api/padel/turnos-liberados` | Crea el turno, pasa a `ofrecido`, crea las ofertas y envía la plantilla `turno_liberado` |
| `POST /api/padel/turnos-liberados/{id}/cancelar` | Pasa a `cancelado` |
| `GET /api/padel/jugadores`, `PUT /api/padel/jugadores/{id}/preferencias` | Jugadores con sus preferencias y consentimiento |

**Implementación (P-08):** `Padel/Jugadores.cs`, mismas reglas de acceso que los turnos liberados (`INegocioActual`; 401 sin login, 404 para un jugador de otro negocio). `GET` devuelve los contactos del negocio con `aceptaAvisos`, `aceptaAvisosEn`, `bajaEn`, `recibeAvisos` (acepta y sin baja) y `preferencias [{dia, desde, hasta}]` (`dia` 0 = domingo a 6 = sábado, horas `HH:mm`). `PUT .../preferencias` recibe `{ franjas: [{dia, desde, hasta}] }` (hasta 14, vacía las borra), valida igual que la tool de P-04 (día, horas, `desde < hasta`; 400 sin cambiar nada) y reemplaza todas las franjas en una sola grabación. **Consentimiento:** el endpoint no modifica `acepta_avisos` ni `baja_en`; el consentimiento solo lo da el jugador por WhatsApp. Un jugador sin consentimiento o de baja puede tener franjas guardadas, pero nunca es candidato. El log solo lleva la cantidad de franjas y el negocio.

Los pedidos de turno, los contactos y la importación por CSV usan los endpoints comunes de 004-panel.

## Tareas programadas

`Tareas/VencerTurnosLiberados`: cada 15 minutos pasa a `vencido` los turnos `ofrecido` con `vence_en` pasado.

**Implementación (P-07):** `Tareas/VencerTurnosLiberados` es un `BackgroundService` con `PeriodicTimer` (del framework, usa el `TimeProvider`). Corre al arrancar y cada 15 minutos; un error se loguea (solo el tipo) y se reintenta en el ciclo siguiente. Hace un `UPDATE` condicional (`estado = 'ofrecido' and vence_en <= ahora`) sobre todos los negocios, así que no pisa un turno tomado o cancelado y es idempotente. El botón ya rechaza por `vence_en` sin esperar a esta tarea.
