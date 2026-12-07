import { Navigate, Outlet } from 'react-router'
import { useOrganization } from './organizationContext'

export function RequireOrganization() {
  const { activeOrganization, isLoading } = useOrganization()

  if (isLoading) return <p className="p-8 text-zinc-600">Loading…</p>
  if (!activeOrganization) return <Navigate to="/organizations" replace />
  return <Outlet />
}