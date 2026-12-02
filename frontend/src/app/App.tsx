import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { HealthStatus } from '../features/health/HealthStatus'

const queryClient = new QueryClient()

export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <main className="min-h-screen bg-zinc-100 p-8 text-zinc-800">
        <h1 className="mb-4 text-2xl font-semibold">EnterpriseFlow</h1>
        <HealthStatus />
      </main>
    </QueryClientProvider>
  )
}