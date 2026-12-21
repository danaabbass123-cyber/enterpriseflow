import { useQuery } from '@tanstack/react-query'
import { getIsPlatformAdmin } from './platformApi'

// Only to show or hide the Platform link and page. The API checks every request again.
export function usePlatformAdmin() {
  const { data, isPending } = useQuery({
    queryKey: ['platform', 'me'],
    queryFn: getIsPlatformAdmin,
    staleTime: 5 * 60 * 1000,
    retry: false,
  })
  return { isPlatformAdmin: data ?? false, isPending }
}