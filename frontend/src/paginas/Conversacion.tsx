import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { Link, useParams } from 'react-router-dom'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { ConversacionDetalle } from '@/api/tipos'
import { Button } from '@/components/ui/button'

const MAX_TEXTO = 4000

const quienEs = { cliente: 'Cliente', bot: 'Asistente', persona: 'Equipo' } as const

const AVISO_VENTANA =
  'Pasaron más de 24 horas desde el último mensaje del cliente. No se puede responder por WhatsApp hasta que vuelva a escribir.'

/** Detalle de una conversación (A4): mensajes en orden, responder dentro de las 24 h y devolver al asistente. */
export function Conversacion() {
  const { contactoId = '' } = useParams()
  const cliente = useQueryClient()
  const [texto, setTexto] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [fueraDeVentana, setFueraDeVentana] = useState(false)

  const clave = ['conversaciones', contactoId]
  const consulta = useQuery({
    queryKey: clave,
    queryFn: () => pedir<ConversacionDetalle>(`/api/conversaciones/${contactoId}`),
    refetchInterval: 15_000,
  })

  const refrescar = () => {
    void cliente.invalidateQueries({ queryKey: ['conversaciones'] })
    void cliente.invalidateQueries({ queryKey: ['inicio'] })
  }

  const responder = useMutation({
    mutationFn: () => pedir(`/api/conversaciones/${contactoId}/responder`, { cuerpo: { texto: texto.trim() } }),
    onSuccess: () => {
      setTexto('')
      refrescar()
    },
    onError: (e) => {
      setError(e instanceof ErrorApi ? e.message : 'No pudimos enviar el mensaje. Probá de nuevo.')
      // 422: pasó la ventana de 24 h; no se ofrece enviar más (el texto escrito se conserva a la vista del error).
      if (e instanceof ErrorApi && e.estado === 422) setFueraDeVentana(true)
    },
  })

  const devolver = useMutation({
    mutationFn: () => pedir(`/api/conversaciones/${contactoId}/devolver-al-asistente`, { metodo: 'POST' }),
    onSuccess: refrescar,
    onError: (e) => setError(e instanceof ErrorApi ? e.message : 'No pudimos devolverla al asistente. Probá de nuevo.'),
  })

  const detalle = consulta.data
  const nombre = detalle ? (detalle.contacto.nombre ?? detalle.contacto.telefono) : ''
  const puedeResponder = detalle?.dentroDeVentana24h === true && !fueraDeVentana

  const enviar = () => {
    setError(null)
    if (texto.trim()) responder.mutate()
  }

  return (
    <section className="space-y-4">
      <Link to="/conversaciones" className="text-sm underline">
        Volver a conversaciones
      </Link>

      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          {consulta.error instanceof ErrorApi && consulta.error.estado === 404
            ? 'No encontramos esa conversación.'
            : 'No pudimos cargar la conversación. Probá de nuevo en un momento.'}
        </p>
      )}

      {detalle && (
        <>
          <div className="flex items-center justify-between gap-2">
            <h1 className="text-lg font-semibold">{nombre}</h1>
            {detalle.derivada && (
              <Button variant="outline" disabled={devolver.isPending} onClick={() => { setError(null); devolver.mutate() }}>
                Devolver al asistente
              </Button>
            )}
          </div>
          {!detalle.derivada && devolver.isSuccess && (
            <p role="status" className="text-sm">
              Listo: el asistente vuelve a atender a este cliente.
            </p>
          )}

          <ul className="space-y-2" aria-label="Mensajes">
            {detalle.mensajes.map((m) => (
              <li
                key={m.id}
                className={`max-w-[85%] rounded-lg border p-2 text-sm ${m.rol === 'cliente' ? 'mr-auto' : 'ml-auto bg-muted'}`}
              >
                <p className="text-xs font-medium text-muted-foreground">{quienEs[m.rol]}</p>
                <p className="whitespace-pre-wrap break-words">{m.texto ?? '[mensaje sin texto]'}</p>
              </li>
            ))}
          </ul>

          {error && !fueraDeVentana && (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          )}

          {puedeResponder ? (
            <form
              className="space-y-2"
              onSubmit={(e) => {
                e.preventDefault()
                enviar()
              }}
            >
              <textarea
                aria-label={`Mensaje para ${nombre}`}
                className="min-h-24 w-full rounded-md border bg-transparent p-2 text-base"
                maxLength={MAX_TEXTO}
                value={texto}
                onChange={(e) => setTexto(e.target.value)}
                disabled={responder.isPending}
              />
              <Button type="submit" className="w-full" disabled={responder.isPending || !texto.trim()}>
                Enviar
              </Button>
            </form>
          ) : (
            <p role="note" className="rounded-lg border p-3 text-sm">
              {AVISO_VENTANA}
            </p>
          )}
        </>
      )}
    </section>
  )
}
