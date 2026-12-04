import { useAuth } from '../auth/authContext'
import { HealthStatus } from '../health/HealthStatus'

export function HomePage() {
  const { user, signOut } = useAuth()

  return (
    <main className="min-h-screen bg-zinc-100 p-8 text-zinc-800">
      <div className="mx-auto flex max-w-3xl flex-col gap-4">
        <div className="flex flex-wrap items-center justify-between gap-4">
          <h1 className="text-2xl font-semibold">Welcome, {user?.name}</h1>
          <button type="button" onClick={() => void signOut()}
            className="h-11 rounded-lg border border-zinc-400 bg-white px-4 font-medium">
            Sign out
          </button>
        </div>
        <p className="text-zinc-600">Signed in as {user?.email}</p>
        <HealthStatus />
      </div>
    </main>
  )
}