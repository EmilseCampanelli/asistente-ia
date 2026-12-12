import { Outlet } from 'react-router-dom'
import type { Yo } from '@/api/tipos'
import { useSesion } from '@/auth/Sesion'
import { BarraInferior, MenuLateral } from './Navegacion'

export function Estructura({ yo }: { yo: Yo }) {
  const { salir } = useSesion()
  return (
    <div className="flex min-h-dvh">
      <MenuLateral tipo={yo.negocio.tipo} onSalir={() => void salir()} />
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="border-b px-4 py-3 text-sm font-medium">{yo.negocio.nombre}</header>
        <main className="flex-1 p-4 pb-20 md:pb-4">
          <Outlet />
        </main>
      </div>
      <BarraInferior tipo={yo.negocio.tipo} />
    </div>
  )
}
