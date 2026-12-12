import { createClient, type SupabaseClient } from '@supabase/supabase-js'

const url = import.meta.env.VITE_SUPABASE_URL
const clave = import.meta.env.VITE_SUPABASE_ANON_KEY

/** Supabase se usa solo para Auth; el panel nunca consulta la base. */
export const supabaseConfigurado = Boolean(url && clave)

export const supabase: SupabaseClient | null = supabaseConfigurado ? createClient(url!, clave!) : null
