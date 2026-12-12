export type TipoNegocio = 'padel' | 'taller'
export type Rol = 'dueno' | 'staff'

export interface Yo {
  usuario: { id: string; nombre: string | null }
  rol: Rol
  negocio: { id: string; nombre: string; tipo: TipoNegocio }
}
