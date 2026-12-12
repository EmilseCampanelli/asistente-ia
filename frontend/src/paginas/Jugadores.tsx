import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { FranjaPreferencia, Jugador, ResultadoImportacion } from '@/api/tipos'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'

const MAX_FRANJAS = 14
const MAX_BYTES_CSV = 512 * 1024
const DIAS = ['Domingo', 'Lunes', 'Martes', 'Miércoles', 'Jueves', 'Viernes', 'Sábado']

const textoFranja = (f: FranjaPreferencia) => `${DIAS[f.dia]} ${f.desde} a ${f.hasta}`

/** El consentimiento solo se muestra: lo da el jugador por WhatsApp. */
function estadoAvisos(j: Jugador): string {
  if (j.recibeAvisos) return 'Recibe avisos'
  if (j.bajaEn) return 'Se dio de baja: no recibe avisos'
  return 'Sin consentimiento: no recibe avisos'
}

function EditorFranjas({ jugador, alTerminar }: { jugador: Jugador; alTerminar: () => void }) {
  const cliente = useQueryClient()
  const [franjas, setFranjas] = useState<FranjaPreferencia[]>(jugador.preferencias)
  const [error, setError] = useState<string | null>(null)
  const nombre = jugador.nombre ?? jugador.telefono

  const guardar = useMutation({
    mutationFn: () => pedir(`/api/padel/jugadores/${jugador.id}/preferencias`, { metodo: 'PUT', cuerpo: { franjas } }),
    onSuccess: () => {
      void cliente.invalidateQueries({ queryKey: ['jugadores'] })
      alTerminar()
    },
    onError: (e) => setError(e instanceof ErrorApi ? e.message : 'No pudimos guardar. Probá de nuevo.'),
  })

  const cambiar = (i: number, parcial: Partial<FranjaPreferencia>) => {
    setFranjas((fs) => fs.map((f, j) => (j === i ? { ...f, ...parcial } : f)))
    setError(null)
  }

  return (
    <div className="space-y-3">
      {franjas.length === 0 && <p className="text-sm text-muted-foreground">Sin franjas: no va a ser candidato a ningún turno.</p>}
      {franjas.map((f, i) => (
        <div key={i} className="space-y-2 rounded-lg border p-2">
          <select
            aria-label={`Día de la franja ${i + 1} de ${nombre}`}
            className="h-9 w-full rounded-lg border bg-background px-2 text-sm"
            value={f.dia}
            onChange={(e) => cambiar(i, { dia: Number(e.target.value) })}
          >
            {DIAS.map((d, n) => (
              <option key={d} value={n}>
                {d}
              </option>
            ))}
          </select>
          <div className="grid grid-cols-2 gap-2">
            <Input type="time" aria-label={`Desde de la franja ${i + 1} de ${nombre}`} value={f.desde} onChange={(e) => cambiar(i, { desde: e.target.value })} />
            <Input type="time" aria-label={`Hasta de la franja ${i + 1} de ${nombre}`} value={f.hasta} onChange={(e) => cambiar(i, { hasta: e.target.value })} />
          </div>
          <Button variant="ghost" size="sm" onClick={() => setFranjas((fs) => fs.filter((_, j) => j !== i))} aria-label={`Quitar franja ${i + 1} de ${nombre}`}>
            Quitar
          </Button>
        </div>
      ))}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <Button
        variant="outline"
        className="w-full"
        disabled={franjas.length >= MAX_FRANJAS}
        onClick={() => setFranjas((fs) => [...fs, { dia: 1, desde: '18:00', hasta: '22:00' }])}
      >
        Agregar franja
      </Button>
      <div className="grid grid-cols-2 gap-2">
        <Button variant="outline" disabled={guardar.isPending} onClick={alTerminar}>
          Cancelar
        </Button>
        <Button disabled={guardar.isPending} onClick={() => guardar.mutate()} aria-label={`Guardar franjas de ${nombre}`}>
          Guardar
        </Button>
      </div>
    </div>
  )
}

function TarjetaJugador({ jugador }: { jugador: Jugador }) {
  const [editando, setEditando] = useState(false)
  const nombre = jugador.nombre ?? jugador.telefono

  return (
    <Card>
      <CardContent className="space-y-2">
        <div className="flex items-start justify-between gap-2">
          <p className="font-medium">{nombre}</p>
          <span className={`rounded-full border px-2 py-0.5 text-xs font-medium ${jugador.recibeAvisos ? '' : 'text-destructive'}`}>
            {estadoAvisos(jugador)}
          </span>
        </div>
        {editando ? (
          <EditorFranjas jugador={jugador} alTerminar={() => setEditando(false)} />
        ) : (
          <>
            {jugador.preferencias.length === 0 ? (
              <p className="text-sm text-muted-foreground">Sin días ni horarios habituales.</p>
            ) : (
              <ul className="text-sm">
                {jugador.preferencias.map((f) => (
                  <li key={`${f.dia}-${f.desde}-${f.hasta}`}>{textoFranja(f)}</li>
                ))}
              </ul>
            )}
            <Button variant="outline" className="w-full" onClick={() => setEditando(true)} aria-label={`Editar franjas de ${nombre}`}>
              Editar franjas
            </Button>
          </>
        )}
      </CardContent>
    </Card>
  )
}

/** Importación CSV (A6): nunca da consentimiento; las filas sin "si" en acepta_avisos se rechazan. */
function ImportarJugadores() {
  const cliente = useQueryClient()
  const entrada = useRef<HTMLInputElement>(null)
  const [errorArchivo, setErrorArchivo] = useState<string | null>(null)

  const importar = useMutation({
    mutationFn: (csv: string) => pedir<ResultadoImportacion>('/api/contactos/importar', { cuerpo: csv, tipoContenido: 'text/csv' }),
    onSuccess: () => void cliente.invalidateQueries({ queryKey: ['jugadores'] }),
  })

  const elegir = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const archivo = e.target.files?.[0]
    e.target.value = ''
    if (!archivo) return
    importar.reset()
    if (archivo.size > MAX_BYTES_CSV) {
      setErrorArchivo('El archivo pasa de 512 KB. Dividilo en partes más chicas (hasta 1000 filas).')
      return
    }
    setErrorArchivo(null)
    importar.mutate(await archivo.text())
  }

  const resultado = importar.data
  const error = errorArchivo ?? (importar.isError ? (importar.error instanceof ErrorApi ? importar.error.message : 'No pudimos importar el archivo. Probá de nuevo.') : null)

  return (
    <Card>
      <CardContent className="space-y-3">
        <h2 className="font-medium">Importar jugadores desde CSV</h2>
        <p className="text-sm text-muted-foreground">
          Columnas: telefono (con código de país), nombre y acepta_avisos (obligatoria; las filas sin "si" se rechazan). Los jugadores importados no
          reciben avisos hasta que acepten por WhatsApp: la importación nunca les da el consentimiento.
        </p>
        <input ref={entrada} type="file" accept=".csv,text/csv" className="hidden" aria-label="Archivo CSV de jugadores" onChange={(e) => void elegir(e)} />
        <Button variant="outline" className="w-full" disabled={importar.isPending} onClick={() => entrada.current?.click()}>
          {importar.isPending ? 'Importando...' : 'Elegir archivo CSV'}
        </Button>
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        {resultado && (
          <div role="status" className="space-y-2 text-sm">
            <p>
              Creados: {resultado.creados}. Ya existían: {resultado.yaExistian}. Rechazadas: {resultado.rechazadas.length}.
            </p>
            {resultado.creados > 0 && <p className="text-muted-foreground">Los jugadores nuevos quedaron sin consentimiento: no reciben avisos hasta aceptar por WhatsApp.</p>}
            {resultado.rechazadas.length > 0 && (
              <ul className="space-y-1">
                {resultado.rechazadas.map((r) => (
                  <li key={r.fila}>
                    Fila {r.fila}: {r.motivo}
                  </li>
                ))}
              </ul>
            )}
          </div>
        )}
      </CardContent>
    </Card>
  )
}

/** Jugadores (A6): consentimiento (solo lectura) y días y horarios habituales (editables). */
export function Jugadores() {
  const consulta = useQuery({
    queryKey: ['jugadores'],
    queryFn: () => pedir<Jugador[]>('/api/padel/jugadores'),
  })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Jugadores</h1>
      <p className="text-sm text-muted-foreground">El consentimiento lo da cada jugador por WhatsApp; desde acá no se cambia.</p>
      <ImportarJugadores />
      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar los jugadores. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data?.length === 0 && <p className="text-sm text-muted-foreground">Todavía no hay jugadores.</p>}
      {consulta.data?.map((j) => <TarjetaJugador key={j.id} jugador={j} />)}
    </section>
  )
}
