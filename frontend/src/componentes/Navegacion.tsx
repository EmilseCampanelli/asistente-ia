import { NavLink, useLocation } from 'react-router-dom'
import { Ellipsis } from 'lucide-react'
import type { TipoNegocio } from '@/api/tipos'
import { seccionesDelRubro, seccionesMas, seccionesPrincipales } from '@/navegacion'
import { cn } from '@/lib/utils'

const base = 'flex flex-col items-center justify-center gap-1 text-xs'

/** Barra inferior para el celular: Inicio, Pedidos, Conversaciones, la sección del rubro y Más. */
export function BarraInferior({ tipo }: { tipo: TipoNegocio }) {
  const { pathname } = useLocation()
  const enMas = (ruta: string) => seccionesMas(tipo).some((s) => s.ruta === ruta)
  return (
    <nav aria-label="Navegación" className="fixed inset-x-0 bottom-0 z-10 flex h-16 border-t bg-background md:hidden">
      {seccionesPrincipales(tipo).map((s) => (
        <NavLink
          key={s.ruta}
          to={s.ruta}
          end={s.ruta === '/'}
          className={({ isActive }) => cn(base, 'flex-1', isActive ? 'font-semibold text-foreground' : 'text-muted-foreground')}
        >
          {s.titulo}
        </NavLink>
      ))}
      <NavLink
        to="/mas"
        className={({ isActive }) =>
          cn(base, 'flex-1', isActive || enMas(pathname) ? 'font-semibold text-foreground' : 'text-muted-foreground')
        }
      >
        <Ellipsis className="size-4" aria-hidden />
        Más
      </NavLink>
    </nav>
  )
}

/** Menú lateral para pantallas grandes: la misma navegación, con todo a la vista. */
export function MenuLateral({ tipo, onSalir }: { tipo: TipoNegocio; onSalir: () => void }) {
  return (
    <nav aria-label="Navegación" className="hidden w-56 shrink-0 flex-col gap-1 border-r p-4 md:flex">
      {seccionesDelRubro(tipo).map((s) => (
        <NavLink
          key={s.ruta}
          to={s.ruta}
          end={s.ruta === '/'}
          className={({ isActive }) => cn('rounded-md px-3 py-2 text-sm', isActive ? 'bg-muted font-semibold' : 'text-muted-foreground')}
        >
          {s.titulo}
        </NavLink>
      ))}
      <button type="button" onClick={onSalir} className="mt-auto rounded-md px-3 py-2 text-left text-sm text-muted-foreground">
        Salir
      </button>
    </nav>
  )
}
