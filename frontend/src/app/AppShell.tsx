import { NavLink, Outlet, useNavigate } from 'react-router'
import { useAuth } from '../features/auth/authContext'
import { useOrganization } from '../features/organizations/organizationContext'
import { usePermissions } from '../features/organizations/usePermissions'
import { NotificationBell } from '../features/notifications/NotificationBell'
import { RealtimeConnection } from '../features/realtime/RealtimeConnection'
import { usePlatformAdmin } from '../features/platform/usePlatformAdmin'
 import { SuspendedNotice } from '../features/organizations/SuspendedNotice'
import { useOrganizationSuspended } from '../features/organizations/useOrganizationSuspended'

export function AppShell() {
  const { user, signOut } = useAuth()
  const { organizations, activeOrganization, selectOrganization, clearOrganization } = useOrganization()
  const navigate = useNavigate()
  const { can } = usePermissions()
  const { isPlatformAdmin } = usePlatformAdmin()
    const isSuspended = useOrganizationSuspended()

  function handleSwitch(value: string) {
    if (value === '__other') {
      navigate('/organizations')
      return
    }
    selectOrganization(value)
    navigate('/')
  }

  async function handleSignOut() {
    clearOrganization()
    await signOut()
  }

  return (
    <div className="flex min-h-screen flex-wrap bg-zinc-100 text-zinc-800">
      <nav aria-label="Main" className="flex w-full flex-col gap-1.5 border-b border-zinc-300 bg-white p-4 sm:w-60 sm:border-b-0 sm:border-r">
        <p className="mb-3 text-lg font-bold">EnterpriseFlow</p>

        <label htmlFor="org-switcher" className="text-xs text-zinc-600">Organization</label>
        <select
          id="org-switcher"
          value={activeOrganization?.id ?? ''}
          onChange={(e) => handleSwitch(e.target.value)}
          className="mb-3 h-11 rounded-lg border border-zinc-400 bg-white px-2 text-sm font-semibold"
        >
          {organizations.map((organization) => (
            <option key={organization.id} value={organization.id}>
              {organization.name} ({organization.role})
            </option>
          ))}
          <option value="__other">+ Create or choose another…</option>
        </select>
        
        <NotificationBell />
        <RealtimeConnection />

        <NavLink to="/" end className={navLinkClass}>Dashboard</NavLink>
        <NavLink to="/my-work" className={navLinkClass}>My work</NavLink>
        <NavLink to="/projects" className={navLinkClass}>Projects</NavLink>
        <NavLink to="/requests" className={navLinkClass}>My requests</NavLink>
        {can('requests.approve') && <NavLink to="/approvals" className={navLinkClass}>Approvals</NavLink>}
        <NavLink to="/members" className={navLinkClass}>Members</NavLink>
                {can('org.manage') && <NavLink to="/settings" className={navLinkClass}>Settings</NavLink>}
        {isPlatformAdmin && <NavLink to="/platform" className={navLinkClass}>Platform</NavLink>}
                {(can('org.manage') || can('members.manage')) && (
          <NavLink to="/settings/departments" className={navLinkClass}>Departments</NavLink>
        )}
              {can('audit.view') && <NavLink to="/audit-log" className={navLinkClass}>Audit log</NavLink>}
                   {(can('members.manage') || can('workflows.manage')) && (
          <NavLink to="/settings/approvals" className={navLinkClass}>Approval settings</NavLink>
        )}   

        <p className="mt-auto pt-4 text-sm text-zinc-600">{user?.name}</p>
        <button type="button" onClick={() => void handleSignOut()}
          className="h-10 rounded-lg border border-zinc-400 bg-white text-sm font-medium">
          Sign out
        </button>
      </nav>

      <main className="min-w-0 flex-1 p-6 sm:p-8">
        {isSuspended ? <SuspendedNotice /> : <Outlet />}
      </main>
    </div>
  )
}

function navLinkClass({ isActive }: { isActive: boolean }) {
  return `flex h-10 items-center rounded-lg px-3 text-sm ${
    isActive ? 'bg-zinc-200 font-semibold text-zinc-900' : 'text-zinc-700 hover:bg-zinc-100'
  }`
}