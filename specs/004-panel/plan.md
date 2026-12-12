# 004 — Plan técnico del panel

## Frontend (`frontend/`)

- **React + Vite + TypeScript** (estricto), React Router, TanStack Query (con `refetchInterval: 30_000` en las listas), Tailwind + shadcn/ui. Código en `frontend/src/`: `api/` (cliente con el token y tipos de `/api/yo`), `auth/` (sesión de Supabase y `useYo`), `componentes/` (barra inferior, menú lateral), `paginas/`, `navegacion.ts` (secciones por rubro). El rubro sale de `GET /api/yo`; las rutas del otro rubro vuelven al inicio.
- **Login:** `@supabase/supabase-js` solo para Auth. El token de la sesión va en `Authorization: Bearer` a la API. El panel nunca consulta la base directamente.
- **Navegación (celular):** barra inferior con Inicio · Pedidos · Conversaciones · [Turnos libres | Vehículos] · Más. "Más" tiene Jugadores o Diagnósticos, Mi negocio y Salir. En pantallas grandes, la misma navegación como menú lateral.
- El rubro del negocio (`tipo`) define qué secciones se muestran.
- Hosting estático (Vercel, Netlify o Cloudflare Pages). Variables: `VITE_API_URL`, `VITE_SUPABASE_URL`, `VITE_SUPABASE_ANON_KEY`.

## Autenticación y acceso en la API

- `AddAuthentication().AddJwtBearer(...)` validando el JWT de Supabase Auth con su JWKS (`Auth:SupabaseUrl`). Emisor `<SupabaseUrl>/auth/v1`, audiencia `authenticated` (`Auth:Audiencia` la cambia), algoritmos ES256/RS256; las claves se piden a `<emisor>/.well-known/jwks.json` y se cachean. `Auth:Jwks` (JSON de claves públicas) las fija sin ir a buscarlas: lo usan las pruebas. Sin configuración la app arranca y rechaza todo token (`Panel/AutenticacionSupabase.cs`).
- `UsuarioActualMiddleware` (en `/api`): con el `sub` del token busca `staff.usuario_id` (negocio activo) → obtiene `negocio_id`, `rol` y `tipo`. Si no existe → 403. Sin token no actúa: cada endpoint responde 401. `INegocioActual` (`NegocioActualJwt`) lee ese usuario; `HttpContext.ObtenerUsuarioActual()` lo da completo (con `EsDueno` para los endpoints solo de dueño).
- **Regla:** todo endpoint del panel filtra por el `negocio_id` del usuario actual. Nunca se toma `negocio_id` de la URL o del body. Un id de otro negocio devuelve 404.
- Endpoints de edición del negocio: solo `rol = 'dueno'`.
- CORS: solo `Panel:Url` (por defecto `http://localhost:5173`).

## Endpoints comunes (`Panel/`)

| Método y ruta | Hace |
|---|---|
| `GET /api/yo` | Usuario, rol, negocio y tipo |
| `GET /api/inicio` | Cantidades de pendientes y métricas de la semana |
| `GET /api/negocio` · `PUT /api/negocio/info` | Ver y editar `negocios.info` (solo dueño) |
| `GET /api/solicitudes?estado=pendiente` | Pedidos de turno del negocio (sin `estado`, todos; hasta 100; pendientes del más viejo al más nuevo) |
| `POST /api/solicitudes/{id}/confirmar` · `POST /api/solicitudes/{id}/rechazar` | Body opcional: `mensaje` (hasta 500 caracteres). `UPDATE ... where estado = 'pendiente'` (guarda `resuelta_por`, `respuesta_staff`, `resuelto_en`); si afecta 0 filas → 404 si no es de su negocio, o 409 con quién lo resolvió. Después avisa al cliente: texto dentro de 24 h, plantilla `solicitud_actualizada` (`{{1}}` resultado, `{{2}}` día y hora, `{{3}}` mensaje) fuera de la ventana y solo con consentimiento. El pedido queda resuelto aunque el aviso falle; la respuesta trae `avisado` (`Panel/PedidosTurno.cs`) |
| `GET /api/conversaciones` | Por contacto con mensajes: último mensaje, `derivada` (`pausado_hasta` futuro), `sinResponder` (derivada y sin mensaje de persona posterior al último del cliente), `dentroDeVentana24h`. Primero las derivadas sin responder, después las más recientes; hasta 100 (`Panel/Conversaciones.cs`) |
| `GET /api/conversaciones/{contactoId}` | Mensajes en orden |
| `POST /api/conversaciones/{contactoId}/responder` | Body `texto` (hasta 4000); 400 si está vacío; 422 si está fuera de la ventana de 24 h (no se manda plantilla); 502 si Meta falla. Se guarda con `rol = 'persona'`. No cambia `pausado_hasta` |
| `POST /api/conversaciones/{contactoId}/devolver-al-asistente` | `UPDATE contactos SET pausado_hasta = null` del negocio; 404 si no es suyo |
| `GET /api/contactos` · `POST /api/contactos/importar` | Lista (hasta 500) e importación CSV (`Panel/Contactos.cs`, `Panel/LectorCsv.cs`). El cuerpo es el CSV crudo (`text/csv`, hasta 512 KB y 1000 filas; separador coma o punto y coma; primera fila con los nombres de columna). Columnas: `telefono` (con código de país, 11 a 15 dígitos; se aceptan `+`, espacios y guiones), `nombre` y, en pádel, `acepta_avisos` (obligatoria: las filas sin "si" se rechazan). **Nunca marca `acepta_avisos`**: los contactos nuevos quedan sin consentimiento hasta que el jugador acepta por WhatsApp; a los que ya existen no se les cambia nada. Responde `creados`, `yaExistian` y `rechazadas` (`fila` y `motivo`, sin datos personales). En taller solo crea contactos; los vehículos se importan con `POST /api/taller/vehiculos/importar` (abajo) |
| `GET /api/staff` | Equipo del negocio: nombre, rol y quién recibe alertas (`Panel/MiNegocio.cs`) |

Los endpoints propios de cada rubro están en los planes de 002 y 003.

## Métricas de la semana (`GET /api/inicio`)

Consultas simples sobre las tablas existentes, sin tablas nuevas (`Panel/Inicio.cs`; "de la semana" = últimos 7 días; la respuesta trae `pendientes` y `semana`; lo de pádel viene de `Padel/MetricasPadel.cs`, y `semana.padel` es null en taller). `PUT /api/negocio/info` recibe el objeto JSON completo de `info` (hasta 20 000 caracteres) y reemplaza el anterior; el asistente lo lee de la base en cada respuesta.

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
| Vehículos (taller) | `/api/taller/vehiculos`, `/api/taller/vehiculos/importar` |
| Diagnósticos (taller) | `/api/taller/diagnosticos` |
| Mi negocio | `/api/negocio`, `/api/staff` |

## Pruebas

- **API:** pruebas de integración de acceso (un usuario de un negocio no puede leer ni modificar otro), confirmar/rechazar con concurrencia, responder fuera de 24 h.
- **Panel:** pruebas de componentes en las pantallas con acciones (Vitest + Testing Library) y una revisión manual en un celular real por pantalla.
  - Ya hay Vitest + Testing Library en `frontend/` (`npm test`): cliente de API y navegación por rubro (A-06); Inicio y Pedidos con un doble de la API (A-07).
- **Pedidos en el panel (A-07):** `paginas/Inicio.tsx` y `paginas/Pedidos.tsx`, con `refetchInterval` de 30 s. Cada pedido tiene un campo de mensaje opcional y los botones Confirmar y Rechazar; el resultado queda arriba ("Pedido N confirmado") y, si `avisado` es false, "El cliente no recibió el aviso, escribile vos". El cliente de API usa el `error` del cuerpo en 400, 409 y 422 (así se ve "Ya lo resolvió X"); ante un 409 la tarjeta muestra ese mensaje y no ofrece más acciones hasta la próxima actualización.
- **Pádel en el panel (A-09):** `paginas/TurnosLibres.tsx` y `paginas/Jugadores.tsx`. Turnos libres: formulario cancha (texto libre; el servidor valida contra las canchas del club), día y hora; "Ver jugadores" llama a `/candidatos` y muestra cuántos recibirían el aviso; "Avisar" solo se habilita con candidatos vistos para exactamente esos datos (si se cambia un dato hay que volver a verlos) y crea el turno. La lista (con `refetchInterval` de 30 s) muestra el estado de cada turno ("Tomado por [nombre]") y permite cancelar los ofrecidos. Jugadores: lista con "Recibe avisos" / "Sin consentimiento" / "Se dio de baja" (solo lectura) y editor de franjas (hasta 14, `PUT .../preferencias`; los errores 400 del servidor se muestran tal cual). **Importar CSV:** en Jugadores, un selector de archivo manda el CSV crudo a `POST /api/contactos/importar` (el cliente de API tiene la opción `tipoContenido`: con ella `cuerpo` es texto y se manda tal cual, sin JSON). Se rechaza en el panel lo que pasa de 512 KB. Muestra creados, ya existían y rechazadas (fila y motivo), avisa que los importados quedan sin consentimiento hasta aceptar por WhatsApp, y refresca la lista.
- **Mi negocio en el panel (A-11):** `paginas/MiNegocio.tsx` (formulario) e `paginas/infoNegocio.ts` (conversión entre `info` y el formulario, con validaciones). Muestra y edita `GET /api/negocio` y manda el objeto `info` completo a `PUT /api/negocio/info`; las claves que el formulario no conoce (y los valores que no son texto) se conservan tal cual. Campos comunes: dirección, horario (Lunes a viernes = `lun-vie` y Sábado y domingo = `sab-dom`, como `HH:MM-HH:MM`; `24:00` solo como cierre, campos de texto porque el selector de hora no admite 24:00; si el valor actual no se entiende se conserva salvo que se complete), preguntas frecuentes (`preguntas_frecuentes: [{p, r}]`) y "otros datos" de texto con nombre libre. Pádel suma `duracion_turno_min` (15 a 480, obligatoria), `canchas`, `precios` (`franja` y `precio` entero), `clases` y `otros`: el formato que valida `crear_solicitud_turno`. El staff lo ve en solo lectura (campos deshabilitados, sin guardar). Abajo, el equipo (`GET /api/staff`: nombre, rol y si recibe alertas; no se muestra el teléfono). Probada la parte del asistente en `PanelNegocioTests` (un cambio de horario llega a la siguiente respuesta y a la validación de turnos).
- **Taller en el panel (A-10):** `paginas/Vehiculos.tsx` y `paginas/Diagnosticos.tsx` (ya no hay pantallas "Próximamente"; se quitó `Marcador`). Vehículos: búsqueda por patente o cliente (se envía al tocar Buscar o Enter), tarjetas con estado de la orden, "Avisado" con la hora o, si `orden.avisadoEn` es null, "El cliente no recibió el aviso de este estado: escribile vos"; seis botones de estado (el actual queda deshabilitado) y, tras el cambio, un mensaje con `avisado` (también para `entregado`, que cierra la orden sin avisar); "Registrar service" (fecha vacía = hoy, km opcional); alta de vehículo, que si la búsqueda no encontró nada se ofrece con la patente buscada (el 409 de patente repetida se muestra tal cual); importación CSV como en Jugadores (tope de 512 KB en el panel). La lista se refresca cada 30 s. Diagnósticos: las de urgencia `alta` van primero y con borde rojo y la leyenda "Se le dijo que no maneje el auto"; causas posibles como lista; editor de "Lo que encontró el mecánico" (`PUT .../correccion`, hasta 2000 caracteres).
- **Importación de vehículos (A-10, backend):** `POST /api/taller/vehiculos/importar` (`Taller/ImportarVehiculos.cs`, solo taller; mismo cuerpo `text/csv`, 512 KB y 1000 filas que `/api/contactos/importar`, y el mismo `LectorCsv`). Columnas: `patente` y `telefono` obligatorias (patente normalizada como en el alta: 5 a 8 letras y números; teléfono con `NormalizarTelefono`), y opcionales `nombre`, `marca`, `modelo`, `anio`, `km` y `ultimo_service` (`aaaa-mm-dd` o `dd/mm/aaaa`, no futura). El intervalo de service es el del negocio (`config`) o 6 meses. Cada fila que falla se rechaza con su número y un motivo sin datos personales (patente o teléfono inválidos, nombre o marca largos, año, km o fecha inválidos, patente repetida en el archivo). El cliente se busca por teléfono en el negocio: si existe se reutiliza sin tocarlo; si no, se crea con `acepta_avisos = false` (la importación nunca da consentimiento). Una patente que ya existe en el negocio no se modifica y cuenta en `yaExistian`. Responde `creados`, `yaExistian` y `rechazadas`, como la de contactos.
