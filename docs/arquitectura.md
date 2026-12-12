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
