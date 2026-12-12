import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { pedir } from '@/api/api'
import type { Inicio as DatosInicio } from '@/api/tipos'
import { Card, CardContent } from '@/components/ui/card'

function Numero({ valor, texto }: { valor: number; texto: string }) {
  return (
    <div className="rounded-lg border p-3">
      <p className="text-2xl font-semibold">{valor}</p>
      <p className="text-sm text-muted-foreground">{texto}</p>
    </div>
  )
}

function Pendiente({ cantidad, singular, plural, a }: { cantidad: number; singular: string; plural: string; a: string }) {
  return (
    <Link to={a} className="block">
      <Card className={cantidad > 0 ? 'border-primary' : undefined}>
        <CardContent className="flex items-center gap-3">
          <span className="text-3xl font-semibold">{cantidad}</span>
          <span className="text-sm">{cantidad === 1 ? singular : plural}</span>
        </CardContent>
      </Card>
    </Link>
  )
}

/** Inicio (A2): primero lo que necesita acción y, debajo, los números de la semana. */
export function Inicio() {
  const consulta = useQuery({
    queryKey: ['inicio'],
    queryFn: () => pedir<DatosInicio>('/api/inicio'),
    refetchInterval: 30_000,
  })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Inicio</h1>
      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar el inicio. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data && <Contenido datos={consulta.data} />}
    </section>
  )
}

function Contenido({ datos }: { datos: DatosInicio }) {
  const { pendientes, semana } = datos
  return (
    <>
      <div className="space-y-2">
        <h2 className="text-sm font-medium">Para atender</h2>
        <Pendiente
          cantidad={pendientes.pedidosDeTurno}
          singular="pedido de turno pendiente"
          plural="pedidos de turno pendientes"
          a="/pedidos"
        />
        <Pendiente
          cantidad={pendientes.conversacionesSinResponder}
          singular="conversación derivada sin responder"
          plural="conversaciones derivadas sin responder"
          a="/conversaciones"
        />
      </div>
      <div className="space-y-2">
        <h2 className="text-sm font-medium">Últimos 7 días</h2>
        <div className="grid grid-cols-2 gap-2">
          <Numero valor={semana.conversacionesAtendidas} texto="consultas atendidas por el asistente" />
          <Numero valor={semana.pedidos.creados} texto="pedidos de turno" />
          <Numero valor={semana.pedidos.confirmados} texto="pedidos confirmados" />
          <Numero valor={semana.pedidos.rechazados} texto="pedidos rechazados" />
          {semana.padel && <Numero valor={semana.padel.turnosOfrecidos} texto="turnos liberados ofrecidos" />}
          {semana.padel && <Numero valor={semana.padel.turnosTomados} texto="turnos liberados ocupados" />}
        </div>
      </div>
    </>
  )
}
