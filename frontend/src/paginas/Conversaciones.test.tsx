import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter, Route, Routes } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ErrorApi } from '@/api/cliente'
import type { ConversacionDetalle, ConversacionResumen } from '@/api/tipos'
import { Conversacion } from './Conversacion'
import { Conversaciones } from './Conversaciones'

type Doble = (ruta: string, opciones?: { cuerpo?: unknown; metodo?: string }) => Promise<unknown>
let doble: Doble = async () => undefined
vi.mock('@/api/api', () => ({ pedir: (ruta: string, opciones?: { cuerpo?: unknown; metodo?: string }) => doble(ruta, opciones) }))

const resumen = (id: string, nombre: string, sinResponder: boolean, derivada = sinResponder): ConversacionResumen => ({
  id,
  nombre,
  telefono: '5491100000000',
  derivada,
  sinResponder,
  dentroDeVentana24h: true,
  ultimoMensaje: { rol: 'cliente', tipo: 'texto', texto: `Hola soy ${nombre}`, creadoEn: '2026-03-10T12:00:00Z' },
})

const detalle = (dentro: boolean, derivada = true): ConversacionDetalle => ({
  contacto: { id: 'c1', nombre: 'Lucía Prueba', telefono: '5491100000000' },
  derivada,
  dentroDeVentana24h: dentro,
  mensajes: [
    { id: 'm1', rol: 'cliente', tipo: 'texto', texto: 'Quiero hablar con alguien', creadoEn: '2026-03-10T12:00:00Z' },
    { id: 'm2', rol: 'bot', tipo: 'texto', texto: 'Te derivo con el equipo', creadoEn: '2026-03-10T12:01:00Z' },
    { id: 'm3', rol: 'persona', tipo: 'texto', texto: 'Hola, ¿en qué te ayudo?', creadoEn: '2026-03-10T12:05:00Z' },
  ],
})

function mostrar(pantalla: 'lista' | 'detalle') {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter initialEntries={[pantalla === 'lista' ? '/conversaciones' : '/conversaciones/c1']}>
        <Routes>
          <Route path="/conversaciones" element={<Conversaciones />} />
          <Route path="/conversaciones/:contactoId" element={<Conversacion />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  doble = async () => undefined
})

describe('Conversaciones (lista)', () => {
  it('muestra las conversaciones en el orden de la API, con la marca de sin responder y enlace al detalle', async () => {
    doble = async () => [resumen('c1', 'Lucía Prueba', true), resumen('c2', 'Marcos Prueba', false)]
    mostrar('lista')

    const enlaces = await screen.findAllByRole('link')
    expect(enlaces.map((e) => e.getAttribute('aria-label'))).toEqual([
      'Abrir conversación con Lucía Prueba',
      'Abrir conversación con Marcos Prueba',
    ])
    expect(enlaces[0]).toHaveAttribute('href', '/conversaciones/c1')
    expect(screen.getAllByText('Sin responder')).toHaveLength(1)
  })

  it('sin conversaciones lo dice', async () => {
    doble = async () => []
    mostrar('lista')
    expect(await screen.findByText('Todavía no hay conversaciones.')).toBeInTheDocument()
  })
})

describe('Conversación (detalle)', () => {
  it('muestra los mensajes en orden con quién los escribió', async () => {
    doble = async () => detalle(true)
    mostrar('detalle')

    const items = await screen.findAllByRole('listitem')
    expect(items.map((i) => i.textContent)).toEqual([
      'ClienteQuiero hablar con alguien',
      'AsistenteTe derivo con el equipo',
      'EquipoHola, ¿en qué te ayudo?',
    ])
  })

  it('dentro de las 24 h responde y limpia el cuadro', async () => {
    const llamadas: [string, unknown][] = []
    doble = async (ruta, opciones) => {
      if (opciones?.cuerpo !== undefined) {
        llamadas.push([ruta, opciones.cuerpo])
        return { enviado: true }
      }
      return detalle(true)
    }
    mostrar('detalle')

    const cuadro = await screen.findByLabelText('Mensaje para Lucía Prueba')
    await userEvent.type(cuadro, '  Te espero a las 21  ')
    await userEvent.click(screen.getByRole('button', { name: 'Enviar' }))

    await vi.waitFor(() => expect(cuadro).toHaveValue(''))
    expect(llamadas).toEqual([['/api/conversaciones/c1/responder', { texto: 'Te espero a las 21' }]])
  })

  it('fuera de las 24 h explica y no ofrece enviar', async () => {
    doble = async () => detalle(false)
    mostrar('detalle')

    expect(await screen.findByRole('note')).toHaveTextContent('Pasaron más de 24 horas')
    expect(screen.queryByRole('button', { name: 'Enviar' })).not.toBeInTheDocument()
    expect(screen.queryByLabelText(/Mensaje para/)).not.toBeInTheDocument()
  })

  it('si la API responde 422 al enviar, muestra la explicación y deja de ofrecer enviar', async () => {
    doble = async (_ruta, opciones) => {
      if (opciones?.cuerpo !== undefined) throw new ErrorApi(422, 'Pasaron más de 24 horas desde el último mensaje del cliente.')
      return detalle(true)
    }
    mostrar('detalle')

    await userEvent.type(await screen.findByLabelText('Mensaje para Lucía Prueba'), 'Hola')
    await userEvent.click(screen.getByRole('button', { name: 'Enviar' }))

    expect(await screen.findByRole('note')).toHaveTextContent('Pasaron más de 24 horas')
    expect(screen.queryByRole('button', { name: 'Enviar' })).not.toBeInTheDocument()
  })

  it('devuelve al asistente una conversación derivada', async () => {
    let derivada = true
    const llamadas: string[] = []
    doble = async (ruta, opciones) => {
      if (opciones?.metodo === 'POST') {
        llamadas.push(ruta)
        derivada = false
        return { derivada: false }
      }
      return detalle(true, derivada)
    }
    mostrar('detalle')

    await userEvent.click(await screen.findByRole('button', { name: 'Devolver al asistente' }))

    expect(await screen.findByRole('status')).toHaveTextContent('el asistente vuelve a atender')
    expect(llamadas).toEqual(['/api/conversaciones/c1/devolver-al-asistente'])
    expect(screen.queryByRole('button', { name: 'Devolver al asistente' })).not.toBeInTheDocument()
  })

  it('si no está derivada no ofrece devolver al asistente', async () => {
    doble = async () => detalle(true, false)
    mostrar('detalle')
    await screen.findByText('Quiero hablar con alguien')
    expect(screen.queryByRole('button', { name: 'Devolver al asistente' })).not.toBeInTheDocument()
  })
})
