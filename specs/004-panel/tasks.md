# 004 — Tareas del panel

Las tareas de API (A-02 a A-05) requieren 001-nucleo hasta N-08. Las pantallas de pádel y taller requieren sus endpoints (002 y 003).

- [ ] **A-01 [Emi]** Activar Supabase Auth y crear los usuarios de prueba (un dueño de club y uno de taller), vinculados en `staff.usuario_id`.
  *Hecho cuando:* se puede obtener un token de prueba.
- [ ] **A-02 [Dev]** Autenticación JWT en la API, `UsuarioActual`, CORS y `GET /api/yo`.
  *Hecho cuando:* prueba de integración: un usuario de un negocio recibe 404 al pedir datos de otro (A1).
- [ ] **A-03 [Dev]** Endpoints de pedidos de turno (listar, confirmar, rechazar) con control de concurrencia.
  *Hecho cuando:* criterios de A3 pasan por API.
- [ ] **A-04 [Dev]** Endpoints de conversaciones (lista, detalle, responder, devolver al asistente).
  *Hecho cuando:* criterios de A4 pasan por API.
- [ ] **A-05 [Dev]** Endpoints de negocio, staff, contactos e importación CSV, e `/api/inicio`.
  *Hecho cuando:* criterios de A2, A6 (importación) y A9 pasan por API.
- [ ] **A-06 [Dev]** Crear el frontend (Vite + React + TS + Tailwind + shadcn/ui), login con Supabase, cliente de API con el token, navegación inferior.
  *Hecho cuando:* se entra con el usuario de prueba y se ve la navegación según el rubro.
- [ ] **A-07 [Dev]** Pantallas Inicio y Pedidos.
  *Hecho cuando:* se confirma y rechaza un pedido desde el celular.
- [ ] **A-08 [Dev]** Pantallas de Conversaciones.
  *Hecho cuando:* se responde una conversación derivada y se devuelve al asistente.
- [ ] **A-09 [Dev]** Pantallas de pádel: Turnos libres y Jugadores.
  *Hecho cuando:* criterios de A5 y A6 se cumplen desde el celular.
- [ ] **A-10 [Dev]** Pantallas de taller: Vehículos y Diagnósticos.
  *Hecho cuando:* criterios de A7 y A8 se cumplen desde el celular.
- [ ] **A-11 [Dev]** Pantalla Mi negocio.
  *Hecho cuando:* un cambio de horario se refleja en la siguiente respuesta del asistente.
- [ ] **A-12 [Dev]** Despliegue del panel y prueba de todas las pantallas en un celular real.
  *Hecho cuando:* checklist de A10 cumplido.
