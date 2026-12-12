import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, waitFor } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ErrorApi } from '@/api/cliente'
import type { Inicio as DatosInicio, PedidoDeTurno } from '@/api/tipos'
import { Inicio } from './Inicio'
import { Pedidos } from './Pedidos'

// Doble de la API como función común (no vi.fn): Vitest marca como fallo cualquier rechazo de un mock, y acá algunos son esperados.
type Doble = (ruta: string, opciones?: { cuerpo?: unknown }) => Promise<unknown>
let doble: Doble = async () => undefined
vi.mock('@/api/api', () => ({ pedir: (ruta: string, opciones?: { cuerpo?: unknown }) => doble(ruta, opciones) }))

const pedido = (id: string, numero: number, nombre: string): PedidoDeTurno => ({
  id,
  numero,
  fecha: '2026-03-14',
  hora: '21:30:00',
  detalle: { jugadores: 4, cancha: 'Cancha 2' },
  estado: 'pendiente',
  respuestaStaff: null,
  resueltaPor: null,
  creadoEn: '2026-03-10T12:00:00Z',
  resueltoEn: null,
  contacto: { id: `c${numero}`, nombre, telefono: '5491100000000' },
})

function mostrar(pantalla: React.ReactNode) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter>{pantalla}</MemoryRouter>
    </QueryClientProvider>,
  )
}

/** API doble: lista de pendientes y una respuesta para confirmar/rechazar. */
function apiDoble(pendientes: PedidoDeTurno[], resolver: (ruta: string, cuerpo: unknown) => unknown) {
  doble = async (ruta, opciones) => {
    if (ruta === '/api/solicitudes?estado=pendiente') return pendientes
    return resolver(ruta, opciones?.cuerpo)
  }
}

beforeEach(() => {
  doble = async () => undefined
})

describe('Pedidos', () => {
  it('muestra cliente, día, hora y detalle de cada pedido pendiente', async () => {
    apiDoble([pedido('p1', 7, 'Lucía Prueba')], () => ({}))
    mostrar(<Pedidos />)

    expect(await screen.findByText('Lucía Prueba')).toBeInTheDocument()
    expect(screen.getByText(/21:30/)).toBeInTheDocument()
    expect(screen.getByText('Jugadores: 4')).toBeInTheDocument()
    expect(screen.getByText('Cancha: Cancha 2')).toBeInTheDocument()
  })

  it('confirma con un mensaje opcional y muestra el resultado', async () => {
    const llamadas: [string, unknown][] = []
    apiDoble([pedido('p1', 7, 'Lucía Prueba')], (ruta, cuerpo) => {
      llamadas.push([ruta, cuerpo])
      return { id: 'p1', numero: 7, estado: 'confirmada', resueltaPor: 'Ana', avisado: true }
    })
    mostrar(<Pedidos />)

    await userEvent.type(await screen.findByLabelText(/Mensaje para Lucía Prueba/), '¿te sirve 21:30?')
    await userEvent.click(screen.getByRole('button', { name: /Confirmar pedido de Lucía Prueba/ }))

    expect(await screen.findByText('Pedido 7 confirmado.')).toBeInTheDocument()
    expect(llamadas).toEqual([['/api/solicitudes/p1/confirmar', { mensaje: '¿te sirve 21:30?' }]])
    expect(screen.queryByText(/no recibió el aviso/)).not.toBeInTheDocument()
  })

  it('rechaza sin mensaje (mensaje null)', async () => {
    const llamadas: [string, unknown][] = []
    apiDoble([pedido('p2', 8, 'Marcos Prueba')], (ruta, cuerpo) => {
      llamadas.push([ruta, cuerpo])
      return { id: 'p2', numero: 8, estado: 'rechazada', resueltaPor: 'Ana', avisado: true }
    })
    mostrar(<Pedidos />)

    await userEvent.click(await screen.findByRole('button', { name: /Rechazar pedido de Marcos Prueba/ }))

    expect(await screen.findByText('Pedido 8 rechazado.')).toBeInTheDocument()
    expect(llamadas).toEqual([['/api/solicitudes/p2/rechazar', { mensaje: null }]])
  })

  it('si el cliente no recibió el aviso (avisado: false) le dice al staff que le escriba', async () => {
    apiDoble([pedido('p1', 7, 'Lucía Prueba')], () => ({ id: 'p1', numero: 7, estado: 'confirmada', resueltaPor: 'Ana', avisado: false }))
    mostrar(<Pedidos />)

    await userEvent.click(await screen.findByRole('button', { name: /Confirmar pedido de Lucía Prueba/ }))

    expect(await screen.findByText('El cliente no recibió el aviso, escribile vos.')).toBeInTheDocument()
  })

  it('en un 409 muestra quién lo resolvió y deja de ofrecer acciones', async () => {
    apiDoble([pedido('p1', 7, 'Lucía Prueba')], () => {
      throw new ErrorApi(409, 'El pedido ya no está pendiente (está confirmada). Ya lo resolvió Beto.')
    })
    mostrar(<Pedidos />)

    await userEvent.click(await screen.findByRole('button', { name: /Confirmar pedido de Lucía Prueba/ }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Ya lo resolvió Beto.')
    expect(screen.queryByRole('button', { name: /Confirmar pedido/ })).not.toBeInTheDocument()
  })

  it('sin pendientes lo dice', async () => {
    apiDoble([], () => ({}))
    mostrar(<Pedidos />)
    expect(await screen.findByText('No hay pedidos pendientes.')).toBeInTheDocument()
  })

  it('si la lista falla muestra un error', async () => {
    doble = async () => {
      throw new ErrorApi(500, 'Algo salió mal.')
    }
    mostrar(<Pedidos />)
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('No pudimos cargar los pedidos'))
  })
})

describe('Inicio', () => {
  const datos = (padel: DatosInicio['semana']['padel']): DatosInicio => ({
    tipo: padel ? 'padel' : 'taller',
    pendientes: { pedidosDeTurno: 3, conversacionesSinResponder: 1 },
    semana: { conversacionesAtendidas: 25, pedidos: { creados: 9, confirmados: 5, rechazados: 2 }, padel },
  })

  it('muestra primero lo pendiente con su cantidad y los números de la semana (pádel)', async () => {
    doble = async () => datos({ turnosOfrecidos: 6, turnosTomados: 4 })
    mostrar(<Inicio />)

    expect(await screen.findByText('pedidos de turno pendientes')).toBeInTheDocument()
    expect(screen.getByText('conversación derivada sin responder')).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /pedidos de turno pendientes/ })).toHaveAttribute('href', '/pedidos')
    expect(screen.getByText('consultas atendidas por el asistente')).toBeInTheDocument()
    expect(screen.getByText('turnos liberados ocupados')).toBeInTheDocument()
  })

  it('en taller no muestra los números de pádel', async () => {
    doble = async () => datos(null)
    mostrar(<Inicio />)

    expect(await screen.findByText('pedidos de turno pendientes')).toBeInTheDocument()
    expect(screen.queryByText('turnos liberados ocupados')).not.toBeInTheDocument()
  })
})
