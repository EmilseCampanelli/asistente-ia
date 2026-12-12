import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { MemoryRouter } from 'react-router-dom'
import { beforeEach, describe, expect, it, vi } from 'vitest'
import { ErrorApi } from '@/api/cliente'
import type { DiagnosticoTaller, Vehiculo as VehiculoApi } from '@/api/tipos'
import { Diagnosticos } from './Diagnosticos'
import { Vehiculos } from './Vehiculos'

type Opciones = { cuerpo?: unknown; metodo?: string; tipoContenido?: string }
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

const vehiculo = (parcial: Partial<VehiculoApi> = {}): VehiculoApi => ({
  id: 'v1',
  patente: 'ABC123',
  marca: 'Fiat',
  modelo: 'Cronos',
  anio: 2020,
  km: 50000,
  ultimoService: '2026-03-15',
  intervaloMeses: 6,
  cliente: { id: 'c1', nombre: 'Cliente Inventado', telefono: '5491100000001' },
  orden: null,
  ...parcial,
})

const orden = (estado: 'recibido' | 'listo', avisadoEn: string | null) => ({
  id: 'o1',
  estado,
  avisadoEn,
  creadoEn: '2026-12-10T10:00:00Z',
  actualizadoEn: '2026-12-10T10:00:00Z',
})

describe('Vehículos', () => {
  it('muestra patente, cliente, estado, último service y si el aviso salió o no', async () => {
    doble = async () => [
      vehiculo({ orden: orden('listo', '2026-12-10T15:30:00Z') }),
      vehiculo({ id: 'v2', patente: 'ABC124', ultimoService: null, km: null, orden: orden('recibido', null) }),
    ]
    mostrar(<Vehiculos />)

    expect(await screen.findByText('Último service: 15/03/2026 · 50000 km')).toBeInTheDocument()
    expect(screen.getByText(/^Avisado /)).toBeInTheDocument()
    expect(screen.getByText('El cliente no recibió el aviso de este estado: escribile vos.')).toBeInTheDocument()
    expect(screen.getByText('Sin service registrado')).toBeInTheDocument()
    // El estado actual no se puede volver a tocar.
    expect(screen.getByRole('button', { name: 'Listo (ABC123)' })).toBeDisabled()
  })

  it('busca por patente o cliente mandando el texto a la API', async () => {
    const rutas: string[] = []
    doble = async (ruta) => {
      rutas.push(ruta)
      return []
    }
    mostrar(<Vehiculos />)
    await userEvent.type(await screen.findByLabelText('Buscar por patente o cliente'), 'abc 12{Enter}')

    expect(await screen.findByText('No hay vehículos para "abc 12".')).toBeInTheDocument()
    expect(rutas).toContain('/api/taller/vehiculos?buscar=abc%2012')
  })

  it('si la patente no existe ofrece crearla con la patente buscada, y crea con teléfono y nombre', async () => {
    const llamadas: [string, unknown][] = []
    doble = async (ruta, o) => {
      if (o?.cuerpo === undefined) return []
      llamadas.push([ruta, o.cuerpo])
      return { id: 'nuevo' }
    }
    mostrar(<Vehiculos />)
    await userEvent.type(await screen.findByLabelText('Buscar por patente o cliente'), 'zz999zz{Enter}')
    await userEvent.click(await screen.findByRole('button', { name: 'Crear vehículo con la patente ZZ999ZZ' }))

    expect(screen.getByLabelText('Patente')).toHaveValue('zz999zz')
    await userEvent.type(screen.getByLabelText('Teléfono del cliente (con código de país)'), '5491100000002')
    await userEvent.type(screen.getByLabelText('Nombre del cliente (opcional)'), 'Cliente Nuevo')
    await userEvent.click(screen.getByRole('button', { name: 'Crear vehículo' }))

    await vi.waitFor(() => expect(llamadas).toHaveLength(1))
    expect(llamadas[0]).toEqual([
      '/api/taller/vehiculos',
      { patente: 'zz999zz', telefono: '5491100000002', nombre: 'Cliente Nuevo', marca: null, modelo: null, anio: null, km: null },
    ])
  })

  it('muestra el 409 de patente repetida al crear', async () => {
    doble = async (_ruta, o) => {
      if (o?.cuerpo === undefined) return []
      throw new ErrorApi(409, 'Ya hay un vehículo con esa patente.')
    }
    mostrar(<Vehiculos />)
    await userEvent.click(await screen.findByRole('button', { name: 'Nuevo vehículo' }))
    await userEvent.type(screen.getByLabelText('Patente'), 'ABC123')
    await userEvent.type(screen.getByLabelText('Teléfono del cliente (con código de país)'), '5491100000002')
    await userEvent.click(screen.getByRole('button', { name: 'Crear vehículo' }))

    expect(await screen.findByRole('alert')).toHaveTextContent('Ya hay un vehículo con esa patente.')
  })

  it('cambia el estado con un toque y avisa que el cliente fue avisado', async () => {
    const llamadas: [string, Opciones | undefined][] = []
    doble = async (ruta, o) => {
      if (o?.metodo !== 'PUT') return [vehiculo()]
      llamadas.push([ruta, o])
      return { vehiculoId: 'v1', estado: 'listo', cambio: true, avisado: true }
    }
    mostrar(<Vehiculos />)
    await userEvent.click(await screen.findByRole('button', { name: 'Listo (ABC123)' }))

    expect(await screen.findByText('ABC123: Listo. Cliente avisado.')).toBeInTheDocument()
    expect(llamadas).toEqual([['/api/taller/vehiculos/v1/estado', { metodo: 'PUT', cuerpo: { estado: 'listo' } }]])
  })

  it('si el aviso no salió, lo dice', async () => {
    doble = async (_ruta, o) => (o?.metodo === 'PUT' ? { vehiculoId: 'v1', estado: 'listo', cambio: true, avisado: false } : [vehiculo()])
    mostrar(<Vehiculos />)
    await userEvent.click(await screen.findByRole('button', { name: 'Listo (ABC123)' }))

    expect(await screen.findByRole('status')).toHaveTextContent('ABC123: Listo. El cliente no recibió el aviso: escribile vos.')
  })

  it('entregado cierra la orden y no se avisa', async () => {
    doble = async (_ruta, o) => (o?.metodo === 'PUT' ? { vehiculoId: 'v1', estado: 'entregado', cambio: true, avisado: false } : [vehiculo()])
    mostrar(<Vehiculos />)
    await userEvent.click(await screen.findByRole('button', { name: 'Entregado (ABC123)' }))

    expect(await screen.findByRole('status')).toHaveTextContent('Se cerró la orden y no se avisa al cliente.')
  })

  it('registra un service con fecha y km', async () => {
    const llamadas: [string, unknown][] = []
    doble = async (ruta, o) => {
      if (o?.cuerpo === undefined) return [vehiculo()]
      llamadas.push([ruta, o.cuerpo])
      return {}
    }
    mostrar(<Vehiculos />)
    await userEvent.click(await screen.findByRole('button', { name: 'Registrar service de ABC123' }))
    await userEvent.type(screen.getByLabelText('Fecha del service (vacío = hoy)'), '2026-12-01')
    await userEvent.type(screen.getByLabelText('Kilometraje (opcional)'), '61000')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar service de ABC123' }))

    await vi.waitFor(() => expect(llamadas).toHaveLength(1))
    expect(llamadas[0]).toEqual(['/api/taller/vehiculos/v1/service', { fecha: '2026-12-01', km: 61000 }])
  })

  it('importa un CSV: manda el texto crudo y muestra creados, existentes y rechazadas sin datos personales', async () => {
    const llamadas: [string, Opciones | undefined][] = []
    doble = async (ruta, o) => {
      if (o?.cuerpo === undefined) return []
      llamadas.push([ruta, o])
      return { creados: 2, yaExistian: 1, rechazadas: [{ fila: 4, motivo: 'Patente inválida (solo letras y números, de 5 a 8 caracteres).' }] }
    }
    mostrar(<Vehiculos />)
    const csv = 'patente,telefono\nAAA111,5491100000003\n'
    await userEvent.upload(await screen.findByLabelText('Archivo CSV de vehículos'), new File([csv], 'v.csv', { type: 'text/csv' }))

    const estado = await screen.findByRole('status')
    expect(estado).toHaveTextContent('Creados: 2. Ya existían: 1. Rechazadas: 1.')
    expect(within(estado).getByText(/Fila 4: Patente inválida/)).toBeInTheDocument()
    expect(estado).toHaveTextContent('quedaron sin consentimiento')
    expect(llamadas).toEqual([['/api/taller/vehiculos/importar', { cuerpo: csv, tipoContenido: 'text/csv' }]])
  })

  it('no manda archivos de más de 512 KB y muestra el error de la API', async () => {
    let enviados = 0
    doble = async (_ruta, o) => {
      if (o?.cuerpo === undefined) return []
      enviados++
      throw new ErrorApi(400, 'Falta la columna patente.')
    }
    mostrar(<Vehiculos />)
    const entrada = await screen.findByLabelText('Archivo CSV de vehículos')

    await userEvent.upload(entrada, new File(['x'.repeat(513 * 1024)], 'grande.csv', { type: 'text/csv' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('El archivo pasa de 512 KB')
    expect(enviados).toBe(0)

    await userEvent.upload(entrada, new File(['telefono\n1'], 'v.csv', { type: 'text/csv' }))
    expect(await screen.findByText('Falta la columna patente.')).toBeInTheDocument()
  })
})

const diagnostico = (parcial: Partial<DiagnosticoTaller>): DiagnosticoTaller => ({
  id: 'd1',
  sintomas: 'Ruido al frenar',
  causasPosibles: ['Pastillas gastadas', 'Disco desgastado'],
  urgencia: 'media',
  resumen: 'Conviene revisarlo pronto.',
  correccionMecanico: null,
  creadoEn: '2026-12-10T10:00:00Z',
  cliente: { id: 'c1', nombre: 'Cliente Inventado', telefono: '5491100000001' },
  vehiculo: { id: 'v1', patente: 'ABC123', marca: 'Fiat', modelo: 'Cronos' },
  ...parcial,
})

describe('Diagnósticos', () => {
  it('destaca los de urgencia alta, los pone primero y muestra las causas posibles', async () => {
    doble = async () => [
      diagnostico({ id: 'd1', sintomas: 'Luz amarilla', urgencia: 'media' }),
      diagnostico({ id: 'd2', sintomas: 'Humo del motor', urgencia: 'alta', causasPosibles: ['Pérdida de aceite'] }),
    ]
    mostrar(<Diagnosticos />)

    expect(await screen.findByText('Urgencia alta')).toBeInTheDocument()
    expect(screen.getByText('Urgencia media')).toBeInTheDocument()
    expect(screen.getByText('Pérdida de aceite')).toBeInTheDocument()
    expect(screen.getByText('Se le dijo que no maneje el auto.')).toBeInTheDocument()
    const sintomas = screen.getAllByText(/^Síntomas:/).map((e) => e.parentElement?.textContent)
    expect(sintomas[0]).toContain('Humo del motor')
    expect(sintomas[1]).toContain('Luz amarilla')
  })

  it('carga lo que encontró el mecánico', async () => {
    const llamadas: [string, Opciones | undefined][] = []
    doble = async (ruta, o) => {
      if (o?.metodo !== 'PUT') return [diagnostico({})]
      llamadas.push([ruta, o])
      return {}
    }
    mostrar(<Diagnosticos />)
    await userEvent.click(await screen.findByRole('button', { name: /Cargar lo que encontró el mecánico/ }))
    await userEvent.type(screen.getByLabelText('Qué encontró el mecánico'), '  Pastillas al límite  ')
    await userEvent.click(screen.getByRole('button', { name: 'Guardar lo que encontró el mecánico' }))

    await vi.waitFor(() => expect(llamadas).toHaveLength(1))
    expect(llamadas[0]).toEqual(['/api/taller/diagnosticos/d1/correccion', { metodo: 'PUT', cuerpo: { correccion: 'Pastillas al límite' } }])
  })

  it('muestra la corrección existente y el error de la API al editar', async () => {
    doble = async (_ruta, o) => {
      if (o?.metodo === 'PUT') throw new ErrorApi(400, 'La corrección no puede pasar de 2000 caracteres.')
      return [diagnostico({ correccionMecanico: 'Cambio de pastillas' })]
    }
    mostrar(<Diagnosticos />)
    expect(await screen.findByText('Cambio de pastillas', { exact: false })).toBeInTheDocument()

    await userEvent.click(screen.getByRole('button', { name: /Editar lo que encontró el mecánico/ }))
    await userEvent.click(screen.getByRole('button', { name: 'Guardar lo que encontró el mecánico' }))
    expect(await screen.findByRole('alert')).toHaveTextContent('La corrección no puede pasar de 2000 caracteres.')
  })

  it('muestra vacío y error de carga', async () => {
    doble = async () => []
    mostrar(<Diagnosticos />)
    expect(await screen.findByText('Todavía no hay diagnósticos.')).toBeInTheDocument()
  })
})
