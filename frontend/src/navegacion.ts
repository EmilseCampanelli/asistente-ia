import type { TipoNegocio } from '@/api/tipos'

export interface Seccion {
  ruta: string
  titulo: string
  solo?: TipoNegocio
}

const inicio: Seccion = { ruta: '/', titulo: 'Inicio' }
const pedidos: Seccion = { ruta: '/pedidos', titulo: 'Pedidos' }
const conversaciones: Seccion = { ruta: '/conversaciones', titulo: 'Conversaciones' }
const turnosLibres: Seccion = { ruta: '/turnos-libres', titulo: 'Turnos libres', solo: 'padel' }
const vehiculos: Seccion = { ruta: '/vehiculos', titulo: 'Vehículos', solo: 'taller' }
const jugadores: Seccion = { ruta: '/jugadores', titulo: 'Jugadores', solo: 'padel' }
const diagnosticos: Seccion = { ruta: '/diagnosticos', titulo: 'Diagnósticos', solo: 'taller' }
const miNegocio: Seccion = { ruta: '/mi-negocio', titulo: 'Mi negocio' }

/** Las que van en la barra inferior (sin "Más"). */
export function seccionesPrincipales(tipo: TipoNegocio): Seccion[] {
  return [inicio, pedidos, conversaciones, tipo === 'padel' ? turnosLibres : vehiculos]
}

/** Las que se abren desde "Más" (sin "Salir", que es una acción). */
export function seccionesMas(tipo: TipoNegocio): Seccion[] {
  return [tipo === 'padel' ? jugadores : diagnosticos, miNegocio]
}

export function seccionesDelRubro(tipo: TipoNegocio): Seccion[] {
  return [...seccionesPrincipales(tipo), ...seccionesMas(tipo)]
}
