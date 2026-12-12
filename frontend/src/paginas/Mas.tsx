import { Link } from 'react-router-dom'
import type { TipoNegocio } from '@/api/tipos'
import { useSesion } from '@/auth/Sesion'
import { seccionesMas } from '@/navegacion'

export function Mas({ tipo }: { tipo: TipoNegocio }) {
  const { salir } = useSesion()
  return (
    <section>
      <h1 className="text-lg font-semibold">Más</h1>
      <ul className="mt-4 divide-y rounded-lg border">
        {seccionesMas(tipo).map((s) => (
          <li key={s.ruta}>
            <Link to={s.ruta} className="block px-4 py-3">
              {s.titulo}
            </Link>
          </li>
        ))}
        <li>
          <button type="button" onClick={() => void salir()} className="block w-full px-4 py-3 text-left">
            Salir
          </button>
        </li>
      </ul>
    </section>
  )
}
