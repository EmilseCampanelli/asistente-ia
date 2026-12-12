import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { DiagnosticoTaller, Urgencia } from '@/api/tipos'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'

const MAX_CORRECCION = 2000

const rotuloUrgencia: Record<Urgencia, string> = { alta: 'Urgencia alta', media: 'Urgencia media', baja: 'Urgencia baja' }

function cuando(iso: string): string {
  return new Date(iso).toLocaleString('es-AR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })
}

function EditorCorreccion({ diagnostico, alTerminar }: { diagnostico: DiagnosticoTaller; alTerminar: () => void }) {
  const cliente = useQueryClient()
  const [texto, setTexto] = useState(diagnostico.correccionMecanico ?? '')
  const [error, setError] = useState<string | null>(null)

  const guardar = useMutation({
    mutationFn: () => pedir(`/api/taller/diagnosticos/${diagnostico.id}/correccion`, { metodo: 'PUT', cuerpo: { correccion: texto.trim() } }),
    onSuccess: () => {
      void cliente.invalidateQueries({ queryKey: ['diagnosticos'] })
      alTerminar()
    },
    onError: (e) => setError(e instanceof ErrorApi ? e.message : 'No pudimos guardar. Probá de nuevo.'),
  })

  return (
    <div className="space-y-2">
      <textarea
        aria-label="Qué encontró el mecánico"
        className="min-h-24 w-full rounded-lg border bg-background p-2 text-sm"
        maxLength={MAX_CORRECCION}
        value={texto}
        onChange={(e) => {
          setTexto(e.target.value)
          setError(null)
        }}
      />
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="grid grid-cols-2 gap-2">
        <Button variant="outline" disabled={guardar.isPending} onClick={alTerminar}>
          Cancelar
        </Button>
        <Button disabled={guardar.isPending || texto.trim() === ''} onClick={() => guardar.mutate()} aria-label="Guardar lo que encontró el mecánico">
          Guardar
        </Button>
      </div>
    </div>
  )
}

function TarjetaDiagnostico({ diagnostico }: { diagnostico: DiagnosticoTaller }) {
  const [editando, setEditando] = useState(false)
  const alta = diagnostico.urgencia === 'alta'
  const cliente = diagnostico.cliente.nombre ?? diagnostico.cliente.telefono
  const auto = diagnostico.vehiculo ? [diagnostico.vehiculo.marca, diagnostico.vehiculo.modelo, `(${diagnostico.vehiculo.patente})`].filter(Boolean).join(' ') : null

  return (
    <Card className={alta ? 'border-destructive ring-2 ring-destructive' : undefined}>
      <CardContent className="space-y-2">
        <div className="flex items-start justify-between gap-2">
          <div>
            <p className="font-medium">{cliente}</p>
            <p className="text-sm text-muted-foreground">
              {auto ?? 'Sin vehículo asociado'} · {cuando(diagnostico.creadoEn)}
            </p>
          </div>
          <span className={`rounded-full border px-2 py-0.5 text-xs font-medium ${alta ? 'border-destructive bg-destructive text-white' : ''}`}>
            {rotuloUrgencia[diagnostico.urgencia]}
          </span>
        </div>
        {alta && <p className="text-sm font-medium text-destructive">Se le dijo que no maneje el auto.</p>}
        <p className="text-sm">
          <span className="font-medium">Síntomas:</span> {diagnostico.sintomas}
        </p>
        <div className="text-sm">
          <p className="font-medium">Causas posibles (a confirmar por el mecánico):</p>
          <ul className="list-disc pl-5">
            {diagnostico.causasPosibles.map((c) => (
              <li key={c}>{c}</li>
            ))}
          </ul>
        </div>
        <p className="text-sm text-muted-foreground">{diagnostico.resumen}</p>
        {editando ? (
          <EditorCorreccion diagnostico={diagnostico} alTerminar={() => setEditando(false)} />
        ) : (
          <>
            <p className="text-sm">
              <span className="font-medium">Lo que encontró el mecánico:</span> {diagnostico.correccionMecanico ?? 'Todavía no se cargó.'}
            </p>
            <Button variant="outline" className="w-full" onClick={() => setEditando(true)} aria-label={`${diagnostico.correccionMecanico ? 'Editar' : 'Cargar'} lo que encontró el mecánico (${cliente})`}>
              {diagnostico.correccionMecanico ? 'Editar lo que encontró' : 'Cargar lo que encontró'}
            </Button>
          </>
        )}
      </CardContent>
    </Card>
  )
}

/** Diagnósticos (A8): los de urgencia alta van arriba y destacados; la lista se actualiza sola cada 30 s. */
export function Diagnosticos() {
  const consulta = useQuery({
    queryKey: ['diagnosticos'],
    queryFn: () => pedir<DiagnosticoTaller[]>('/api/taller/diagnosticos'),
    refetchInterval: 30_000,
  })

  // La API los trae por fecha; el sort es estable, así que dentro de cada urgencia sigue el más reciente primero.
  const filas = [...(consulta.data ?? [])].sort((a, b) => Number(b.urgencia === 'alta') - Number(a.urgencia === 'alta'))

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Diagnósticos</h1>
      <p className="text-sm text-muted-foreground">Son orientativos: siempre los tiene que revisar un mecánico.</p>
      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar los diagnósticos. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data?.length === 0 && <p className="text-sm text-muted-foreground">Todavía no hay diagnósticos.</p>}
      {filas.map((d) => (
        <TarjetaDiagnostico key={d.id} diagnostico={d} />
      ))}
    </section>
  )
}
