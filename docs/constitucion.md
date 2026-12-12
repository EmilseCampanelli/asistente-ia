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
