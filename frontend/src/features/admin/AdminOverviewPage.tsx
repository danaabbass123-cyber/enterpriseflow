import { Link } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import { useOrganization } from '../organizations/organizationContext'
import { formatSize } from '../tasks/attachmentsApi'
import { formatDateTime } from '../tasks/commentsApi'
import { describeAction, getAdminOverview } from './adminApi'

const QUICK_LINKS = [
  { to: '/members', label: 'Members', text: 'Invite people, change roles, remove members.' },
  { to: '/settings/departments', label: 'Departments', text: 'Teams and who belongs to them.' },
  { to: '/settings/approvals', label: 'Approval settings', text: 'Managers and the leave approval workflow.' },
  { to: '/audit-log', label: 'Audit log', text: 'Every administrative change, who and when.' },
]

export function AdminOverviewPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const overview = useQuery({
    queryKey: ['admin-overview', organizationId],
    queryFn: getAdminOverview,
    retry: false,
  })

  if (overview.isPending) return <p className="text-zinc-600">Loading settings…</p>
  if (overview.isError) {
    const forbidden = overview.error instanceof ApiError && overview.error.status === 403
    return (
      <p role="alert" className="text-red-700">
        {forbidden ? 'Settings are only for owners and admins of this organization.' : 'Could not load the settings.'}
      </p>
    )
  }

  const o = overview.data
  // Not just numbers: things to DO, each with a button that goes where it can be fixed.
  const attention = [
    o.membersWithoutManager > 0 && {
      text: `${o.membersWithoutManager} member(s) without a manager: ${o.peopleWithoutManager.join(', ')}. They cannot submit leave requests.`,
      to: '/settings/approvals',
      action: 'Set managers',
    },
    o.membersWithoutDepartment > 0 && {
      text: `${o.membersWithoutDepartment} member(s) without a department. They are missing from "workload by team".`,
      to: '/settings/departments',
      action: 'Assign departments',
    },
    o.expiredInvitations > 0 && {
      text: `${o.expiredInvitations} invitation(s) expired without being accepted.`,
      to: '/members',
      action: 'Invite again',
    },
  ].filter((item) => item !== false)

  const cards = [
    { label: 'Active members', value: o.activeMembers.toLocaleString() },
    { label: 'Pending invitations', value: o.pendingInvitations.toLocaleString() },
    { label: 'Departments', value: o.departments.toLocaleString() },
    { label: 'Files', value: `${o.attachments.toLocaleString()} · ${formatSize(o.attachmentBytes)}` },
  ]

  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-5">
      <div>
        <h1 className="text-2xl font-semibold">Settings</h1>
        <p className="mt-1 text-sm text-zinc-600">{o.organizationName} · since {formatDateTime(o.organizationCreatedAt)}</p>
      </div>

      <section aria-labelledby="attention-title"
        className={`rounded-xl border p-4 ${attention.length > 0 ? 'border-amber-300 bg-amber-50' : 'border-zinc-300 bg-white'}`}>
        <h2 id="attention-title" className="text-sm font-semibold">Needs attention</h2>
        {attention.length === 0 ? (
          <p className="mt-1 text-sm text-zinc-700">✓ Everything looks good.</p>
        ) : (
          <ul className="mt-2 flex flex-col gap-2">
            {attention.map((item) => (
              <li key={item.to} className="flex flex-wrap items-center justify-between gap-3 text-sm text-amber-900">
                <span>{item.text}</span>
                <Link to={item.to} className="shrink-0 rounded-lg border border-amber-400 bg-white px-3 py-1.5 font-medium">{item.action}</Link>
              </li>
            ))}
          </ul>
        )}
      </section>

      <dl className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        {cards.map((card) => (
          <div key={card.label} className="rounded-xl border border-zinc-300 bg-white p-4">
            <dt className="text-sm text-zinc-600">{card.label}</dt>
            <dd className="mt-1 text-2xl font-semibold tabular-nums">{card.value}</dd>
          </div>
        ))}
      </dl>

      <div className="grid gap-4 lg:grid-cols-2">
        <section aria-labelledby="roles-title" className="rounded-xl border border-zinc-300 bg-white">
          <h2 id="roles-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">Members by role</h2>
          <ul>
            {o.membersByRole.map((r) => (
              <li key={r.role} className="flex justify-between border-b border-zinc-100 px-4 py-2 text-sm last:border-0">
                <span>{r.role}</span><span className="tabular-nums">{r.count}</span>
              </li>
            ))}
          </ul>
        </section>

        <section aria-labelledby="invites-title" className="rounded-xl border border-zinc-300 bg-white">
          <h2 id="invites-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">Pending invitations</h2>
          {o.nextInvitations.length === 0 && <p className="p-4 text-sm text-zinc-600">No pending invitations.</p>}
          <ul>
            {o.nextInvitations.map((i) => (
              <li key={i.email} className="border-b border-zinc-100 px-4 py-2 text-sm last:border-0">
                <span className="font-medium">{i.email}</span> · {i.role}
                <span className="block text-xs text-zinc-500">Expires {formatDateTime(i.expiresAt)}</span>
              </li>
            ))}
          </ul>
        </section>
      </div>

      <nav aria-label="Settings sections" className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        {QUICK_LINKS.map((l) => (
          <Link key={l.to} to={l.to} className="rounded-xl border border-zinc-300 bg-white p-4 hover:bg-zinc-50">
            <span className="font-semibold">{l.label} →</span>
            <span className="mt-1 block text-sm text-zinc-600">{l.text}</span>
          </Link>
        ))}
      </nav>

      <section aria-labelledby="actions-title" className="rounded-xl border border-zinc-300 bg-white">
        <h2 id="actions-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">Latest admin actions</h2>
        {o.recentAdminActions.length === 0 && <p className="p-4 text-sm text-zinc-600">Nothing yet.</p>}
        <ul>
          {o.recentAdminActions.map((a, index) => (
            <li key={`${a.at}-${index}`} className="flex justify-between gap-3 border-b border-zinc-100 px-4 py-2 text-sm last:border-0">
              <span><span className="font-medium">{a.userName ?? 'System'}</span> · {describeAction(a.action)}</span>
              <span className="shrink-0 text-xs text-zinc-500">{formatDateTime(a.at)}</span>
            </li>
          ))}
        </ul>
        <p className="px-4 pb-3 text-xs text-zinc-500"><Link to="/audit-log" className="underline">See the full audit log</Link></p>
      </section>
    </div>
  )
}