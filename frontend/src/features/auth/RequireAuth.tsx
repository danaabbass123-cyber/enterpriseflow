import { Navigate, Outlet } from 'react-router'
import { useAuth } from './authContext'

export function RequireAuth() {
  const { user, isLoading } = useAuth()

  if (isLoading) return <p className="p-8 text-zinc-600">Loading…</p>
  if (!user) return <Navigate to="/sign-in" replace />
  return <Outlet />
}