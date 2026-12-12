import { Navigate, Route, Routes } from 'react-router-dom'
import type { Yo } from '@/api/tipos'
import { Estructura } from '@/componentes/Estructura'
import { Conversacion } from '@/paginas/Conversacion'
import { Conversaciones } from '@/paginas/Conversaciones'
import { Inicio } from '@/paginas/Inicio'
import { Diagnosticos } from '@/paginas/Diagnosticos'
import { Jugadores } from '@/paginas/Jugadores'
import { Mas } from '@/paginas/Mas'
import { MiNegocio } from '@/paginas/MiNegocio'
import { Pedidos } from '@/paginas/Pedidos'
import { TurnosLibres } from '@/paginas/TurnosLibres'
import { Vehiculos } from '@/paginas/Vehiculos'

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
        {tipo === 'padel' && <Route path="/turnos-libres" element={<TurnosLibres />} />}
        {tipo === 'padel' && <Route path="/jugadores" element={<Jugadores />} />}
        {tipo === 'taller' && <Route path="/vehiculos" element={<Vehiculos />} />}
        {tipo === 'taller' && <Route path="/diagnosticos" element={<Diagnosticos />} />}
        <Route path="/mi-negocio" element={<MiNegocio tipo={tipo} esDueno={yo.rol === 'dueno'} />} />
        <Route path="/mas" element={<Mas tipo={tipo} />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Route>
    </Routes>
  )
}
