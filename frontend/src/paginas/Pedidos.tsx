import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { PedidoDeTurno, PedidoResuelto } from '@/api/tipos'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'

const MAX_MENSAJE = 500

type Accion = 'confirmar' | 'rechazar'

/** "2026-03-14" + "21:30:00" -> "sábado 14/03 21:30". Sin fecha, "Sin fecha". */
function cuando(fecha: string | null, hora: string | null): string {
  if (!fecha) return 'Sin fecha'
  const [a, m, d] = fecha.split('-').map(Number)
  const dia = new Date(a, m - 1, d).toLocaleDateString('es-AR', { weekday: 'long', day: '2-digit', month: '2-digit' })
  return hora ? `${dia} ${hora.slice(0, 5)}` : dia
}

/** El detalle varía por rubro: pádel trae jugadores y cancha, taller un motivo. Se muestra lo que haya. */
function lineasDeDetalle(detalle: Record<string, unknown>): string[] {
  const rotulos: [string, string][] = [
    ['jugadores', 'Jugadores'],
    ['cancha', 'Cancha'],
    ['motivo', 'Motivo'],
  ]
  return rotulos.flatMap(([clave, rotulo]) => {
    const valor = detalle[clave]
    return typeof valor === 'string' || typeof valor === 'number' ? [`${rotulo}: ${valor}`] : []
  })
}

function TarjetaPedido({ pedido, alResolver }: { pedido: PedidoDeTurno; alResolver: (r: PedidoResuelto, accion: Accion) => void }) {
  const cliente = useQueryClient()
  const [mensaje, setMensaje] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [yaResuelto, setYaResuelto] = useState(false)

  const resolver = useMutation({
    mutationFn: ({ accion }: { accion: Accion }) =>
      pedir<PedidoResuelto>(`/api/solicitudes/${pedido.id}/${accion}`, {
        cuerpo: { mensaje: mensaje.trim() || null },
      }),
    onSuccess: (resultado, { accion }) => {
      alResolver(resultado, accion)
      void cliente.invalidateQueries({ queryKey: ['solicitudes'] })
      void cliente.invalidateQueries({ queryKey: ['inicio'] })
    },
    onError: (e) => {
      setError(e instanceof ErrorApi ? e.message : 'No pudimos resolver el pedido. Probá de nuevo.')
      // Ya lo resolvió otra persona: se deja el mensaje a la vista y no se ofrecen más acciones.
      // El pedido sale de la lista en la próxima actualización automática.
      if (e instanceof ErrorApi && e.estado === 409) setYaResuelto(true)
    },
  })

  const accionar = (accion: Accion) => {
    setError(null)
    resolver.mutate({ accion })
  }

  const nombre = pedido.contacto.nombre ?? pedido.contacto.telefono
  const detalle = lineasDeDetalle(pedido.detalle)
  const etiqueta = `Mensaje para ${nombre} (opcional)`

  return (
    <Card>
      <CardContent className="space-y-3">
        <div>
          <p className="font-medium">{nombre}</p>
          <p className="text-sm capitalize">{cuando(pedido.fecha, pedido.hora)}</p>
          {detalle.map((linea) => (
            <p key={linea} className="text-sm text-muted-foreground">
              {linea}
            </p>
          ))}
        </div>
        {!yaResuelto && (
          <Input
            aria-label={etiqueta}
            placeholder="Mensaje opcional (ej.: ¿te sirve 21:30?)"
            maxLength={MAX_MENSAJE}
            value={mensaje}
            onChange={(e) => setMensaje(e.target.value)}
            disabled={resolver.isPending}
          />
        )}
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        {!yaResuelto && (
          <div className="grid grid-cols-2 gap-2">
            <Button disabled={resolver.isPending} onClick={() => accionar('confirmar')} aria-label={`Confirmar pedido de ${nombre}`}>
              Confirmar
            </Button>
            <Button
              variant="outline"
              disabled={resolver.isPending}
              onClick={() => accionar('rechazar')}
              aria-label={`Rechazar pedido de ${nombre}`}
            >
              Rechazar
            </Button>
          </div>
        )}
      </CardContent>
    </Card>
  )
}

interface Resultado {
  resultado: PedidoResuelto
  accion: Accion
}

/** Pedidos de turno (A3): pendientes del más viejo al más nuevo, para confirmar o rechazar con un mensaje opcional. */
export function Pedidos() {
  const [resueltos, setResueltos] = useState<Resultado[]>([])
  const consulta = useQuery({
    queryKey: ['solicitudes', 'pendiente'],
    queryFn: () => pedir<PedidoDeTurno[]>('/api/solicitudes?estado=pendiente'),
    refetchInterval: 30_000,
  })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Pedidos</h1>

      {resueltos.map(({ resultado, accion }) => (
        <div key={resultado.id} role="status" className="rounded-lg border p-3 text-sm">
          <p>
            Pedido {resultado.numero} {accion === 'confirmar' ? 'confirmado' : 'rechazado'}.
          </p>
          {!resultado.avisado && (
            <p className="mt-1 font-medium text-destructive">El cliente no recibió el aviso, escribile vos.</p>
          )}
        </div>
      ))}

      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar los pedidos. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data?.length === 0 && <p className="text-sm text-muted-foreground">No hay pedidos pendientes.</p>}
      {consulta.data?.map((p) => (
        <TarjetaPedido key={p.id} pedido={p} alResolver={(resultado, accion) => setResueltos((r) => [{ resultado, accion }, ...r])} />
      ))}
    </section>
  )
}
