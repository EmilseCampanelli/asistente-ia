import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { Candidatos, EstadoTurnoLiberado, TurnoCreado, TurnoLiberado } from '@/api/tipos'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

const rotuloEstado: Record<EstadoTurnoLiberado, string> = {
  borrador: 'Borrador',
  ofrecido: 'Ofrecido',
  tomado: 'Tomado',
  vencido: 'Vencido',
  cancelado: 'Cancelado',
}

function mensajeDe(e: unknown, porDefecto: string): string {
  return e instanceof ErrorApi ? e.message : porDefecto
}

/** "2026-03-14" + "21:30:00" -> "sábado 14/03 21:30". */
function cuando(fecha: string, hora: string): string {
  const [a, m, d] = fecha.split('-').map(Number)
  const dia = new Date(a, m - 1, d).toLocaleDateString('es-AR', { weekday: 'long', day: '2-digit', month: '2-digit' })
  return `${dia} ${hora.slice(0, 5)}`
}

function textoEstado(t: TurnoLiberado): string {
  return t.estado === 'tomado' && t.tomadoPor ? `Tomado por ${t.tomadoPor}` : rotuloEstado[t.estado]
}

interface Datos {
  cancha: string
  fecha: string
  hora: string
}

/** Cargar el turno (cancha, día, hora), ver cuántos jugadores lo recibirían y recién ahí avisar. */
function FormularioTurno({ alAvisar }: { alAvisar: (mensaje: string) => void }) {
  const cliente = useQueryClient()
  const [datos, setDatos] = useState<Datos>({ cancha: '', fecha: '', hora: '' })
  // Los datos para los que se calcularon los candidatos: si se cambia algo, hay que volver a verlos.
  const [vistos, setVistos] = useState<{ datos: Datos; resultado: Candidatos } | null>(null)
  const [error, setError] = useState<string | null>(null)

  const completo = datos.cancha.trim() !== '' && datos.fecha !== '' && datos.hora !== ''
  const vigente = vistos !== null && JSON.stringify(vistos.datos) === JSON.stringify(datos)
  const cuerpo = { cancha: datos.cancha.trim(), fecha: datos.fecha, hora: datos.hora }

  const cambiar = (campo: keyof Datos, valor: string) => {
    setDatos((d) => ({ ...d, [campo]: valor }))
    setError(null)
  }

  const ver = useMutation({
    mutationFn: () => pedir<Candidatos>('/api/padel/turnos-liberados/candidatos', { cuerpo }),
    onSuccess: (resultado) => setVistos({ datos, resultado }),
    onError: (e) => {
      setVistos(null)
      setError(mensajeDe(e, 'No pudimos calcular los jugadores. Probá de nuevo.'))
    },
  })

  const avisar = useMutation({
    mutationFn: () => pedir<TurnoCreado>('/api/padel/turnos-liberados', { cuerpo }),
    onSuccess: (turno) => {
      alAvisar(`Turno ${turno.numero} ofrecido a ${turno.enviados} ${turno.enviados === 1 ? 'jugador' : 'jugadores'}.`)
      setDatos({ cancha: '', fecha: '', hora: '' })
      setVistos(null)
      void cliente.invalidateQueries({ queryKey: ['turnos-liberados'] })
      void cliente.invalidateQueries({ queryKey: ['inicio'] })
    },
    onError: (e) => setError(mensajeDe(e, 'No pudimos avisar. Probá de nuevo.')),
  })

  const ocupado = ver.isPending || avisar.isPending

  return (
    <Card>
      <CardContent className="space-y-3">
        <h2 className="font-medium">Nuevo turno libre</h2>
        <div className="space-y-1">
          <Label htmlFor="cancha">Cancha</Label>
          <Input id="cancha" placeholder="Ej.: Cancha 2" value={datos.cancha} onChange={(e) => cambiar('cancha', e.target.value)} />
        </div>
        <div className="grid grid-cols-2 gap-2">
          <div className="space-y-1">
            <Label htmlFor="fecha">Día</Label>
            <Input id="fecha" type="date" value={datos.fecha} onChange={(e) => cambiar('fecha', e.target.value)} />
          </div>
          <div className="space-y-1">
            <Label htmlFor="hora">Hora</Label>
            <Input id="hora" type="time" value={datos.hora} onChange={(e) => cambiar('hora', e.target.value)} />
          </div>
        </div>

        {vigente && vistos && (
          <p role="status" className="rounded-lg border p-3 text-sm">
            {vistos.resultado.seEnviarian === 0
              ? 'No hay jugadores para avisar en ese horario.'
              : `Van a recibir el aviso ${vistos.resultado.seEnviarian} ${vistos.resultado.seEnviarian === 1 ? 'jugador' : 'jugadores'}` +
                (vistos.resultado.candidatos > vistos.resultado.seEnviarian
                  ? ` (de ${vistos.resultado.candidatos} posibles; el máximo por turno es ${vistos.resultado.tope}).`
                  : '.')}
          </p>
        )}
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}

        <div className="grid grid-cols-2 gap-2">
          <Button variant="outline" disabled={!completo || ocupado} onClick={() => ver.mutate()}>
            Ver jugadores
          </Button>
          <Button disabled={!vigente || vistos?.resultado.seEnviarian === 0 || ocupado} onClick={() => avisar.mutate()}>
            Avisar
          </Button>
        </div>
      </CardContent>
    </Card>
  )
}

function TarjetaTurno({ turno }: { turno: TurnoLiberado }) {
  const cliente = useQueryClient()
  const [error, setError] = useState<string | null>(null)
  const cancelar = useMutation({
    mutationFn: () => pedir<{ id: string; estado: EstadoTurnoLiberado }>(`/api/padel/turnos-liberados/${turno.id}/cancelar`, { cuerpo: {} }),
    onSuccess: () => void cliente.invalidateQueries({ queryKey: ['turnos-liberados'] }),
    onError: (e) => {
      setError(mensajeDe(e, 'No pudimos cancelar el turno. Probá de nuevo.'))
      void cliente.invalidateQueries({ queryKey: ['turnos-liberados'] })
    },
  })

  return (
    <Card>
      <CardContent className="space-y-2">
        <div className="flex items-start justify-between gap-2">
          <div>
            <p className="font-medium">
              {turno.cancha} · Turno {turno.numero}
            </p>
            <p className="text-sm capitalize">{cuando(turno.fecha, turno.hora)}</p>
          </div>
          <span className="rounded-full border px-2 py-0.5 text-xs font-medium">{textoEstado(turno)}</span>
        </div>
        <p className="text-sm text-muted-foreground">
          Avisados: {turno.ofertas}
        </p>
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        {turno.estado === 'ofrecido' && (
          <Button
            variant="outline"
            className="w-full"
            disabled={cancelar.isPending}
            onClick={() => cancelar.mutate()}
            aria-label={`Cancelar turno ${turno.numero}`}
          >
            Cancelar turno
          </Button>
        )}
      </CardContent>
    </Card>
  )
}

/** Turnos libres (A5): se carga el turno, se ven los candidatos, se avisa, y la lista se actualiza sola. */
export function TurnosLibres() {
  const [resultado, setResultado] = useState<string | null>(null)
  const consulta = useQuery({
    queryKey: ['turnos-liberados'],
    queryFn: () => pedir<TurnoLiberado[]>('/api/padel/turnos-liberados'),
    refetchInterval: 30_000,
  })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Turnos libres</h1>
      {resultado && (
        <p role="status" className="rounded-lg border p-3 text-sm">
          {resultado}
        </p>
      )}
      <FormularioTurno alAvisar={setResultado} />

      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar los turnos. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data?.length === 0 && <p className="text-sm text-muted-foreground">Todavía no hay turnos libres cargados.</p>}
      {consulta.data?.map((t) => <TarjetaTurno key={t.id} turno={t} />)}
    </section>
  )
}
