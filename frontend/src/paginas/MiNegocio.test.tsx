import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ErrorApi } from '@/api/cliente'
import type { MiembroDelEquipo, Negocio } from '@/api/tipos'
import { MiNegocio } from './MiNegocio'
import { formularioAInfo, infoAFormulario } from './infoNegocio'

type Opciones = { cuerpo?: unknown; metodo?: string }
type Doble = (ruta: string, opciones?: Opciones) => Promise<unknown>
let doble: Doble = async () => undefined
vi.mock('@/api/api', () => ({ pedir: (ruta: string, opciones?: Opciones) => doble(ruta, opciones) }))

// Datos inventados con el formato de 002.
const infoClub = {
  direccion: 'Av. Inventada 123',
  horario: { 'lun-vie': '08:00-24:00', 'sab-dom': '09:00-23:00' },
  duracion_turno_min: 90,
  canchas: ['Cancha 1', 'Cancha 2'],
  precios: [{ franja: 'lun-vie hasta 17', precio: 28000 }],
  clases: 'Clases martes y jueves.',
  otros: 'Vestuarios con ducha.',
  campo_desconocido: { se: 'conserva' },
}

const club = (info: Record<string, unknown> = infoClub): Negocio => ({ id: 'n1', nombre: 'Club de prueba', tipo: 'padel', zonaHoraria: 'America/Argentina/Buenos_Aires', info })
const equipo: MiembroDelEquipo[] = [
  { id: 's1', nombre: 'Ana Prueba', telefono: '5491100000001', rol: 'dueno', recibeAlertas: true },
  { id: 's2', nombre: 'Beto Prueba', telefono: '5491100000002', rol: 'staff', recibeAlertas: false },
]

function mostrar(pantalla: React.ReactNode) {
  render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}>{pantalla}</QueryClientProvider>)
}

function api(negocio: Negocio, guardado: unknown[] = []): Doble {
  return async (ruta, o) => {
    if (ruta === '/api/negocio' && o?.metodo === undefined) return negocio
    if (ruta === '/api/staff') return equipo
    if (ruta === '/api/negocio/info') {
      guardado.push(o?.cuerpo)
      return { info: o?.cuerpo }
    }
    throw new Error(`ruta inesperada ${ruta}`)
  }
}

beforeEach(() => {
  doble = async () => undefined
})

describe('Mi negocio (pantalla)', () => {
  it('el dueño cambia el horario y se manda el info completo, conservando lo que no se edita', async () => {
    const guardado: unknown[] = []
    doble = api(club(), guardado)
    mostrar(<MiNegocio tipo="padel" esDueno />)

    const cierra = await screen.findByLabelText('Lunes a viernes: cierra')
    expect(screen.getByLabelText('Lunes a viernes: abre')).toHaveValue('08:00')
    expect(cierra).toHaveValue('24:00')
    await userEvent.clear(cierra)
    await userEvent.type(cierra, '23:30')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    expect(await screen.findByRole('status')).toHaveTextContent('desde su próxima respuesta')
    expect(guardado).toEqual([{ ...infoClub, horario: { 'lun-vie': '08:00-23:30', 'sab-dom': '09:00-23:00' } }])
  })

  it('muestra el equipo con quién recibe alertas', async () => {
    doble = api(club())
    mostrar(<MiNegocio tipo="padel" esDueno />)

    expect(await screen.findByText('Recibe alertas por WhatsApp')).toBeInTheDocument()
    expect(screen.getByText('No recibe alertas')).toBeInTheDocument()
    expect(screen.getByText(/Beto Prueba/)).toBeInTheDocument()
  })

  it('el staff ve todo en solo lectura, sin botón de guardar', async () => {
    doble = api(club())
    mostrar(<MiNegocio tipo="padel" esDueno={false} />)

    expect(await screen.findByLabelText('Dirección')).toBeDisabled()
    expect(screen.getByLabelText('Lunes a viernes: abre')).toBeDisabled()
    expect(screen.queryByRole('button', { name: 'Guardar cambios' })).not.toBeInTheDocument()
    expect(screen.queryByRole('button', { name: 'Agregar cancha' })).not.toBeInTheDocument()
    expect(screen.getByText(/Solo el dueño puede cambiarlo/)).toBeInTheDocument()
  })

  it('un horario mal escrito no se manda y se explica', async () => {
    const guardado: unknown[] = []
    doble = api(club(), guardado)
    mostrar(<MiNegocio tipo="padel" esDueno />)

    const abre = await screen.findByLabelText('Sábado y domingo: abre')
    await userEvent.clear(abre)
    await userEvent.type(abre, '9 de la mañana')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Sábado y domingo: usá el formato HH:MM')
    expect(guardado).toEqual([])
  })

  it('si el servidor responde 403 se muestra el error', async () => {
    doble = async (ruta, o) => {
      if (ruta === '/api/negocio/info') throw new ErrorApi(403, 'Solo el dueño puede editar la información del negocio.')
      return api(club())(ruta, o)
    }
    mostrar(<MiNegocio tipo="padel" esDueno />)

    await userEvent.click(await screen.findByRole('button', { name: 'Guardar cambios' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('Solo el dueño puede editar')
  })

  it('agrega una cancha, un precio y una pregunta frecuente', async () => {
    const guardado: unknown[] = []
    doble = api(club(), guardado)
    mostrar(<MiNegocio tipo="padel" esDueno />)

    await userEvent.click(await screen.findByRole('button', { name: 'Agregar cancha' }))
    await userEvent.clear(screen.getByLabelText('Nombre de la cancha 3'))
    await userEvent.type(screen.getByLabelText('Nombre de la cancha 3'), 'Cancha Central')
    await userEvent.click(screen.getByRole('button', { name: 'Agregar precio' }))
    await userEvent.type(screen.getByLabelText('Franja del precio 2'), 'pico')
    await userEvent.type(screen.getByLabelText('Precio 2 en pesos'), '40000')
    await userEvent.click(screen.getByRole('button', { name: 'Agregar pregunta' }))
    await userEvent.type(screen.getByLabelText('Pregunta 1'), '¿Hay estacionamiento?')
    await userEvent.type(screen.getByLabelText('Respuesta 1'), 'Sí, gratuito.')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    await screen.findByRole('status')
    expect(guardado).toEqual([
      {
        ...infoClub,
        canchas: ['Cancha 1', 'Cancha 2', 'Cancha Central'],
        precios: [{ franja: 'lun-vie hasta 17', precio: 28000 }, { franja: 'pico', precio: 40000 }],
        preguntas_frecuentes: [{ p: '¿Hay estacionamiento?', r: 'Sí, gratuito.' }],
      },
    ])
  })

  it('el taller no ve canchas ni precios y puede cargar servicios como dato de texto', async () => {
    const guardado: unknown[] = []
    doble = api({ ...club({ direccion: 'Calle Inventada 9', servicios: 'Mecánica ligera' }), tipo: 'taller' }, guardado)
    mostrar(<MiNegocio tipo="taller" esDueno />)

    await screen.findByLabelText('Dirección')
    expect(screen.queryByText('Canchas y turnos')).not.toBeInTheDocument()
    const servicios = screen.getByLabelText('Texto del dato Servicios')
    expect(servicios).toHaveValue('Mecánica ligera')
    await userEvent.type(servicios, ' y frenos')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar cambios' }))

    await screen.findByRole('status')
    expect(guardado).toEqual([{ direccion: 'Calle Inventada 9', servicios: 'Mecánica ligera y frenos' }])
  })
})

describe('infoNegocio (formato de 002)', () => {
  const formulario = () => infoAFormulario(infoClub, 'padel')

  it('sin cambios devuelve el mismo info', () => {
    expect(formularioAInfo(infoClub, formulario(), 'padel')).toEqual({ info: infoClub })
  })

  it('la duración tiene que ser un número de minutos razonable', () => {
    expect(formularioAInfo(infoClub, { ...formulario(), duracion: '' }, 'padel')).toHaveProperty('error')
    expect(formularioAInfo(infoClub, { ...formulario(), duracion: '5' }, 'padel')).toHaveProperty('error')
    expect(formularioAInfo(infoClub, { ...formulario(), duracion: '60' }, 'padel')).toHaveProperty('info.duracion_turno_min', 60)
  })

  it('rechaza cierre antes de la apertura, horas imposibles, canchas repetidas y precios sin número', () => {
    const f = formulario()
    expect(formularioAInfo(infoClub, { ...f, lunVie: { ...f.lunVie, abre: '20:00', cierra: '10:00' } }, 'padel')).toHaveProperty('error')
    expect(formularioAInfo(infoClub, { ...f, lunVie: { ...f.lunVie, abre: '24:00', cierra: '24:00' } }, 'padel')).toHaveProperty('error')
    expect(formularioAInfo(infoClub, { ...f, lunVie: { ...f.lunVie, abre: '25:00' } }, 'padel')).toHaveProperty('error')
    expect(formularioAInfo(infoClub, { ...f, canchas: ['Cancha 1', 'cancha 1'] }, 'padel')).toHaveProperty('error')
    expect(formularioAInfo(infoClub, { ...f, precios: [{ franja: 'pico', precio: 'caro' }] }, 'padel')).toHaveProperty('error')
  })

  it('un horario con texto libre se conserva si no se toca', () => {
    const original = { horario: { 'lun-vie': 'de 8 a 23' } }
    const f = infoAFormulario(original, 'taller')
    expect(f.lunVie.sinEntender).toBe('de 8 a 23')
    expect(formularioAInfo(original, f, 'taller')).toEqual({ info: original })
  })

  it('no pasa de 20000 caracteres', () => {
    const f = { ...formulario(), otros: 'x'.repeat(20_001) }
    expect(formularioAInfo(infoClub, f, 'padel')).toHaveProperty('error')
  })
})
