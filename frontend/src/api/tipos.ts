export type TipoNegocio = 'padel' | 'taller'
export type Rol = 'dueno' | 'staff'

export interface Yo {
  usuario: { id: string; nombre: string | null }
  rol: Rol
  negocio: { id: string; nombre: string; tipo: TipoNegocio }
}

/** `GET /api/inicio`. `semana.padel` es null en taller (las métricas de taller llegan con 003). */
export interface Inicio {
  tipo: TipoNegocio
  pendientes: { pedidosDeTurno: number; conversacionesSinResponder: number }
  semana: {
    conversacionesAtendidas: number
    pedidos: { creados: number; confirmados: number; rechazados: number }
    padel: { turnosOfrecidos: number; turnosTomados: number } | null
  }
}

export type EstadoPedido = 'pendiente' | 'confirmada' | 'rechazada' | 'cancelada'

/** `GET /api/solicitudes`. `fecha` es AAAA-MM-DD y `hora` HH:mm:ss; el detalle depende del rubro (pádel: jugadores y cancha). */
export interface PedidoDeTurno {
  id: string
  numero: number
  fecha: string | null
  hora: string | null
  detalle: Record<string, unknown>
  estado: EstadoPedido
  respuestaStaff: string | null
  resueltaPor: string | null
  creadoEn: string
  resueltoEn: string | null
  contacto: { id: string; nombre: string | null; telefono: string }
}

/** Respuesta de confirmar/rechazar: `avisado` es false si el cliente no recibió el aviso. */
export interface PedidoResuelto {
  id: string
  numero: number
  estado: EstadoPedido
  resueltaPor: string
  avisado: boolean
}

export type RolMensaje = 'cliente' | 'bot' | 'persona'

/** `GET /api/conversaciones`: ya viene ordenada (derivadas sin responder primero, después las más recientes). */
export interface ConversacionResumen {
  id: string
  nombre: string | null
  telefono: string
  derivada: boolean
  sinResponder: boolean
  dentroDeVentana24h: boolean
  ultimoMensaje: { rol: RolMensaje; tipo: string; texto: string | null; creadoEn: string }
}

/** `GET /api/conversaciones/{contactoId}`: mensajes en orden, del más viejo al más nuevo. */
export interface ConversacionDetalle {
  contacto: { id: string; nombre: string | null; telefono: string }
  derivada: boolean
  dentroDeVentana24h: boolean
  mensajes: { id: string; rol: RolMensaje; tipo: string; texto: string | null; creadoEn: string }[]
}
