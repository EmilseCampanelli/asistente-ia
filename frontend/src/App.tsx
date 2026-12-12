import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter } from 'react-router-dom'
import { ErrorApi } from '@/api/cliente'
import { ProveedorSesion, useSesion } from '@/auth/Sesion'
import { useYo } from '@/auth/useYo'
import { Button } from '@/components/ui/button'
import { Login } from '@/paginas/Login'
import { Rutas } from '@/Rutas'

const clienteDatos = new QueryClient()

function Pantalla({ children }: { children: React.ReactNode }) {
  return <div className="flex min-h-dvh flex-col items-center justify-center gap-4 p-4 text-center">{children}</div>
}

export function Panel() {
  const { sesion, cargando, salir } = useSesion()
  const yo = useYo()

  if (cargando) return <Pantalla>Cargando...</Pantalla>
  if (!sesion) return <Login />
  if (yo.isPending) return <Pantalla>Cargando...</Pantalla>
  if (yo.isError) {
    const sinAcceso = yo.error instanceof ErrorApi && (yo.error.estado === 401 || yo.error.estado === 403)
    return (
      <Pantalla>
        <p role="alert">{yo.error instanceof ErrorApi ? yo.error.message : 'No pudimos conectar con el servidor.'}</p>
        {!sinAcceso && <Button onClick={() => void yo.refetch()}>Reintentar</Button>}
        <Button variant="outline" onClick={() => void salir()}>
          Salir
        </Button>
      </Pantalla>
    )
  }
  return <Rutas yo={yo.data} />
}

export default function App() {
  return (
    <QueryClientProvider client={clienteDatos}>
      <ProveedorSesion>
        <BrowserRouter>
          <Panel />
        </BrowserRouter>
      </ProveedorSesion>
    </QueryClientProvider>
  )
}
