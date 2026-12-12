# Guía para trabajar con Claude Code

Todo lo que tenés que hacer y pasarle a Claude Code, en orden. Los bloques de código son para copiar y pegar: los de **PowerShell** van en la terminal, los marcados como **Prompt** van dentro de Claude Code.

Carpeta del proyecto: `C:\Users\ecampanelli\source\repos\Propios\asistente-ia`

---

## 0. Instalar lo necesario (una sola vez)

Verificá qué tenés:

```powershell
git --version
dotnet --version
node -v
docker --version
```

Instalá lo que falte:

```powershell
winget install Git.Git
winget install Microsoft.DotNet.SDK.10
winget install OpenJS.NodeJS.LTS
winget install Docker.DockerDesktop
```

- `dotnet --version` tiene que empezar con **10**.
- Docker solo hace falta para las pruebas de integración (a partir de la tarea N-03). Después de instalarlo, abrí Docker Desktop una vez.
- Cerrá y volvé a abrir PowerShell después de instalar.

Instalá Claude Code:

```powershell
irm https://claude.ai/install.ps1 | iex
```

---

## 1. Dejar el repo listo (una sola vez)

Mové los subagentes a su lugar, borrá el documento único y subí todo:

```powershell
cd C:\Users\ecampanelli\source\repos\Propios\asistente-ia
New-Item -ItemType Directory -Force .claude\agents
Move-Item mover-a-claude-agents\*.md .claude\agents\
Remove-Item mover-a-claude-agents
Remove-Item diseno-tecnico-v2.md
git add .
git commit -m "Diseño v1: specs, arquitectura, agentes y organización"
git push
```

Si alguno de los `Remove-Item` dice que no existe el archivo, ignoralo: ya estaba borrado.

---

## 2. Abrir Claude Code y comprobar que entiende el proyecto

```powershell
cd C:\Users\ecampanelli\source\repos\Propios\asistente-ia
claude
```

La primera vez te pide iniciar sesión. Después escribí:

```
/agents
```

Tenés que ver **arquitecto** y **dev-senior**. Si no aparecen, revisá que los archivos estén en `.claude\agents\`.

**Prompt:**

```
Leé README.md, CLAUDE.md, docs/constitucion.md y docs/arquitectura.md.
Explicame en pocas líneas cómo vamos a trabajar (SDD), qué hace cada subagente
y cuál es la próxima tarea pendiente. Todavía no escribas código.
```

Si la respuesta coincide con el flujo (spec → plan → tareas → código, una tarea por vez), seguí.

---

## 3. Cosas que hacés vos a mano (tarea N-01)

No hace falta esperar a terminarlas para empezar con N-02. Sí hacen falta antes de N-03 (base de datos) y N-08 (IA).

### Supabase
1. Entrá a supabase.com y creá un proyecto llamado `asistente-ia` (plan gratis, región São Paulo).
2. Guardá la contraseña de la base en un lugar seguro.
3. En **Connect**, copiá la connection string de Postgres (la del *Session pooler* sirve).
4. En **Authentication → Providers**, dejá activo **Email**.

### Meta (WhatsApp)
1. En developers.facebook.com creá una app de tipo **Business** y agregá el producto **WhatsApp**.
2. En **WhatsApp → API Setup** vas a ver: un número de prueba, su **Phone number ID** y un **token temporal**. Agregá tu celular como destinatario de prueba.
3. En **App settings → Basic**, copiá el **App secret**.
4. En el Business Manager, iniciá la **verificación del negocio** (puede demorar días).

### Anthropic
1. En console.anthropic.com creá una **API key**.
2. Cargá un crédito chico (US$5 a 10).

### Guardar los secretos (cuando exista el proyecto de la API, después de N-02)

Nunca van al repo. Se guardan con `user-secrets` de .NET:

```powershell
cd C:\Users\ecampanelli\source\repos\Propios\asistente-ia\backend\src\Asistente.Api
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:Db" "PEGAR_CONNECTION_STRING"
dotnet user-secrets set "WhatsApp:Token" "PEGAR_TOKEN"
dotnet user-secrets set "WhatsApp:AppSecret" "PEGAR_APP_SECRET"
dotnet user-secrets set "WhatsApp:VerifyToken" "INVENTA_UNA_PALABRA_SECRETA"
dotnet user-secrets set "WhatsApp:Modo" "simulado"
dotnet user-secrets set "IA:Proveedor" "anthropic"
dotnet user-secrets set "IA:Modelo" "NOMBRE_DEL_MODELO"
dotnet user-secrets set "IA:ApiKey" "PEGAR_API_KEY"
dotnet user-secrets set "Auth:SupabaseUrl" "https://TU-PROYECTO.supabase.co"
```

Para `IA:Modelo`, usá un modelo chico y barato (la familia Haiku). El nombre exacto lo encontrás en la documentación de modelos de Claude. Si la API todavía no usa `user-secrets` cuando llegues acá, pedíselo a Claude Code.

---

## 4. Cómo se hace cada tarea (siempre igual)

1. **Limpiá el contexto** antes de cada tarea nueva:
   ```
   /clear
   ```
2. **Pedí la tarea** (los prompts de cada una están en la sección 5).
3. **Revisá** lo que hizo: leé el resumen, mirá los archivos cambiados y corré las pruebas:
   ```powershell
   cd backend
   dotnet build
   dotnet test
   ```
4. **Comprobá el "Hecho cuando"** de la tarea en `tasks.md`.
5. **Commit y push** (si Claude Code ya hizo el commit, solo push):
   ```powershell
   git status
   git push
   ```

Si Claude Code se está yendo por las ramas, apretá **Esc** para frenarlo y corregí el rumbo.

---

## 5. Prompts tarea por tarea

### Fase 1 — Núcleo (`specs/001-nucleo/tasks.md`)

**N-02 — Crear la solución .NET**
```
Usá el subagente dev-senior y hacé la tarea N-02 de specs/001-nucleo/tasks.md.
Configurá la API para leer secretos con user-secrets en desarrollo y variables de
entorno en producción. Al terminar, decime qué comandos corro para verificarla.
```
Verificá:
```powershell
cd backend
dotnet run --project src/Asistente.Api
```
En otro PowerShell: `curl.exe http://localhost:5000/salud` (usá el puerto que muestre `dotnet run`).

Después de N-02, cargá los secretos (sección 3).

**N-03 — Base de datos**
```
Usá el subagente dev-senior y hacé la tarea N-03. Usá la connection string de
user-secrets. Para las pruebas de integración usá Testcontainers con Postgres.
Decime cómo aplico la migración en Supabase.
```
Verificá en Supabase (**Table Editor**) que estén las tablas y los datos de prueba.

**N-04 — Cliente de WhatsApp y firma**
```
Usá el subagente dev-senior y hacé la tarea N-04.
```

**N-05 — Webhook**
```
Usá el subagente dev-senior y hacé la tarea N-05.
```

**N-06 — Procesamiento en segundo plano**
```
Usá el subagente dev-senior y hacé la tarea N-06.
```

**N-07 — Router**
```
Usá el subagente dev-senior y hacé la tarea N-07.
```

**N-08 — IA**
```
Usá el subagente dev-senior y hacé la tarea N-08. Usá Microsoft.Extensions.AI
(IChatClient) con el SDK oficial de Anthropic para C# (paquete NuGet "Anthropic").
El proveedor y el modelo se eligen por configuración.
```

**N-09 — Derivar a una persona y alertas**
```
Usá el subagente dev-senior y hacé la tarea N-09.
```

**N-10 — Envíos y consentimiento**
```
Usá el subagente dev-senior y hacé la tarea N-10.
```

**N-11 — Simulador**
```
Usá el subagente dev-senior y hacé la tarea N-11. Quiero poder probar desde
VS Code con la extensión REST Client y también con curl.exe desde PowerShell.
```
Verificá: con `WhatsApp:Modo = simulado`, mandá un mensaje de prueba y mirá la respuesta del bot en la consola de la API.

**N-12 — Despliegue**
```
Usá el subagente dev-senior y hacé la tarea N-12. Proponé el hosting más simple
y barato entre Railway, Render y Fly.io para una API .NET siempre encendida,
y explicame paso a paso cómo cargo las variables de entorno.
```

**N-13 — Conectar el WhatsApp real**
Lo hacés vos: en Meta, **WhatsApp → Configuration → Webhook**, poné la URL pública de la API terminada en `/webhooks/whatsapp` y tu `VerifyToken`, y suscribite a `messages`. Mandá un mensaje desde tu celular al número de prueba.

Si te trabás:
```
Estoy en la tarea N-13. Explicame paso a paso cómo conecto el webhook de Meta
a mi API desplegada y cómo verifico que funciona.
```

### Fase 2 — Pádel (`specs/002-padel/tasks.md`)

Mismo formato para cada tarea, de P-01 a P-08:
```
Usá el subagente dev-senior y hacé la tarea P-01 de specs/002-padel/tasks.md.
```
(Cambiá el número en cada una.) Las tareas P-09 y P-10 las hacés vos.

### Fase 3 — Panel (`specs/004-panel/tasks.md`)

La A-01 la hacés vos: en Supabase, **Authentication → Users → Add user** con tu email. Después pedile:
```
Necesito vincular el usuario de Supabase Auth con este id [PEGAR ID] al staff
"dueño" del club de prueba. Dame el SQL para correrlo en Supabase.
```

Después, de A-02 a A-12:
```
Usá el subagente dev-senior y hacé la tarea A-02 de specs/004-panel/tasks.md.
```

Para las pantallas, probá en el celular. Podés abrir el panel local desde el celular si están en la misma red, o desplegarlo y probarlo ahí.

### Fase 4 — Taller (`specs/003-taller/tasks.md`)

Igual que pádel, de T-01 a T-09:
```
Usá el subagente dev-senior y hacé la tarea T-01 de specs/003-taller/tasks.md.
```

---

## 6. Cuando algo no está en la spec

Si aparece algo nuevo o el dev-senior dice que el plan no alcanza, no lo resuelvas directo en el código:

```
Usá el subagente arquitecto. [Describí el problema o el cambio.]
Proponé el cambio en la spec y en el plan, y actualizá tasks.md.
No escribas código.
```

Revisás la propuesta, la aprobás y recién después volvés al dev-senior.

---

## 7. Al terminar cada semana

```
Revisá specs/*/tasks.md y armá un resumen de lo que se terminó esta semana,
lo que falta y si hay algo bloqueado, con el formato "Para el tablero"
de los agentes.
```

Ese bloque se lo pasás al proyecto **PM** en Claude.

---

## 8. Atajos útiles de Claude Code

| Comando | Para qué |
|---|---|
| `/agents` | Ver y editar los subagentes |
| `/clear` | Empezar una tarea nueva sin el contexto anterior |
| `Esc` | Frenar lo que está haciendo |
| `/help` | Ver todos los comandos |

## 9. Reglas que conviene no olvidar

- Una tarea por vez, siempre en el orden de `tasks.md`.
- Nunca pegues secretos en el chat ni en el código: siempre `user-secrets` o variables de entorno.
- Nada de datos reales de clientes en el repo.
- Todo lo de este proyecto, fuera de tu horario de trabajo.
