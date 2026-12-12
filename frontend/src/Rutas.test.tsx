import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { render, screen, within } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { describe, expect, it, vi } from 'vitest'
import type { Yo } from '@/api/tipos'
import { ProveedorSesion } from '@/auth/Sesion'
import { BarraInferior } from '@/componentes/Navegacion'
import { seccionesDelRubro } from '@/navegacion'
import { Rutas } from './Rutas'

// Inicio pide datos a la API: se responde con un doble.
vi.mock('@/api/api', () => ({ pedir: vi.fn().mockResolvedValue(new Promise(() => {})) }))

const yoDe = (tipo: 'padel' | 'taller'): Yo => ({
  usuario: { id: 'u1', nombre: 'Ana' },
  rol: 'dueno',
  negocio: { id: 'n1', nombre: 'Negocio de prueba', tipo },
})

const principal = () => within(screen.getByRole('main'))

function barra(tipo: 'padel' | 'taller') {
  render(
    <MemoryRouter>
      <BarraInferior tipo={tipo} />
    </MemoryRouter>,
  )
  return within(screen.getByRole('navigation', { name: 'Navegación' }))
}

describe('navegación según el rubro', () => {
  it('pádel: Inicio, Pedidos, Conversaciones, Turnos libres y Más', () => {
    const nav = barra('padel')
    expect(nav.getAllByRole('link').map((l) => l.textContent)).toEqual(['Inicio', 'Pedidos', 'Conversaciones', 'Turnos libres', 'Más'])
  })

  it('taller: Inicio, Pedidos, Conversaciones, Vehículos y Más', () => {
    const nav = barra('taller')
    expect(nav.getAllByRole('link').map((l) => l.textContent)).toEqual(['Inicio', 'Pedidos', 'Conversaciones', 'Vehículos', 'Más'])
  })

  it('las secciones de un rubro no incluyen las del otro', () => {
    const titulos = (t: 'padel' | 'taller') => seccionesDelRubro(t).map((s) => s.titulo)
    expect(titulos('padel')).toEqual(expect.arrayContaining(['Turnos libres', 'Jugadores', 'Mi negocio']))
    expect(titulos('padel')).not.toContain('Vehículos')
    expect(titulos('taller')).toEqual(expect.arrayContaining(['Vehículos', 'Diagnósticos', 'Mi negocio']))
    expect(titulos('taller')).not.toContain('Jugadores')
  })

  it('Más lista Jugadores o Diagnósticos, Mi negocio y Salir', () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ProveedorSesion>
          <MemoryRouter initialEntries={['/mas']}>
            <Rutas yo={yoDe('taller')} />
          </MemoryRouter>
        </ProveedorSesion>
      </QueryClientProvider>,
    )
    expect(principal().getByRole('link', { name: 'Diagnósticos' })).toBeInTheDocument()
    expect(principal().getByRole('link', { name: 'Mi negocio' })).toBeInTheDocument()
    expect(principal().queryByRole('link', { name: 'Jugadores' })).not.toBeInTheDocument()
    expect(principal().getByRole('button', { name: 'Salir' })).toBeInTheDocument()
  })

  it('una ruta del otro rubro vuelve al inicio', () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <ProveedorSesion>
          <MemoryRouter initialEntries={['/turnos-libres']}>
            <Rutas yo={yoDe('taller')} />
          </MemoryRouter>
        </ProveedorSesion>
      </QueryClientProvider>,
    )
    expect(screen.getByRole('heading', { name: 'Inicio' })).toBeInTheDocument()
  })
})
