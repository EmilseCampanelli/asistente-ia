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

export type EstadoTurnoLiberado = 'borrador' | 'ofrecido' | 'tomado' | 'vencido' | 'cancelado'

/** `GET /api/padel/turnos-liberados`. `fecha` es AAAA-MM-DD y `hora` HH:mm:ss; `tomadoPor` es el nombre (o teléfono) de quien lo tomó. */
export interface TurnoLiberado {
  id: string
  numero: number
  cancha: string
  fecha: string
  hora: string
  estado: EstadoTurnoLiberado
  venceEn: string
  tomadoPor: string | null
  ofertas: number
}

/** `POST /api/padel/turnos-liberados/candidatos`: no crea nada. */
export interface Candidatos {
  candidatos: number
  seEnviarian: number
  tope: number
}

/** `POST /api/padel/turnos-liberados`. */
export interface TurnoCreado {
  id: string
  numero: number
  estado: EstadoTurnoLiberado
  enviados: number
}

/** Día 0 = domingo a 6 = sábado; horas HH:mm. */
export interface FranjaPreferencia {
  dia: number
  desde: string
  hasta: string
}

/** `GET /api/padel/jugadores`. El consentimiento (`aceptaAvisos`, `bajaEn`) solo se muestra: lo da el jugador por WhatsApp. */
export interface Jugador {
  id: string
  nombre: string | null
  telefono: string
  aceptaAvisos: boolean
  aceptaAvisosEn: string | null
  bajaEn: string | null
  recibeAvisos: boolean
  preferencias: FranjaPreferencia[]
}

export interface ResultadoImportacion {
  creados: number
  yaExistian: number
  rechazadas: { fila: number; motivo: string }[]
}

/** `GET /api/negocio`. `info` es el JSON que lee el asistente en cada respuesta. */
export interface Negocio {
  id: string
  nombre: string
  tipo: TipoNegocio
  zonaHoraria: string
  info: Record<string, unknown>
}

/** `GET /api/staff`. */
export interface MiembroDelEquipo {
  id: string
  nombre: string
  telefono: string
  rol: Rol
  recibeAlertas: boolean
}

export type EstadoVehiculo = 'recibido' | 'en_diagnostico' | 'esperando_repuesto' | 'en_reparacion' | 'listo' | 'entregado'

/** `GET /api/taller/vehiculos`. `orden` es la orden abierta (null si no hay); `avisadoEn` es null si el cliente no recibió el aviso del estado actual. */
export interface Vehiculo {
  id: string
  patente: string
  marca: string | null
  modelo: string | null
  anio: number | null
  km: number | null
  ultimoService: string | null
  intervaloMeses: number
  cliente: { id: string; nombre: string | null; telefono: string }
  orden: { id: string; estado: EstadoVehiculo; avisadoEn: string | null; creadoEn: string; actualizadoEn: string } | null
}

/** `PUT /api/taller/vehiculos/{id}/estado`: `avisado` es false si el cliente no recibió el aviso (o si el estado ya era ese). */
export interface EstadoCambiado {
  vehiculoId: string
  estado: EstadoVehiculo
  cambio: boolean
  avisado: boolean
  avisadoEn?: string | null
}

export type Urgencia = 'alta' | 'media' | 'baja'

/** `GET /api/taller/diagnosticos`: más recientes primero (el panel destaca las de urgencia alta). */
export interface DiagnosticoTaller {
  id: string
  sintomas: string
  causasPosibles: string[]
  urgencia: Urgencia
  resumen: string
  correccionMecanico: string | null
  creadoEn: string
  cliente: { id: string; nombre: string | null; telefono: string }
  vehiculo: { id: string; patente: string; marca: string | null; modelo: string | null } | null
}
