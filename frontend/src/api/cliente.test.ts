import { describe, expect, it, vi } from 'vitest'
import { crearClienteApi, ErrorApi } from './cliente'
import type { Yo } from './tipos'

const yoFalso: Yo = { usuario: { id: 'u1', nombre: 'Ana' }, rol: 'dueno', negocio: { id: 'n1', nombre: 'Club de prueba', tipo: 'padel' } }

function respuesta(estado: number, cuerpo?: unknown) {
  return new Response(cuerpo === undefined ? null : JSON.stringify(cuerpo), { status: estado })
}

describe('cliente de API', () => {
  it('manda el token de la sesión como Bearer y devuelve el JSON', async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuesta(200, yoFalso))
    const pedir = crearClienteApi({ urlBase: 'http://api.test/', obtenerToken: async () => 'token-de-prueba', fetchFn })

    const yo = await pedir<Yo>('/api/yo')

    expect(yo.negocio.tipo).toBe('padel')
    const [url, init] = fetchFn.mock.calls[0] as [string, RequestInit]
    expect(url).toBe('http://api.test/api/yo')
    expect((init.headers as Record<string, string>).Authorization).toBe('Bearer token-de-prueba')
  })

  it('sin sesión no llama a la API y falla con 401', async () => {
    const fetchFn = vi.fn()
    const pedir = crearClienteApi({ urlBase: 'http://api.test', obtenerToken: async () => null, fetchFn })

    await expect(pedir('/api/yo')).rejects.toMatchObject({ estado: 401 })
    expect(fetchFn).not.toHaveBeenCalled()
  })

  it('convierte los errores de la API en ErrorApi con el estado', async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuesta(403))
    const pedir = crearClienteApi({ urlBase: 'http://api.test', obtenerToken: async () => 't', fetchFn })

    const error = await pedir('/api/yo').catch((e: unknown) => e)
    expect(error).toBeInstanceOf(ErrorApi)
    expect((error as ErrorApi).estado).toBe(403)
  })

  it('en un 409 usa el mensaje que explica la API (quién lo resolvió)', async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuesta(409, { error: 'El pedido ya no está pendiente. Ya lo resolvió Beto.' }))
    const pedir = crearClienteApi({ urlBase: 'http://api.test', obtenerToken: async () => 't', fetchFn })

    const error = await pedir('/api/x', { cuerpo: {} }).catch((e: unknown) => e)
    expect(error).toMatchObject({ estado: 409, message: 'El pedido ya no está pendiente. Ya lo resolvió Beto.' })
  })

  it('manda el cuerpo como JSON con POST', async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuesta(200, {}))
    const pedir = crearClienteApi({ urlBase: 'http://api.test', obtenerToken: async () => 't', fetchFn })

    await pedir('/api/x', { cuerpo: { mensaje: 'hola' } })

    const [, init] = fetchFn.mock.calls[0] as [string, RequestInit]
    expect(init.method).toBe('POST')
    expect(init.body).toBe('{"mensaje":"hola"}')
  })

  it('con tipoContenido manda el texto crudo, sin convertirlo a JSON', async () => {
    const fetchFn = vi.fn().mockResolvedValue(respuesta(200, {}))
    const pedir = crearClienteApi({ urlBase: 'http://api.test', obtenerToken: async () => 't', fetchFn })

    await pedir('/api/contactos/importar', { cuerpo: 'telefono,nombre\n5491100000001,Ana', tipoContenido: 'text/csv' })

    const [, init] = fetchFn.mock.calls[0] as [string, RequestInit]
    expect((init.headers as Record<string, string>)['Content-Type']).toBe('text/csv')
    expect(init.body).toBe('telefono,nombre\n5491100000001,Ana')
  })
})
