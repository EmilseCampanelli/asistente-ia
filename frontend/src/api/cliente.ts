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
}

export type Pedir = <T>(ruta: string, opciones?: OpcionesPedido) => Promise<T>

/** Cliente de la API: agrega el token de la sesión en Authorization: Bearer. */
export function crearClienteApi({ urlBase, obtenerToken, fetchFn }: OpcionesCliente): Pedir {
  return async function pedir<T>(ruta: string, opciones: OpcionesPedido = {}): Promise<T> {
    const token = await obtenerToken()
    if (!token) throw new ErrorApi(401, 'No hay sesión iniciada')

    const cabeceras: Record<string, string> = { Authorization: `Bearer ${token}` }
    if (opciones.cuerpo !== undefined) cabeceras['Content-Type'] = 'application/json'

    const llamar = fetchFn ?? fetch
    const respuesta = await llamar(`${urlBase.replace(/\/+$/, '')}${ruta}`, {
      method: opciones.metodo ?? (opciones.cuerpo === undefined ? 'GET' : 'POST'),
      headers: cabeceras,
      body: opciones.cuerpo === undefined ? undefined : JSON.stringify(opciones.cuerpo),
    })

    if (!respuesta.ok) throw new ErrorApi(respuesta.status, mensajeDeError(respuesta.status))
    if (respuesta.status === 204) return undefined as T
    return (await respuesta.json()) as T
  }
}

function mensajeDeError(estado: number): string {
  if (estado === 401) return 'Tu sesión venció. Volvé a entrar.'
  if (estado === 403) return 'Tu usuario no tiene acceso a ningún negocio.'
  if (estado === 404) return 'No se encontró lo que buscabas.'
  return 'Algo salió mal. Probá de nuevo en un momento.'
}
