import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useState } from 'react'
import { pedir } from '@/api/api'
import { ErrorApi } from '@/api/cliente'
import type { MiembroDelEquipo, Negocio, TipoNegocio } from '@/api/tipos'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Label } from '@/components/ui/label'
import { formularioAInfo, infoAFormulario, rotuloDeClave, type FormInfo, type Rango } from './infoNegocio'

const clasesTexto = 'min-h-20 w-full rounded-lg border bg-background px-2.5 py-2 text-sm disabled:opacity-60'

function Campo({ id, etiqueta, children }: { id: string; etiqueta: string; children: React.ReactNode }) {
  return (
    <div className="space-y-1">
      <Label htmlFor={id}>{etiqueta}</Label>
      {children}
    </div>
  )
}

function FilaDeHorario({ id, etiqueta, valor, alCambiar, editable }: { id: string; etiqueta: string; valor: Rango; alCambiar: (r: Rango) => void; editable: boolean }) {
  return (
    <div className="space-y-1">
      <p className="text-sm font-medium">{etiqueta}</p>
      <div className="grid grid-cols-2 gap-2">
        <Input id={`${id}-abre`} aria-label={`${etiqueta}: abre`} placeholder="08:00" inputMode="numeric" maxLength={5} disabled={!editable} value={valor.abre} onChange={(e) => alCambiar({ ...valor, abre: e.target.value })} />
        <Input id={`${id}-cierra`} aria-label={`${etiqueta}: cierra`} placeholder="24:00" inputMode="numeric" maxLength={5} disabled={!editable} value={valor.cierra} onChange={(e) => alCambiar({ ...valor, cierra: e.target.value })} />
      </div>
      {valor.sinEntender !== null && (
        <p className="text-xs text-muted-foreground">
          Valor actual: "{valor.sinEntender}". No se entiende como horario: si completás abre y cierra se reemplaza; si no, se conserva.
        </p>
      )}
    </div>
  )
}

function Formulario({ negocio, esDueno }: { negocio: Negocio; esDueno: boolean }) {
  const cliente = useQueryClient()
  const tipo = negocio.tipo
  const [f, setF] = useState<FormInfo>(() => infoAFormulario(negocio.info, tipo))
  const [error, setError] = useState<string | null>(null)
  const [guardado, setGuardado] = useState(false)

  const guardar = useMutation({
    mutationFn: (info: Record<string, unknown>) => pedir('/api/negocio/info', { metodo: 'PUT', cuerpo: info }),
    onSuccess: () => {
      setGuardado(true)
      void cliente.invalidateQueries({ queryKey: ['negocio'] })
    },
    onError: (e) => setError(e instanceof ErrorApi ? e.message : 'No pudimos guardar. Probá de nuevo.'),
  })

  const cambiar = (parcial: Partial<FormInfo>) => {
    setF((x) => ({ ...x, ...parcial }))
    setError(null)
    setGuardado(false)
  }

  const enviar = (e: React.FormEvent) => {
    e.preventDefault()
    const r = formularioAInfo(negocio.info, f, tipo)
    if ('error' in r) {
      setError(r.error)
      return
    }
    setError(null)
    guardar.mutate(r.info)
  }

  const quitar = <T,>(lista: T[], i: number) => lista.filter((_, j) => j !== i)
  const cambiarItem = <T,>(lista: T[], i: number, nuevo: T) => lista.map((x, j) => (j === i ? nuevo : x))

  return (
    <form onSubmit={enviar} className="space-y-4">
      <Card>
        <CardContent className="space-y-3">
          <h2 className="font-medium">Dirección y horarios</h2>
          <Campo id="direccion" etiqueta="Dirección">
            <Input id="direccion" disabled={!esDueno} value={f.direccion} onChange={(e) => cambiar({ direccion: e.target.value })} />
          </Campo>
          <p className="text-xs text-muted-foreground">Horarios en formato HH:MM. Si cierra a la medianoche, poné 24:00. Dejalos vacíos si ese día no abre.</p>
          <FilaDeHorario id="lunvie" etiqueta="Lunes a viernes" valor={f.lunVie} editable={esDueno} alCambiar={(lunVie) => cambiar({ lunVie })} />
          <FilaDeHorario id="sabdom" etiqueta="Sábado y domingo" valor={f.sabDom} editable={esDueno} alCambiar={(sabDom) => cambiar({ sabDom })} />
        </CardContent>
      </Card>

      {tipo === 'padel' && (
        <>
          <Card>
            <CardContent className="space-y-3">
              <h2 className="font-medium">Canchas y turnos</h2>
              <Campo id="duracion" etiqueta="Duración del turno (minutos)">
                <Input id="duracion" type="number" inputMode="numeric" disabled={!esDueno} value={f.duracion} onChange={(e) => cambiar({ duracion: e.target.value })} />
              </Campo>
              <p className="text-sm font-medium">Canchas</p>
              {f.canchas.length === 0 && <p className="text-sm text-muted-foreground">Sin canchas cargadas.</p>}
              {f.canchas.map((c, i) => (
                <div key={i} className="flex gap-2">
                  <Input aria-label={`Nombre de la cancha ${i + 1}`} disabled={!esDueno} value={c} onChange={(e) => cambiar({ canchas: cambiarItem(f.canchas, i, e.target.value) })} />
                  {esDueno && (
                    <Button type="button" variant="ghost" size="sm" aria-label={`Quitar cancha ${i + 1}`} onClick={() => cambiar({ canchas: quitar(f.canchas, i) })}>
                      Quitar
                    </Button>
                  )}
                </div>
              ))}
              {esDueno && (
                <Button type="button" variant="outline" className="w-full" onClick={() => cambiar({ canchas: [...f.canchas, `Cancha ${f.canchas.length + 1}`] })}>
                  Agregar cancha
                </Button>
              )}
            </CardContent>
          </Card>

          <Card>
            <CardContent className="space-y-3">
              <h2 className="font-medium">Precios</h2>
              {f.precios.length === 0 && <p className="text-sm text-muted-foreground">Sin precios cargados.</p>}
              {f.precios.map((p, i) => (
                <div key={i} className="space-y-2 rounded-lg border p-2">
                  <Input aria-label={`Franja del precio ${i + 1}`} placeholder="lun-vie hasta 17" disabled={!esDueno} value={p.franja} onChange={(e) => cambiar({ precios: cambiarItem(f.precios, i, { ...p, franja: e.target.value }) })} />
                  <Input aria-label={`Precio ${i + 1} en pesos`} placeholder="28000" inputMode="numeric" disabled={!esDueno} value={p.precio} onChange={(e) => cambiar({ precios: cambiarItem(f.precios, i, { ...p, precio: e.target.value }) })} />
                  {esDueno && (
                    <Button type="button" variant="ghost" size="sm" aria-label={`Quitar precio ${i + 1}`} onClick={() => cambiar({ precios: quitar(f.precios, i) })}>
                      Quitar
                    </Button>
                  )}
                </div>
              ))}
              {esDueno && (
                <Button type="button" variant="outline" className="w-full" onClick={() => cambiar({ precios: [...f.precios, { franja: '', precio: '' }] })}>
                  Agregar precio
                </Button>
              )}
            </CardContent>
          </Card>

          <Card>
            <CardContent className="space-y-3">
              <h2 className="font-medium">Clases y otros servicios</h2>
              <Campo id="clases" etiqueta="Clases">
                <textarea id="clases" className={clasesTexto} disabled={!esDueno} value={f.clases} onChange={(e) => cambiar({ clases: e.target.value })} />
              </Campo>
              <Campo id="otros" etiqueta="Otros datos del club">
                <textarea id="otros" className={clasesTexto} disabled={!esDueno} value={f.otros} onChange={(e) => cambiar({ otros: e.target.value })} />
              </Campo>
            </CardContent>
          </Card>
        </>
      )}

      <Card>
        <CardContent className="space-y-3">
          <h2 className="font-medium">Preguntas frecuentes</h2>
          {f.preguntas.length === 0 && <p className="text-sm text-muted-foreground">Sin preguntas cargadas.</p>}
          {f.preguntas.map((q, i) => (
            <div key={i} className="space-y-2 rounded-lg border p-2">
              <Input aria-label={`Pregunta ${i + 1}`} placeholder="¿Hay estacionamiento?" disabled={!esDueno} value={q.p} onChange={(e) => cambiar({ preguntas: cambiarItem(f.preguntas, i, { ...q, p: e.target.value }) })} />
              <textarea aria-label={`Respuesta ${i + 1}`} className={clasesTexto} disabled={!esDueno} value={q.r} onChange={(e) => cambiar({ preguntas: cambiarItem(f.preguntas, i, { ...q, r: e.target.value }) })} />
              {esDueno && (
                <Button type="button" variant="ghost" size="sm" aria-label={`Quitar pregunta ${i + 1}`} onClick={() => cambiar({ preguntas: quitar(f.preguntas, i) })}>
                  Quitar
                </Button>
              )}
            </div>
          ))}
          {esDueno && (
            <Button type="button" variant="outline" className="w-full" onClick={() => cambiar({ preguntas: [...f.preguntas, { p: '', r: '' }] })}>
              Agregar pregunta
            </Button>
          )}
        </CardContent>
      </Card>

      <Card>
        <CardContent className="space-y-3">
          <h2 className="font-medium">{tipo === 'taller' ? 'Servicios, marcas y otros datos' : 'Otros datos'}</h2>
          {tipo === 'taller' && <p className="text-xs text-muted-foreground">Por ejemplo: servicios que hace, servicios que no hace, marcas que atiende.</p>}
          {f.extras.length === 0 && <p className="text-sm text-muted-foreground">Sin datos adicionales.</p>}
          {f.extras.map((x, i) => (
            <div key={i} className="space-y-2 rounded-lg border p-2">
              {x.nueva ? (
                <Input aria-label={`Nombre del dato ${i + 1}`} placeholder="Nombre (por ejemplo: servicios)" value={x.clave} onChange={(e) => cambiar({ extras: cambiarItem(f.extras, i, { ...x, clave: e.target.value }) })} />
              ) : (
                <p className="text-sm font-medium">{rotuloDeClave(x.clave)}</p>
              )}
              <textarea aria-label={`Texto del dato ${x.nueva ? i + 1 : rotuloDeClave(x.clave)}`} className={clasesTexto} disabled={!esDueno} value={x.texto} onChange={(e) => cambiar({ extras: cambiarItem(f.extras, i, { ...x, texto: e.target.value }) })} />
              {esDueno && (
                <Button type="button" variant="ghost" size="sm" aria-label={`Quitar dato ${x.nueva ? i + 1 : rotuloDeClave(x.clave)}`} onClick={() => cambiar({ extras: quitar(f.extras, i) })}>
                  Quitar
                </Button>
              )}
            </div>
          ))}
          {esDueno && (
            <Button type="button" variant="outline" className="w-full" onClick={() => cambiar({ extras: [...f.extras, { clave: '', texto: '', nueva: true }] })}>
              Agregar dato
            </Button>
          )}
        </CardContent>
      </Card>

      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {guardado && (
        <p role="status" className="text-sm">
          Guardado. El asistente usa estos datos desde su próxima respuesta.
        </p>
      )}
      {esDueno && (
        <Button type="submit" className="w-full" disabled={guardar.isPending}>
          {guardar.isPending ? 'Guardando...' : 'Guardar cambios'}
        </Button>
      )}
    </form>
  )
}

function Equipo() {
  const consulta = useQuery({ queryKey: ['staff'], queryFn: () => pedir<MiembroDelEquipo[]>('/api/staff') })
  return (
    <Card>
      <CardContent className="space-y-2">
        <h2 className="font-medium">Equipo</h2>
        {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
        {consulta.isError && (
          <p role="alert" className="text-sm text-destructive">
            No pudimos cargar el equipo.
          </p>
        )}
        <ul className="divide-y text-sm">
          {consulta.data?.map((m) => (
            <li key={m.id} className="flex items-start justify-between gap-2 py-2">
              <span>
                {m.nombre} <span className="text-muted-foreground">({m.rol === 'dueno' ? 'dueño' : 'staff'})</span>
              </span>
              <span className={m.recibeAlertas ? 'font-medium' : 'text-muted-foreground'}>{m.recibeAlertas ? 'Recibe alertas por WhatsApp' : 'No recibe alertas'}</span>
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  )
}

/** Mi negocio (A9): el dueño edita lo que usa el asistente; el staff lo ve en solo lectura. */
export function MiNegocio({ tipo, esDueno }: { tipo: TipoNegocio; esDueno: boolean }) {
  const consulta = useQuery({ queryKey: ['negocio'], queryFn: () => pedir<Negocio>('/api/negocio') })

  return (
    <section className="space-y-4">
      <h1 className="text-lg font-semibold">Mi negocio</h1>
      <p className="text-sm text-muted-foreground">
        {esDueno
          ? 'Esto es lo que el asistente sabe de tu negocio. Los cambios valen desde su próxima respuesta.'
          : 'Esto es lo que el asistente sabe de tu negocio. Solo el dueño puede cambiarlo.'}
      </p>
      {consulta.isPending && <p className="text-sm text-muted-foreground">Cargando...</p>}
      {consulta.isError && (
        <p role="alert" className="text-sm text-destructive">
          No pudimos cargar los datos del negocio. Probá de nuevo en un momento.
        </p>
      )}
      {consulta.data && <Formulario key={consulta.data.id} negocio={{ ...consulta.data, tipo }} esDueno={esDueno} />}
      <Equipo />
    </section>
  )
}
