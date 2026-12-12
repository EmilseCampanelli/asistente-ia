import type { TipoNegocio } from '@/api/tipos'

/**
 * Conversión entre `negocios.info` (el JSON que lee el asistente) y el formulario de Mi negocio.
 * Lo que el formulario no conoce se conserva tal cual: solo se tocan las claves que se editan.
 * El formato de pádel es el de 002 (horario "lun-vie"/"sab-dom" como "HH:MM-HH:MM", duracion_turno_min, canchas, precios),
 * el que valida crear_solicitud_turno.
 */

export type Info = Record<string, unknown>

export interface Rango {
  abre: string
  cierra: string
  /** Valor actual que no se entiende como "HH:MM-HH:MM": se conserva si no se completa el rango. */
  sinEntender: string | null
}

export interface FormInfo {
  direccion: string
  lunVie: Rango
  sabDom: Rango
  duracion: string
  canchas: string[]
  precios: { franja: string; precio: string }[]
  clases: string
  otros: string
  preguntas: { p: string; r: string }[]
  /** Datos de texto con otro nombre (por ejemplo los servicios de un taller). */
  extras: { clave: string; texto: string; nueva: boolean }[]
}

export const MAX_LARGO_INFO = 20_000

const CLAVES_DEL_RUBRO: Record<TipoNegocio, string[]> = {
  padel: ['direccion', 'horario', 'duracion_turno_min', 'canchas', 'precios', 'clases', 'otros', 'preguntas_frecuentes'],
  taller: ['direccion', 'horario', 'preguntas_frecuentes'],
}

const esObjeto = (v: unknown): v is Record<string, unknown> => typeof v === 'object' && v !== null && !Array.isArray(v)
const texto = (v: unknown): string => (typeof v === 'string' ? v : '')

function leerRango(v: unknown): Rango {
  if (typeof v === 'string') {
    const m = /^\s*(\d{1,2}:\d{2})\s*-\s*(\d{1,2}:\d{2})\s*$/.exec(v)
    if (m) return { abre: m[1].padStart(5, '0'), cierra: m[2].padStart(5, '0'), sinEntender: null }
    if (v.trim() !== '') return { abre: '', cierra: '', sinEntender: v }
  }
  return { abre: '', cierra: '', sinEntender: null }
}

export function infoAFormulario(info: Info, tipo: TipoNegocio): FormInfo {
  const horario = esObjeto(info.horario) ? info.horario : {}
  const conocidas = CLAVES_DEL_RUBRO[tipo]
  return {
    direccion: texto(info.direccion),
    lunVie: leerRango(horario['lun-vie']),
    sabDom: leerRango(horario['sab-dom']),
    duracion: typeof info.duracion_turno_min === 'number' ? String(info.duracion_turno_min) : '',
    canchas: Array.isArray(info.canchas) ? info.canchas.filter((c): c is string => typeof c === 'string') : [],
    precios: Array.isArray(info.precios)
      ? info.precios.filter(esObjeto).map((p) => ({ franja: texto(p.franja), precio: typeof p.precio === 'number' ? String(p.precio) : texto(p.precio) }))
      : [],
    clases: texto(info.clases),
    otros: texto(info.otros),
    preguntas: Array.isArray(info.preguntas_frecuentes) ? info.preguntas_frecuentes.filter(esObjeto).map((q) => ({ p: texto(q.p), r: texto(q.r) })) : [],
    extras: Object.entries(info)
      .filter(([clave, valor]) => !conocidas.includes(clave) && typeof valor === 'string')
      .map(([clave, valor]) => ({ clave, texto: valor as string, nueva: false })),
  }
}

/** "09:00" -> 540; "24:00" solo vale como cierre. */
function minutos(hora: string, esCierre: boolean): number | null {
  const m = /^(\d{2}):(\d{2})$/.exec(hora)
  if (!m) return null
  const h = Number(m[1])
  const min = Number(m[2])
  if (min > 59 || h > 24 || (h === 24 && (min !== 0 || !esCierre))) return null
  return h * 60 + min
}

function rangoATexto(r: Rango, nombre: string): { valor?: string; error?: string } {
  const abre = r.abre.trim()
  const cierra = r.cierra.trim()
  if (abre === '' && cierra === '') return r.sinEntender !== null ? { valor: r.sinEntender } : {}
  if (abre === '' || cierra === '') return { error: `${nombre}: completá a qué hora abre y a qué hora cierra, o dejá las dos vacías.` }
  const a = minutos(abre, false)
  const c = minutos(cierra, true)
  if (a === null || c === null) return { error: `${nombre}: usá el formato HH:MM, por ejemplo 08:00 (la medianoche de cierre es 24:00).` }
  if (c <= a) return { error: `${nombre}: el cierre tiene que ser después de la apertura.` }
  return { valor: `${abre}-${cierra}` }
}

export function normalizarClave(clave: string): string {
  return clave
    .trim()
    .toLowerCase()
    .normalize('NFD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[^a-z0-9]+/g, '_')
    .replace(/^_+|_+$/g, '')
}

export function rotuloDeClave(clave: string): string {
  const t = clave.replace(/_/g, ' ')
  return t.charAt(0).toUpperCase() + t.slice(1)
}

/** Arma el `info` completo a enviar (reemplaza el anterior) o devuelve el primer error a mostrar. */
export function formularioAInfo(original: Info, f: FormInfo, tipo: TipoNegocio): { info: Info } | { error: string } {
  const conocidas = CLAVES_DEL_RUBRO[tipo]
  const info: Info = { ...original }
  const poner = (clave: string, valor: unknown) => {
    if (valor === '' || valor === undefined || (Array.isArray(valor) && valor.length === 0)) delete info[clave]
    else info[clave] = valor
  }

  poner('direccion', f.direccion.trim())

  const lunVie = rangoATexto(f.lunVie, 'Lunes a viernes')
  const sabDom = rangoATexto(f.sabDom, 'Sábado y domingo')
  if (lunVie.error) return { error: lunVie.error }
  if (sabDom.error) return { error: sabDom.error }
  const horario: Record<string, unknown> = esObjeto(original.horario) ? { ...original.horario } : {}
  for (const [clave, r] of [['lun-vie', lunVie], ['sab-dom', sabDom]] as const) {
    if (r.valor) horario[clave] = r.valor
    else delete horario[clave]
  }
  if (Object.keys(horario).length > 0) info.horario = horario
  else if (original.horario === undefined || esObjeto(original.horario)) delete info.horario

  if (tipo === 'padel') {
    const duracion = f.duracion.trim()
    if (!/^\d+$/.test(duracion) || Number(duracion) < 15 || Number(duracion) > 480)
      return { error: 'Duración del turno: indicá los minutos, entre 15 y 480 (por ejemplo 90).' }
    info.duracion_turno_min = Number(duracion)

    const canchas = f.canchas.map((c) => c.trim()).filter((c) => c !== '')
    if (new Set(canchas.map((c) => c.toLowerCase())).size !== canchas.length) return { error: 'Canchas: hay nombres repetidos.' }
    poner('canchas', canchas)

    const precios: { franja: string; precio: number }[] = []
    for (const p of f.precios) {
      const franja = p.franja.trim()
      const precio = p.precio.trim()
      if (franja === '' && precio === '') continue
      if (franja === '' || !/^\d+$/.test(precio)) return { error: 'Precios: cada fila necesita una franja (por ejemplo "lun-vie hasta 17") y un precio en pesos, solo números.' }
      precios.push({ franja, precio: Number(precio) })
    }
    poner('precios', precios)
    poner('clases', f.clases.trim())
    poner('otros', f.otros.trim())
  }

  const preguntas: { p: string; r: string }[] = []
  for (const q of f.preguntas) {
    const p = q.p.trim()
    const r = q.r.trim()
    if (p === '' && r === '') continue
    if (p === '' || r === '') return { error: 'Preguntas frecuentes: cada una necesita la pregunta y la respuesta.' }
    preguntas.push({ p, r })
  }
  poner('preguntas_frecuentes', preguntas)

  // Datos de texto con otro nombre: se reescriben todos desde el formulario; lo que no es texto no se toca.
  for (const [clave, valor] of Object.entries(original)) if (!conocidas.includes(clave) && typeof valor === 'string') delete info[clave]
  const usadas = new Set<string>()
  for (const e of f.extras) {
    const clave = e.nueva ? normalizarClave(e.clave) : e.clave
    const t = e.texto.trim()
    if (clave === '' && t === '') continue
    if (clave === '' || t === '') return { error: 'Otros datos: cada uno necesita un nombre y un texto.' }
    if (conocidas.includes(clave) || usadas.has(clave) || (e.nueva && clave in original && typeof original[clave] !== 'string'))
      return { error: `Otros datos: el nombre "${rotuloDeClave(clave)}" ya existe o está reservado.` }
    usadas.add(clave)
    info[clave] = t
  }

  if (JSON.stringify(info).length > MAX_LARGO_INFO) return { error: `La información es demasiado larga (máximo ${MAX_LARGO_INFO} caracteres).` }
  return { info }
}
