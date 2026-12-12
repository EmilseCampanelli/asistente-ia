# Brief del negocio

**Última actualización:** 11/12/2026 · **Fuente de verdad para todos los agentes.** Si algo no está acá, no está decidido.

## Qué hacemos

Un asistente por WhatsApp, con inteligencia artificial, que le hace ganar plata y ahorrar tiempo a negocios chicos que hoy se manejan a mano por WhatsApp. Empezamos con dos rubros:

- **Clubes de pádel.**
- **Talleres mecánicos.**

**Nombre:** [todavía no hay]. Mientras tanto nos presentamos como personas: Emi y [nombre de tu pareja].

## Equipo

- **Emi:** ingeniera en sistemas, 5 años como desarrolladora de software. Producto, tecnología y ventas digitales. Trabaja en el proyecto fuera de su horario laboral.
- **[Nombre de tu pareja]:** técnico electromecánico. Visitas, instalaciones, conocimiento técnico de talleres y relación cara a cara con los clientes.

## Clientes objetivo

- **Clubes de pádel** con 2 o más canchas que toman reservas o responden consultas por WhatsApp. En Argentina hay alrededor de 2.600 clubes y entre 7.000 y 8.000 canchas.
- **Talleres mecánicos independientes** con base de clientes recurrentes.

## El problema que resolvemos

**Pádel:** turnos que se liberan a último momento y quedan vacíos, faltazos, y horas de alguien respondiendo siempre lo mismo por WhatsApp.

**Taller:** clientes que se olvidan del service y no vuelven, llamadas de "¿ya está mi auto?", y consultas de fallas sin información.

## La oferta v1

**Para el dueño:** un panel web donde ve pedidos, conversaciones y resultados, y gestiona todo desde el celular.

**Pádel**
1. Responde consultas por WhatsApp (precios, horarios, clases, torneos).
2. Toma pedidos de turno; el club los confirma.
3. Avisa a los jugadores habituales cuando se libera un turno; el primero que lo pide se lo queda.

**Taller**
1. Avisa a los clientes cuando les toca el service.
2. Avisa el estado del vehículo ("listo para retirar").
3. Diagnóstico inicial con IA: causas posibles y urgencia, **sin precio**, y ofrece turno.

**Lo que NO ofrecemos en la v1:** cobros o señas, integración con ATC o Playtomic, luces automáticas, cámaras, presupuestos, atención de llamadas.

## Precios

- **Modelo:** implementación (pago único) + abono mensual.
- **Criterio:** el abono es entre el 10% y el 25% de lo que el cliente gana o ahorra, y nunca menos que nuestro costo más margen.
- **Forma de comunicarlo:** en la unidad del cliente, para que se ajuste solo con la inflación. Pádel: "equivale a X turnos por mes". Taller: "equivale a X horas de taller por mes".
- **Entrada:** piloto de 30 días con precio reducido. **No se mencionan montos en el primer contacto.**
- **Referencia:** la planilla de precios. Los números son estimaciones con supuestos; se ajustan con datos reales de cada piloto.

## Competencia

| Rubro | Quiénes | Qué hacen |
|---|---|---|
| Pádel | Alquilá tu Cancha / ATC Sports, Playtomic | Sistema de reservas y pagos |
| Pádel | Beelup, VISU | Cámaras y repeticiones |
| Taller | Appli-Car, Yo Facturo, AgendaPro | Gestión, turnos, WhatsApp |

**Nuestro diferencial:** no reemplazamos su sistema; sumamos resultados medibles (turnos recuperados, clientes que vuelven) con IA en el WhatsApp que ya usan, y atención cercana: vamos al club o al taller.

## Tono de marca

Cercano, claro y en español rioplatense (vos). Sin tecnicismos. Hablamos de turnos, clientes y plata, no de "inteligencia artificial generativa". Mensajes cortos.

## Decisiones tomadas

1. Empezamos con la v1 simple de pádel y de taller (ver "La oferta v1").
2. Primero pádel: ya tenemos presentación y mensajes de contacto.
3. Stack: API propia en .NET, panel web para el dueño en React, Postgres y login en Supabase, WhatsApp Cloud API e IA intercambiable (Claude en la v1). Desarrollo con SDD (specs antes que código).
4. El staff del negocio confirma todo lo que lo compromete (reservas, avisos masivos), desde un panel web pensado para el celular.
5. Los mensajes a clientes los envía una persona, no un agente.

## Material que ya existe

- Planilla de precios (calculadora pádel y taller).
- Presentación para clubes de pádel.
- Mensajes de primer contacto informales (3 variantes).
- Diseño técnico v1 (`specs/` en el repositorio).

## Metas de las próximas 4 semanas

- [ ] 30 clubes y talleres contactados.
- [ ] 5 charlas.
- [ ] 1 piloto de pádel funcionando.

## Preguntas abiertas

- Nombre de la marca.
- ¿Cada negocio usa un número de WhatsApp nuevo o migra el suyo?
- ¿Se puede conectar con ATC o Playtomic?
