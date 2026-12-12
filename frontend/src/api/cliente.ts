export class ErrorApi extends Error {
  readonly estado: number

  constructor(estado: number, mensaje: string) {
    super(mensaje)
    this.estado = estado
  }
}

export interface OpcionesCliente {
  urlBase: string
  obtenerToken: () => Promise<string | null>
  fetchFn?: typeof fetch
}

export interface OpcionesPedido {
  metodo?: string
  cuerpo?: unknown
  /** Si se indica, `cuerpo` es un texto que se manda tal cual con este Content-Type (por ejemplo `text/csv`). */
  tipoContenido?: string
}

export type Pedir = <T>(ruta: string, opciones?: OpcionesPedido) => Promise<T>

/** Cliente de la API: agrega el token de la sesión en Authorization: Bearer. */
export function crearClienteApi({ urlBase, obtenerToken, fetchFn }: OpcionesCliente): Pedir {
  return async function pedir<T>(ruta: string, opciones: OpcionesPedido = {}): Promise<T> {
    const token = await obtenerToken()
    if (!token) throw new ErrorApi(401, 'No hay sesión iniciada')

    const cabeceras: Record<string, string> = { Authorization: `Bearer ${token}` }
    if (opciones.cuerpo !== undefined) cabeceras['Content-Type'] = opciones.tipoContenido ?? 'application/json'

    const llamar = fetchFn ?? fetch
    const respuesta = await llamar(`${urlBase.replace(/\/+$/, '')}${ruta}`, {
      method: opciones.metodo ?? (opciones.cuerpo === undefined ? 'GET' : 'POST'),
      headers: cabeceras,
      body: opciones.cuerpo === undefined ? undefined : opciones.tipoContenido ? String(opciones.cuerpo) : JSON.stringify(opciones.cuerpo),
    })

    if (!respuesta.ok) throw new ErrorApi(respuesta.status, await mensajeDeError(respuesta))
    if (respuesta.status === 204) return undefined as T
    return (await respuesta.json()) as T
  }
}

/** En 400, 409 y 422 la API explica el motivo en `error` (por ejemplo "Ya lo resolvió Ana"): se muestra tal cual. */
async function mensajeDeError(respuesta: Response): Promise<string> {
  const estado = respuesta.status
  if (estado === 400 || estado === 409 || estado === 422) {
    try {
      const cuerpo = (await respuesta.json()) as { error?: unknown }
      if (typeof cuerpo.error === 'string' && cuerpo.error) return cuerpo.error
    } catch {
      // sin cuerpo legible: se usa el mensaje genérico
    }
  }
  if (estado === 401) return 'Tu sesión venció. Volvé a entrar.'
  if (estado === 403) return 'Tu usuario no tiene acceso a ningún negocio.'
  if (estado === 404) return 'No se encontró lo que buscabas.'
  return 'Algo salió mal. Probá de nuevo en un momento.'
}
