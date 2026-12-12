# La organización: proyectos y agentes

Siete agentes, cada uno con un rol. Ustedes dos deciden, aprueban y dan la cara; los agentes investigan, preparan y producen.

## Quién es quién

| Rol | Dónde vive | Instrucciones | Archivos que tiene que tener |
|---|---|---|---|
| **Estratega** | Proyecto de Claude | `instrucciones/01-estratega.md` | Brief, Tablero |
| **PM** | Proyecto de Claude | `instrucciones/02-pm.md` | Brief, Tablero, CRM, los `tasks.md` de las specs |
| **Marketing** | Proyecto de Claude | `instrucciones/03-marketing.md` | Brief, Calendario de contenido |
| **Ventas** | Proyecto de Claude | `instrucciones/04-ventas.md` | Brief, CRM |
| **Finanzas** | Proyecto de Claude | `instrucciones/05-finanzas.md` | Brief, Planilla de precios (exportada a Excel) |
| **Arquitecto** | Claude Code, en el repo | `.claude/agents/arquitecto.md` | Lee el repo completo |
| **Dev Senior** | Claude Code, en el repo | `.claude/agents/dev-senior.md` | Lee el repo completo |

El Arquitecto y el Dev viven en el repositorio porque trabajan sobre el código y las specs. Si preferís tenerlos también como proyectos de Claude, el contenido de esos archivos sirve igual como instrucciones.

## Personas

- **Emi:** producto, tecnología y ventas digitales. Aprueba specs, revisa código y envía los mensajes a clientes.
- **[Nombre de tu pareja]:** visitas, instalaciones, conocimiento técnico del taller y la relación cara a cara con los clientes.

## Cómo armar cada proyecto de Claude

1. Crear un proyecto nuevo con el nombre del rol (por ejemplo "01 · Estratega").
2. Pegar el contenido de su archivo de `instrucciones/` en las instrucciones del proyecto.
3. Subir como archivos del proyecto los que dice la tabla.
4. Cada vez que cambie el Brief, el Tablero o el CRM, reemplazar el archivo en los proyectos que lo usan.

## Los archivos compartidos (la memoria del equipo)

| Archivo | Quién lo actualiza | Para qué |
|---|---|---|
| `brief-del-negocio.md` | Emi, con lo que propone el Estratega | La fuente de verdad: qué vendemos, a quién, a qué precio, decisiones tomadas |
| `tablero.md` | PM | Qué se está haciendo, quién y para cuándo |
| `crm-prospectos.csv` | Ventas | Cada club o taller contactado y en qué etapa está |
| `calendario-contenido.md` | Marketing | Qué se publica y cuándo |
| Planilla de precios | Finanzas | Precios y escenarios |

**Los proyectos no se hablan entre sí.** Todos terminan su trabajo con un bloque **"Para el tablero"**: lo copiás y se lo pasás al PM, que actualiza el Tablero. Así la información circula sin que tengas que acordarte de todo.

## Rutina semanal

| Día | Qué pasa | Tiempo |
|---|---|---|
| **Lunes** | Le pasás al PM los bloques "Para el tablero" de la semana. Devuelve el Tablero actualizado y el plan de la semana. | 15 min |
| **Martes a jueves** | Cada rol trabaja en lo suyo según el plan. | Lo que tengan |
| **Viernes** | Revisan juntos: qué salió, qué se aprende, qué se decide. Si cambia algo del negocio, se actualiza el Brief. | 30 min |

## Reglas para todos

- Nada se envía a un cliente sin que lo apruebe y lo mande una persona.
- Los datos que no se conocen se marcan entre corchetes, `[así]`. Nadie inventa cifras.
- Datos reales de clientes (teléfonos, nombres) solo en cuentas personales del proyecto.
