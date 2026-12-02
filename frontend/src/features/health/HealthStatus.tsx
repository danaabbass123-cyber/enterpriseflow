import { useQuery } from '@tanstack/react-query'
import { getHealth } from '../../services/api'

export function HealthStatus() {
  const { data, isPending, isError } = useQuery({
    queryKey: ['health'],
    queryFn: getHealth,
  })

  if (isPending) return <p className="text-zinc-600">Checking the API…</p>
  if (isError) return <p role="alert" className="text-red-700">Cannot reach the API.</p>

  return (
    <p>
      API status: <strong>{data}</strong>
    </p>
  )
}