import { useQuery } from '@tanstack/react-query'
import { pedir } from '@/api/api'
import type { Yo } from '@/api/tipos'
import { useSesion } from './Sesion'

export function useYo() {
  const { sesion } = useSesion()
  return useQuery({
    queryKey: ['yo', sesion?.user.id],
    queryFn: () => pedir<Yo>('/api/yo'),
    enabled: sesion !== null,
    retry: false,
    staleTime: 5 * 60_000,
  })
}
