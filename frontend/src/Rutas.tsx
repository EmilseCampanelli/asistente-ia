import { Navigate, Route, Routes } from 'react-router-dom'
import type { Yo } from '@/api/tipos'
import { Estructura } from '@/componentes/Estructura'
import { seccionesDelRubro } from '@/navegacion'
import { Conversacion } from '@/paginas/Conversacion'
import { Conversaciones } from '@/paginas/Conversaciones'
import { Inicio } from '@/paginas/Inicio'
import { Marcador } from '@/paginas/Marcador'
import { Mas } from '@/paginas/Mas'
import { Pedidos } from '@/paginas/Pedidos'

const tareaDe: Record<string, string> = {
  '/turnos-libres': 'A-09',
  '/jugadores': 'A-09',
  '/vehiculos': 'A-10',
  '/diagnosticos': 'A-10',
  '/mi-negocio': 'A-11',
}

/** Solo existen las rutas del rubro del negocio: las del otro rubro vuelven al inicio. */
export function Rutas({ yo }: { yo: Yo }) {
  const tipo = yo.negocio.tipo
  return (
    <Routes>
      <Route element={<Estructura yo={yo} />}>
        <Route path="/" element={<Inicio />} />
        <Route path="/pedidos" element={<Pedidos />} />
        <Route path="/conversaciones" element={<Conversaciones />} />
        <Route path="/conversaciones/:contactoId" element={<Conversacion />} />
        {seccionesDelRubro(tipo)
          .filter((s) => s.ruta !== '/' && s.ruta !== '/pedidos' && s.ruta !== '/conversaciones')
          .map((s) => (
            <Route key={s.ruta} path={s.ruta} element={<Marcador titulo={s.titulo} tarea={tareaDe[s.ruta]} />} />
          ))}
        <Route path="/mas" element={<Mas tipo={tipo} />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
