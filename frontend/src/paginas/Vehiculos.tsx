import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useRef, useState } from 'react'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { EstadoCambiado, EstadoVehiculo, ResultadoImportacion, Vehiculo } from '@/api/tipos'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'

const MAX_BYTES_CSV = 512 * 1024

const ESTADOS: { valor: EstadoVehiculo; rotulo: string }[] = [
  { valor: 'recibido', rotulo: 'Recibido' },
  { valor: 'en_diagnostico', rotulo: 'En diagnóstico' },
  { valor: 'esperando_repuesto', rotulo: 'Esperando repuesto' },
  { valor: 'en_reparacion', rotulo: 'En reparación' },
  { valor: 'listo', rotulo: 'Listo' },
  { valor: 'entregado', rotulo: 'Entregado' },
]

const rotuloEstado = (e: EstadoVehiculo) => ESTADOS.find((x) => x.valor === e)?.rotulo ?? e

function mensajeDe(e: unknown, porDefecto: string): string {
  return e instanceof ErrorApi ? e.message : porDefecto
}

/** "2026-03-15" -> "15/03/2026". */
function fechaCorta(fecha: string): string {
  const [a, m, d] = fecha.split('-')
  return `${d}/${m}/${a}`
}

function horaDe(iso: string): string {
  return new Date(iso).toLocaleString('es-AR', { day: '2-digit', month: '2-digit', hour: '2-digit', minute: '2-digit' })
}

const descripcion = (v: Vehiculo) => [v.marca, v.modelo].filter(Boolean).join(' ')

/** Estado de la orden abierta y si el cliente recibió el aviso (T2: "Avisado" con la hora; si no salió, se dice). */
function EstadoOrden({ vehiculo }: { vehiculo: Vehiculo }) {
  const orden = vehiculo.orden
  if (!orden) return <p className="text-sm text-muted-foreground">Sin orden abierta.</p>
  return (
    <div className="space-y-1 text-sm">
      <p>
        Estado: <span className="font-medium">{rotuloEstado(orden.estado)}</span>
      </p>
      {orden.avisadoEn ? (
        <p className="text-muted-foreground">Avisado {horaDe(orden.avisadoEn)}</p>
      ) : (
        <p className="text-destructive">El cliente no recibió el aviso de este estado: escribile vos.</p>
      )}
    </div>
  )
}

function RegistrarService({ vehiculo, alTerminar }: { vehiculo: Vehiculo; alTerminar: () => void }) {
  const cliente = useQueryClient()
  const [fecha, setFecha] = useState('')
  const [km, setKm] = useState('')
  const [error, setError] = useState<string | null>(null)

  const guardar = useMutation({
    mutationFn: () =>
      pedir(`/api/taller/vehiculos/${vehiculo.id}/service`, {
        cuerpo: { fecha: fecha || null, km: km === '' ? null : Number(km) },
      }),
    onSuccess: () => {
      void cliente.invalidateQueries({ queryKey: ['vehiculos'] })
      alTerminar()
    },
    onError: (e) => setError(mensajeDe(e, 'No pudimos guardar el service. Probá de nuevo.')),
  })

  return (
    <div className="space-y-2 rounded-lg border p-2">
      <div className="space-y-1">
        <Label htmlFor={`fecha-${vehiculo.id}`}>Fecha del service (vacío = hoy)</Label>
        <Input id={`fecha-${vehiculo.id}`} type="date" value={fecha} onChange={(e) => setFecha(e.target.value)} />
      </div>
      <div className="space-y-1">
        <Label htmlFor={`km-${vehiculo.id}`}>Kilometraje (opcional)</Label>
        <Input id={`km-${vehiculo.id}`} type="number" inputMode="numeric" min={0} value={km} onChange={(e) => setKm(e.target.value)} />
      </div>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="grid grid-cols-2 gap-2">
        <Button variant="outline" disabled={guardar.isPending} onClick={alTerminar}>
          Cancelar
        </Button>
        <Button disabled={guardar.isPending} onClick={() => guardar.mutate()} aria-label={`Guardar service de ${vehiculo.patente}`}>
          Guardar
        </Button>
      </div>
    </div>
  )
}

function TarjetaVehiculo({ vehiculo, alCambiarEstado }: { vehiculo: Vehiculo; alCambiarEstado: (mensaje: string) => void }) {
  const cliente = useQueryClient()
  const [registrando, setRegistrando] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const actual = vehiculo.orden?.estado

  const cambiar = useMutation({
    mutationFn: (estado: EstadoVehiculo) => pedir<EstadoCambiado>(`/api/taller/vehiculos/${vehiculo.id}/estado`, { metodo: 'PUT', cuerpo: { estado } }),
    onSuccess: (r) => {
      setError(null)
      void cliente.invalidateQueries({ queryKey: ['vehiculos'] })
      if (!r.cambio) return
      const base = `${vehiculo.patente}: ${rotuloEstado(r.estado)}.`
      if (r.estado === 'entregado') alCambiarEstado(`${base} Se cerró la orden y no se avisa al cliente.`)
      else if (r.avisado) alCambiarEstado(`${base} Cliente avisado.`)
      else alCambiarEstado(`${base} El cliente no recibió el aviso: escribile vos.`)
    },
    onError: (e) => setError(mensajeDe(e, 'No pudimos cambiar el estado. Probá de nuevo.')),
  })

  const nombre = vehiculo.cliente.nombre ?? vehiculo.cliente.telefono

  return (
    <Card>
      <CardContent className="space-y-3">
        <div>
          <p className="font-medium">
            {vehiculo.patente}
            {descripcion(vehiculo) && <span className="font-normal"> · {descripcion(vehiculo)}</span>}
          </p>
          <p className="text-sm text-muted-foreground">{nombre}</p>
        </div>
        <EstadoOrden vehiculo={vehiculo} />
        <p className="text-sm text-muted-foreground">
          {vehiculo.ultimoService ? `Último service: ${fechaCorta(vehiculo.ultimoService)}` : 'Sin service registrado'}
          {vehiculo.km !== null && ` · ${vehiculo.km} km`}
        </p>
        <div className="grid grid-cols-2 gap-2" role="group" aria-label={`Cambiar estado de ${vehiculo.patente}`}>
          {ESTADOS.map((e) => (
            <Button
              key={e.valor}
              variant={actual === e.valor ? 'default' : 'outline'}
              size="sm"
              disabled={cambiar.isPending || actual === e.valor}
              onClick={() => cambiar.mutate(e.valor)}
              aria-label={`${e.rotulo} (${vehiculo.patente})`}
            >
              {e.rotulo}
            </Button>
          ))}
        </div>
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        {registrando ? (
          <RegistrarService vehiculo={vehiculo} alTerminar={() => setRegistrando(false)} />
        ) : (
          <Button variant="outline" className="w-full" onClick={() => setRegistrando(true)} aria-label={`Registrar service de ${vehiculo.patente}`}>
            Registrar service
          </Button>
        )}
      </CardContent>
    </Card>
  )
}

const VACIO = { patente: '', telefono: '', nombre: '', marca: '', modelo: '', anio: '', km: '' }

/** Alta de vehículo (T2): el cliente nuevo queda sin consentimiento hasta que acepte avisos por WhatsApp. */
function AltaVehiculo({ patenteInicial, alTerminar }: { patenteInicial: string; alTerminar: () => void }) {
  const cliente = useQueryClient()
  const [datos, setDatos] = useState({ ...VACIO, patente: patenteInicial })
  const [error, setError] = useState<string | null>(null)
  const poner = (campo: keyof typeof VACIO, valor: string) => {
    setDatos((d) => ({ ...d, [campo]: valor }))
    setError(null)
  }

  const crear = useMutation({
    mutationFn: () =>
      pedir('/api/taller/vehiculos', {
        cuerpo: {
          patente: datos.patente,
          telefono: datos.telefono,
          nombre: datos.nombre || null,
          marca: datos.marca || null,
          modelo: datos.modelo || null,
          anio: datos.anio === '' ? null : Number(datos.anio),
          km: datos.km === '' ? null : Number(datos.km),
        },
      }),
    onSuccess: () => {
      void cliente.invalidateQueries({ queryKey: ['vehiculos'] })
      alTerminar()
    },
    onError: (e) => setError(mensajeDe(e, 'No pudimos crear el vehículo. Probá de nuevo.')),
  })

  const campo = (id: keyof typeof VACIO, rotulo: string, tipo = 'text', modo?: 'numeric' | 'tel') => (
    <div className="space-y-1">
      <Label htmlFor={`alta-${id}`}>{rotulo}</Label>
      <Input id={`alta-${id}`} type={tipo} inputMode={modo} value={datos[id]} onChange={(e) => poner(id, e.target.value)} />
    </div>
  )

  return (
    <Card>
      <CardContent className="space-y-3">
        <h2 className="font-medium">Nuevo vehículo</h2>
        {campo('patente', 'Patente')}
        {campo('telefono', 'Teléfono del cliente (con código de país)', 'tel', 'tel')}
        {campo('nombre', 'Nombre del cliente (opcional)')}
        {campo('marca', 'Marca (opcional)')}
        {campo('modelo', 'Modelo (opcional)')}
        {campo('anio', 'Año (opcional)', 'number', 'numeric')}
        {campo('km', 'Kilometraje (opcional)', 'number', 'numeric')}
        <p className="text-xs text-muted-foreground">Si el cliente es nuevo, no recibe avisos hasta que los acepte por WhatsApp.</p>
        {error && (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        )}
        <div className="grid grid-cols-2 gap-2">
          <Button variant="outline" disabled={crear.isPending} onClick={alTerminar}>
            Cancelar
          </Button>
          <Button disabled={crear.isPending || datos.patente.trim() === '' || datos.telefono.trim() === ''} onClick={() => crear.mutate()}>
            Crear vehículo
          </Button>
        </div>
      </CardContent>
    </Card>
  )
}

/** Importación CSV (A7): nunca da consentimiento; las filas inválidas se rechazan y se informan con número y motivo. */
function ImportarVehiculos() {
  const cliente = useQueryClient()
  const entrada = useRef<HTMLInputElement>(null)
  const [errorArchivo, setErrorArchivo] = useState<string | null>(null)

  const importar = useMutation({
    mutationFn: (csv: string) => pedir<ResultadoImportacion>('/api/taller/vehiculos/importar', { cuerpo: csv, tipoContenido: 'text/csv' }),
    onSuccess: () => void cliente.invalidateQueries({ queryKey: ['vehiculos'] }),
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
  const error = errorArchivo ?? (importar.isError ? mensajeDe(importar.error, 'No pudimos importar el archivo. Probá de nuevo.') : null)

  return (
    <Card>
      <CardContent className="space-y-3">
        <h2 className="font-medium">Importar vehículos desde CSV</h2>
        <p className="text-sm text-muted-foreground">
          Columnas: patente y telefono (con código de país) son obligatorias; nombre, marca, modelo, anio, km y ultimo_service (aaaa-mm-dd o dd/mm/aaaa) son opcionales.
          Los clientes nuevos no reciben avisos hasta que acepten por WhatsApp: la importación nunca les da el consentimiento. Las patentes que ya existen no se modifican.
        </p>
        <input ref={entrada} type="file" accept=".csv,text/csv" className="hidden" aria-label="Archivo CSV de vehículos" onChange={(e) => void elegir(e)} />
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
            {resultado.creados > 0 && <p className="text-muted-foreground">Los clientes nuevos quedaron sin consentimiento: no reciben avisos hasta aceptar por WhatsApp.</p>}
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

/** Vehículos (A7): buscar, ver estado y último service, cambiar estado, registrar service, alta e importación. */
export function Vehiculos() {
  const [texto, setTexto] = useState('')
  const [buscar, setBuscar] = useState('')
  const [alta, setAlta] = useState<string | null>(null)
  const [resultado, setResultado] = useState<string | null>(null)

  const consulta = useQuery({
    queryKey: ['vehiculos', buscar],
    queryFn: () => pedir<Vehiculo[]>(`/api/taller/vehiculos${buscar ? `?buscar=${encodeURIComponent(buscar)}` : ''}`),
    refetchInterval: 30_000,
  })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Vehículos</h1>
      <form
        className="flex gap-2"
        role="search"
        onSubmit={(e) => {
          e.preventDefault()
          setBuscar(texto.trim())
          setResultado(null)
        }}
      >
        <Input aria-label="Buscar por patente o cliente" placeholder="Patente o cliente" value={texto} onChange={(e) => setTexto(e.target.value)} />
        <Button type="submit">Buscar</Button>
      </form>

      {resultado && (
        <p role="status" className="rounded-lg border p-2 text-sm">
          {resultado}
        </p>
      )}

      {alta === null ? (
        <Button variant="outline" className="w-full" onClick={() => setAlta(buscar)}>
          Nuevo vehículo
        </Button>
      ) : (
        <AltaVehiculo patenteInicial={alta} alTerminar={() => setAlta(null)} />
      )}

      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar los vehículos. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data?.length === 0 && (
        <div className="space-y-2">
          <p className="text-sm text-muted-foreground">{buscar ? `No hay vehículos para "${buscar}".` : 'Todavía no hay vehículos.'}</p>
          {buscar && alta === null && (
            <Button className="w-full" onClick={() => setAlta(buscar)}>
              Crear vehículo con la patente {buscar.toUpperCase()}
            </Button>
          )}
        </div>
      )}
      {consulta.data?.map((v) => <TarjetaVehiculo key={v.id} vehiculo={v} alCambiarEstado={setResultado} />)}

      <ImportarVehiculos />
    </section>
  )
}
