import { useAuth } from '../auth/authContext'
import { HealthStatus } from '../health/HealthStatus'
import { useOrganization } from '../organizations/organizationContext'

export function HomePage() {
  const { user } = useAuth()
  const { activeOrganization } = useOrganization()

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-4">
      <h1 className="text-2xl font-semibold">Welcome, {user?.name}</h1>
      <p className="text-zinc-600">
        You are working in <strong>{activeOrganization?.name}</strong> as <strong>{activeOrganization?.role}</strong>.
      </p>
      <HealthStatus />
    </div>
  )
}