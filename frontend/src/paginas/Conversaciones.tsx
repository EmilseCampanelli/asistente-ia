import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { pedir } from '@/api/api'
import type { ConversacionResumen } from '@/api/tipos'
import { Card, CardContent } from '@/components/ui/card'

const rotuloDeRol = { cliente: '', bot: 'Asistente: ', persona: 'Equipo: ' } as const

/** Conversaciones (A4): las derivadas sin responder primero (el orden lo da la API), después las más recientes. */
export function Conversaciones() {
  const consulta = useQuery({
    queryKey: ['conversaciones'],
    queryFn: () => pedir<ConversacionResumen[]>('/api/conversaciones'),
    refetchInterval: 30_000,
  })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Conversaciones</h1>

      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar las conversaciones. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data?.length === 0 && <p className="text-sm text-muted-foreground">Todavía no hay conversaciones.</p>}
      {consulta.data?.map((c) => {
        const nombre = c.nombre ?? c.telefono
        return (
          <Link key={c.id} to={`/conversaciones/${c.id}`} aria-label={`Abrir conversación con ${nombre}`} className="block">
            <Card>
              <CardContent className="space-y-1">
                <div className="flex items-center justify-between gap-2">
                  <p className="font-medium">{nombre}</p>
                  {c.sinResponder ? (
                    <span className="rounded bg-destructive/10 px-2 py-0.5 text-xs font-medium text-destructive">Sin responder</span>
                  ) : (
                    c.derivada && <span className="rounded bg-muted px-2 py-0.5 text-xs font-medium">Derivada</span>
                  )}
                </div>
                <p className="line-clamp-2 text-sm text-muted-foreground">
                  {rotuloDeRol[c.ultimoMensaje.rol]}
                  {c.ultimoMensaje.texto ?? '[mensaje sin texto]'}
                </p>
              </CardContent>
            </Card>
          </Link>
        )
      })}
    </section>
  )
}
