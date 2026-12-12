import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ErrorApi } from '@/api/cliente'
import type { Jugador, TurnoLiberado } from '@/api/tipos'
import { Jugadores } from './Jugadores'
import { TurnosLibres } from './TurnosLibres'

type Opciones = { cuerpo?: unknown; metodo?: string }
type Doble = (ruta: string, opciones?: Opciones) => Promise<unknown>
let doble: Doble = async () => undefined
vi.mock('@/api/api', () => ({ pedir: (ruta: string, opciones?: Opciones) => doble(ruta, opciones) }))

function mostrar(pantalla: React.ReactNode) {
  render(
    <QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>
      <MemoryRouter>{pantalla}</MemoryRouter>
    </QueryClientProvider>,
  )
}

beforeEach(() => {
  doble = async () => undefined
})

const turno = (parcial: Partial<TurnoLiberado>): TurnoLiberado => ({
  id: 't1',
  numero: 3,
  cancha: 'Cancha 2',
  fecha: '2030-03-14',
  hora: '21:30:00',
  estado: 'ofrecido',
  venceEn: '2030-03-14T23:00:00Z',
  tomadoPor: null,
  ofertas: 5,
  ...parcial,
})

async function cargarTurno() {
  await userEvent.type(await screen.findByLabelText('Cancha'), 'Cancha 2')
  await userEvent.type(screen.getByLabelText('Día'), '2030-03-14')
  await userEvent.type(screen.getByLabelText('Hora'), '21:30')
}

describe('Turnos libres', () => {
  it('muestra el estado de cada turno, incluido quién lo tomó', async () => {
    doble = async () => [turno({}), turno({ id: 't2', numero: 4, estado: 'tomado', tomadoPor: 'Lucía Prueba' }), turno({ id: 't3', numero: 5, estado: 'cancelado' })]
    mostrar(<TurnosLibres />)

    expect(await screen.findByText('Ofrecido')).toBeInTheDocument()
    expect(screen.getByText('Tomado por Lucía Prueba')).toBeInTheDocument()
    expect(screen.getByText('Cancelado')).toBeInTheDocument()
    // Solo el ofrecido se puede cancelar.
    expect(screen.getAllByRole('button', { name: /Cancelar turno/ })).toHaveLength(1)
  })

  it('muestra los candidatos antes de avisar y no crea nada hasta tocar Avisar', async () => {
    const llamadas: [string, unknown][] = []
    doble = async (ruta, o) => {
      if (ruta === '/api/padel/turnos-liberados' && o?.cuerpo === undefined) return []
      llamadas.push([ruta, o?.cuerpo])
      if (ruta.endsWith('/candidatos')) return { candidatos: 8, seEnviarian: 5, tope: 5 }
      return { id: 't9', numero: 9, estado: 'ofrecido', enviados: 5 }
    }
    mostrar(<TurnosLibres />)
    await cargarTurno()

    expect(screen.getByRole('button', { name: 'Avisar' })).toBeDisabled()
    await userEvent.click(screen.getByRole('button', { name: 'Ver jugadores' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Van a recibir el aviso 5 jugadores (de 8 posibles; el máximo por turno es 5).')
    const cuerpo = { cancha: 'Cancha 2', fecha: '2030-03-14', hora: '21:30' }
    expect(llamadas).toEqual([['/api/padel/turnos-liberados/candidatos', cuerpo]])

    await userEvent.click(screen.getByRole('button', { name: 'Avisar' }))
    expect(await screen.findByText('Turno 9 ofrecido a 5 jugadores.')).toBeInTheDocument()
    expect(llamadas[1]).toEqual(['/api/padel/turnos-liberados', cuerpo])
  })

  it('si cambia un dato después de ver los jugadores hay que volver a verlos', async () => {
    doble = async (_r, o) => (o?.cuerpo === undefined ? [] : { candidatos: 2, seEnviarian: 2, tope: 5 })
    mostrar(<TurnosLibres />)
    await cargarTurno()
    await userEvent.click(screen.getByRole('button', { name: 'Ver jugadores' }))
    expect(await screen.findByRole('status')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Avisar' })).toBeEnabled()

    await userEvent.type(screen.getByLabelText('Cancha'), ' B')

    expect(screen.queryByRole('status')).not.toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Avisar' })).toBeDisabled()
  })

  it('sin jugadores para avisar no deja avisar', async () => {
    doble = async (_r, o) => (o?.cuerpo === undefined ? [] : { candidatos: 0, seEnviarian: 0, tope: 5 })
    mostrar(<TurnosLibres />)
    await cargarTurno()
    await userEvent.click(screen.getByRole('button', { name: 'Ver jugadores' }))

    expect(await screen.findByRole('status')).toHaveTextContent('No hay jugadores para avisar en ese horario.')
    expect(screen.getByRole('button', { name: 'Avisar' })).toBeDisabled()
  })

  it('muestra el error del servidor (por ejemplo, cancha inexistente)', async () => {
    doble = async (_r, o) => {
      if (o?.cuerpo === undefined) return []
      throw new ErrorApi(400, 'Esa cancha no figura en el club.')
    }
    mostrar(<TurnosLibres />)
    await cargarTurno()
    await userEvent.click(screen.getByRole('button', { name: 'Ver jugadores' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Esa cancha no figura en el club.')
  })

  it('cancela un turno ofrecido', async () => {
    const llamadas: string[] = []
    doble = async (ruta, o) => {
      if (o?.cuerpo === undefined) return [turno({})]
      llamadas.push(ruta)
      return { id: 't1', estado: 'cancelado' }
    }
    mostrar(<TurnosLibres />)

    await userEvent.click(await screen.findByRole('button', { name: 'Cancelar turno 3' }))

    expect(llamadas).toEqual(['/api/padel/turnos-liberados/t1/cancelar'])
  })
})

const jugador = (parcial: Partial<Jugador>): Jugador => ({
  id: 'j1',
  nombre: 'Marcos Prueba',
  telefono: '5491100000001',
  aceptaAvisos: true,
  aceptaAvisosEn: '2030-01-01T10:00:00Z',
  bajaEn: null,
  recibeAvisos: true,
  preferencias: [{ dia: 1, desde: '18:00', hasta: '21:00' }],
  ...parcial,
})

describe('Jugadores', () => {
  it('muestra si recibe avisos y sus franjas, sin permitir editar el consentimiento', async () => {
    doble = async () => [
      jugador({}),
      jugador({ id: 'j2', nombre: 'Ana Prueba', aceptaAvisos: false, recibeAvisos: false, preferencias: [] }),
      jugador({ id: 'j3', nombre: 'Beto Prueba', bajaEn: '2030-02-01T10:00:00Z', recibeAvisos: false }),
    ]
    mostrar(<Jugadores />)

    expect(await screen.findByText('Recibe avisos')).toBeInTheDocument()
    expect(screen.getAllByText('Lunes 18:00 a 21:00', { selector: 'li' })).toHaveLength(2)
    expect(screen.getByText('Sin consentimiento: no recibe avisos')).toBeInTheDocument()
    expect(screen.getByText('Se dio de baja: no recibe avisos')).toBeInTheDocument()
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument()
  })

  it('edita las franjas y las guarda con PUT', async () => {
    const llamadas: [string, Opciones | undefined][] = []
    doble = async (ruta, o) => {
      if (o === undefined) return [jugador({})]
      llamadas.push([ruta, o])
      return { id: 'j1', franjas: 2 }
    }
    mostrar(<Jugadores />)

    await userEvent.click(await screen.findByRole('button', { name: 'Editar franjas de Marcos Prueba' }))
    await userEvent.click(screen.getByRole('button', { name: 'Agregar franja' }))
    await userEvent.selectOptions(screen.getByLabelText('Día de la franja 2 de Marcos Prueba'), 'Sábado')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar franjas de Marcos Prueba' }))

    await vi.waitFor(() => expect(llamadas).toHaveLength(1))
    expect(llamadas[0]).toEqual([
      '/api/padel/jugadores/j1/preferencias',
      {
        metodo: 'PUT',
        cuerpo: {
          franjas: [
            { dia: 1, desde: '18:00', hasta: '21:00' },
            { dia: 6, desde: '18:00', hasta: '22:00' },
          ],
        },
      },
    ])
  })

  it('muestra el error de validación del servidor y deja seguir editando', async () => {
    doble = async (_r, o) => {
      if (o === undefined) return [jugador({})]
      throw new ErrorApi(400, 'La hora de inicio tiene que ser anterior a la de fin.')
    }
    mostrar(<Jugadores />)

    await userEvent.click(await screen.findByRole('button', { name: 'Editar franjas de Marcos Prueba' }))
    await userEvent.click(screen.getByRole('button', { name: 'Guardar franjas de Marcos Prueba' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('La hora de inicio tiene que ser anterior a la de fin.')
    expect(screen.getByRole('button', { name: 'Guardar franjas de Marcos Prueba' })).toBeInTheDocument()
  })

  it('importa un CSV como texto, muestra el resumen con filas rechazadas y refresca la lista', async () => {
    const llamadas: [string, Opciones | undefined][] = []
    let listas = 0
    doble = async (r, o) => {
      llamadas.push([r, o])
      if (r === '/api/contactos/importar') {
        return { creados: 2, yaExistian: 1, rechazadas: [{ fila: 4, motivo: 'Sin consentimiento: acepta_avisos tiene que decir si.' }] }
      }
      listas++
      return []
    }
    mostrar(<Jugadores />)

    const csv = 'telefono,nombre,acepta_avisos\n5491100000001,Ana Prueba,si'
    await userEvent.upload(await screen.findByLabelText('Archivo CSV de jugadores'), new File([csv], 'jugadores.csv', { type: 'text/csv' }))

    expect(await screen.findByText(/Creados: 2\. Ya existían: 1\. Rechazadas: 1\./)).toBeInTheDocument()
    expect(screen.getByText(/Fila 4: Sin consentimiento/)).toBeInTheDocument()
    expect(screen.getAllByText(/no reciben avisos hasta aceptar por WhatsApp|hasta que acepten por WhatsApp/).length).toBeGreaterThan(0)
    expect(llamadas.find(([r]) => r === '/api/contactos/importar')?.[1]).toEqual({ cuerpo: csv, tipoContenido: 'text/csv' })
    await vi.waitFor(() => expect(listas).toBeGreaterThan(1))
  })

  it('si la API rechaza el archivo muestra el motivo', async () => {
    doble = async (r) => {
      if (r === '/api/contactos/importar') throw new ErrorApi(400, 'Falta la columna acepta_avisos.')
      return []
    }
    mostrar(<Jugadores />)

    await userEvent.upload(await screen.findByLabelText('Archivo CSV de jugadores'), new File(['telefono\n5491100000001'], 'j.csv', { type: 'text/csv' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Falta la columna acepta_avisos.')
  })
})
