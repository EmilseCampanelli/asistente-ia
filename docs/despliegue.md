# Despliegue de la API en Render (N-12)

La imagen se construye con `backend/Dockerfile` (contexto `backend/`). Escucha en el puerto de la variable `PORT` que inyecta Render (8080 si no existe) y corre con usuario no root. `render.yaml` (en la raíz) es un Blueprint opcional; el plan no lo menciona, es una propuesta chica.

## Pasos manuales (Emi)

1. En Render: **New > Blueprint** y elegir este repositorio (usa `render.yaml`). Alternativa: **New > Web Service**, runtime Docker, Dockerfile Path `./backend/Dockerfile`, Docker Build Context `./backend`, Health Check Path `/salud`.
2. Para pruebas sirve el plan Free (se duerme tras 15 min sin tráfico). Antes de uso real, pasar a Starter: con el plan free los webhooks de Meta pueden perderse.
3. Cargar las variables marcadas "secreta" en la tabla (el Blueprint las pide con `sync: false`).
4. Desplegar y abrir `https://<servicio>.onrender.com/salud`: debe responder `{"estado":"ok"}`. Eso cierra N-12.
5. N-13 (después): cambiar `WhatsApp__Modo` a `real` y configurar en Meta la URL del webhook `https://<servicio>.onrender.com/webhooks/whatsapp`.

## Variables de entorno

| Variable | Secreta | Valor / nota |
|---|---|---|
| `ConnectionStrings__Db` | Sí | Cadena Npgsql de Supabase por el **Session pooler** (IPv4, compatible con Render). No usar la conexión directa (solo IPv6). Formato: `Host=<host-del-pooler>;Port=5432;Database=postgres;Username=postgres.<ref>;Password=<clave>;SSL Mode=Require` |
| `WhatsApp__Modo` | No | `simulado` (default) o `real` |
| `WhatsApp__Token` | Sí | Token de la Cloud API (solo en modo real) |
| `WhatsApp__AppSecret` | Sí | Secreto de la app de Meta, valida la firma del webhook |
| `WhatsApp__VerifyToken` | Sí | Token del GET de verificación del webhook |
| `WhatsApp__VersionApi` | No | Opcional, default `v21.0` |
| `IA__Proveedor` | No | `anthropic` (default) |
| `IA__Modelo` | No | `claude-haiku-4-5` (default) |
| `IA__ApiKey` | Sí | Clave de la API de Claude |
| `IA__MaxTokensSalida` | No | Opcional, default 600 |
| `Panel__Url` | No | URL pública del panel, va en las alertas al staff (default `http://localhost:5173`; ponerla cuando exista el panel) |

## Base de datos

- La migración `ModeloNucleo` **ya está aplicada en Supabase** (N-03).
- **La app no aplica migraciones al arrancar** (no hay `Migrate()` en el código) y el plan no lo pide. Los cambios futuros del modelo se aplican a mano (`dotnet ef database update` contra Supabase).
- Los datos de prueba de N-03 (un club y un taller con un staff cada uno, inventados) viven en la migración (`HasData`), así que ya están en Supabase.

## Observación

Si la base no es alcanzable al arrancar, `ProcesadorMensajes.ReencolarPendientes` lanza una excepción, el BackgroundService la deja sin capturar y el host se detiene (el contenedor sale). Con la cadena correcta no pasa; Render reinicia el servicio solo. Posible mejora (no hecha, fuera de la tarea): capturar y reintentar ese paso.
