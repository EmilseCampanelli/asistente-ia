import { crearClienteApi } from './cliente'
import { supabase } from '@/auth/supabase'

export const urlApi = import.meta.env.VITE_API_URL ?? ''

export const pedir = crearClienteApi({
  urlBase: urlApi,
  obtenerToken: async () => (await supabase?.auth.getSession())?.data.session?.access_token ?? null,
})
