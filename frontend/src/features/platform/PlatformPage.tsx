import { useId, useState, type FormEvent } from 'react'
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { useDebouncedValue } from '../../hooks/useDebouncedValue'
import { problemMessage } from '../departments/departmentsApi'
import { formatDateTime } from '../tasks/commentsApi'
import {
  describePlatformAction, disableUser, enableUser, getPlatformAudit, getPlatformHealth, listOrganizations,
  reactivateOrganization, searchUsers, suspendOrganization, unlockUser, type PlatformOrganization, type PlatformUser,
} from './platformApi'
import { usePlatformAdmin } from './usePlatformAdmin'

type Tab = 'companies' | 'users' | 'health' | 'audit'
const TABS: { id: Tab; label: string }[] = [
  { id: 'companies', label: 'Companies' },
  { id: 'users', label: 'Users' },
  { id: 'health', label: 'System health' },
  { id: 'audit', label: 'Audit log' },
]

export function PlatformPage() {
  const { isPlatformAdmin, isPending } = usePlatformAdmin()
  const [tab, setTab] = useState<Tab>('companies')

  if (isPending) return <p className="text-zinc-600">Loading…</p>
  if (!isPlatformAdmin) return <p role="alert" className="text-red-700">This area is only for platform administrators.</p>

  return (
    <div className="mx-auto flex max-w-6xl flex-col gap-5">
      <div>
        <h1 className="text-2xl font-semibold">Platform</h1>
        <p className="mt-1 text-sm text-zinc-600">
          Above all organizations. You see numbers and statuses, never a company's tasks, comments or requests.
          Every action needs a reason and is audited.
        </p>
      </div>

      <div role="tablist" aria-label="Platform sections" className="flex gap-1 border-b border-zinc-200">
        {TABS.map((t) => (
          <button key={t.id} type="button" role="tab" aria-selected={tab === t.id} onClick={() => setTab(t.id)}
            className={`-mb-px h-10 border-b-2 px-3 text-sm ${tab === t.id ? 'border-zinc-900 font-semibold' : 'border-transparent text-zinc-600 hover:text-zinc-900'}`}>
            {t.label}
          </button>
        ))}
      </div>

      <div role="tabpanel">
        {tab === 'companies' && <CompaniesTab />}
        {tab === 'users' && <UsersTab />}
        {tab === 'health' && <HealthTab />}
        {tab === 'audit' && <AuditTab />}
      </div>
    </div>
  )
}

// ---------- a reason is required for every action ----------

function ReasonForm({ actionLabel, onConfirm, onCancel }: {
  actionLabel: string
  onConfirm: (reason: string) => Promise<void>
  onCancel: () => void
}) {
  const id = useId()
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (!reason.trim()) {
      setError('A reason is required.')
      return
    }
    setSaving(true)
    setError(null)
    try {
      await onConfirm(reason.trim())
    } catch (err) {
      setError(problemMessage(err, 'The action failed.'))
    } finally {
      setSaving(false)
    }
  }

  return (
    <form onSubmit={submit} className="mt-2 flex flex-col gap-2 rounded-lg border border-zinc-300 bg-zinc-50 p-3">
      <label htmlFor={id} className="text-xs font-medium">Reason (saved in the audit log)</label>
      <textarea id={id} rows={2} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)}
        className="rounded-lg border border-zinc-400 bg-white p-2 text-sm" />
      {error && <p role="alert" className="text-sm text-red-700">{error}</p>}
      <div className="flex gap-2">
        <button type="submit" disabled={saving} className="h-9 rounded-lg bg-zinc-900 px-3 text-sm font-semibold text-white disabled:opacity-60">
          {saving ? 'Saving…' : actionLabel}
        </button>
        <button type="button" onClick={onCancel} className="h-9 rounded-lg border border-zinc-400 bg-white px-3 text-sm">Cancel</button>
      </div>
    </form>
  )
}

function StatusBadge({ ok, okText, badText }: { ok: boolean; okText: string; badText: string }) {
  return (
    <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${ok ? 'bg-green-100 text-green-800' : 'bg-red-100 text-red-800'}`}>
      {ok ? `✓ ${okText}` : `✕ ${badText}`}
    </span>
  )
}

// ---------- companies ----------

function CompaniesTab() {
  const queryClient = useQueryClient()
  const [search, setSearch] = useState('')
  const debounced = useDebouncedValue(search.trim())
  const [actingId, setActingId] = useState<string | null>(null)

  const companies = useQuery({
    queryKey: ['platform', 'organizations', debounced],
    queryFn: () => listOrganizations(debounced),
    placeholderData: keepPreviousData,
  })

  async function change(company: PlatformOrganization, reason: string) {
    if (company.isSuspended) await reactivateOrganization(company.id, reason)
    else await suspendOrganization(company.id, reason)
    setActingId(null)
    await queryClient.invalidateQueries({ queryKey: ['platform'] })
  }

  return (
    <div className="flex flex-col gap-3">
      <label htmlFor="company-search" className="sr-only">Search companies</label>
      <input id="company-search" type="search" placeholder="Search by company name" value={search}
        onChange={(e) => setSearch(e.target.value)} className="h-10 max-w-sm rounded-lg border border-zinc-400 px-3 text-sm" />

      {companies.isPending && <p className="text-sm text-zinc-600">Loading…</p>}
      {companies.isError && <p role="alert" className="text-sm text-red-700">Could not load the companies.</p>}

      {companies.data && (
        <div className="overflow-x-auto rounded-xl border border-zinc-300 bg-white">
          <table className="w-full min-w-[760px] text-left text-sm">
            <thead className="border-b border-zinc-300 bg-zinc-50 text-xs text-zinc-600">
              <tr>
                <th scope="col" className="p-3">Company</th>
                <th scope="col" className="p-3 text-right">Members</th>
                <th scope="col" className="p-3 text-right">Projects</th>
                <th scope="col" className="p-3 text-right">Tasks</th>
                <th scope="col" className="p-3">Last activity</th>
                <th scope="col" className="p-3">Status</th>
                <th scope="col" className="p-3"><span className="sr-only">Actions</span></th>
              </tr>
            </thead>
            <tbody>
              {companies.data.map((c) => (
                <tr key={c.id} className="border-b border-zinc-200 align-top last:border-0">
                  <td className="p-3">
                    <span className="font-medium">{c.name}</span>
                    <span className="block text-xs text-zinc-500">{c.ownerEmail ?? 'No owner'}</span>
                  </td>
                  <td className="p-3 text-right tabular-nums">{c.memberCount}</td>
                  <td className="p-3 text-right tabular-nums">{c.projectCount}</td>
                  <td className="p-3 text-right tabular-nums">{c.taskCount.toLocaleString()}</td>
                  <td className="p-3 text-zinc-600">{c.lastActivityAt ? formatDateTime(c.lastActivityAt) : '—'}</td>
                  <td className="p-3">
                    <StatusBadge ok={!c.isSuspended} okText="Active" badText="Suspended" />
                    {c.isSuspended && <span className="mt-1 block text-xs text-zinc-600">“{c.suspensionReason}”</span>}
                  </td>
                  <td className="p-3">
                    {actingId === c.id ? (
                      <ReasonForm actionLabel={c.isSuspended ? 'Reactivate' : 'Suspend'}
                        onConfirm={(reason) => change(c, reason)} onCancel={() => setActingId(null)} />
                    ) : (
                      <button type="button" onClick={() => setActingId(c.id)}
                        className={`text-sm underline ${c.isSuspended ? '' : 'text-red-700'}`}>
                        {c.isSuspended ? 'Reactivate' : 'Suspend'}
                      </button>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  )
}

// ---------- users ----------

type UserAction = 'disable' | 'enable' | 'unlock'

function UsersTab() {
  const queryClient = useQueryClient()
  const [search, setSearch] = useState('')
  const debounced = useDebouncedValue(search.trim())
  const [acting, setActing] = useState<{ id: string; action: UserAction } | null>(null)

  const users = useQuery({
    queryKey: ['platform', 'users', debounced],
    queryFn: () => searchUsers(debounced),
    enabled: debounced.length >= 2,
    placeholderData: keepPreviousData,
  })

  async function run(user: PlatformUser, action: UserAction, reason: string) {
    if (action === 'disable') await disableUser(user.id, reason)
    if (action === 'enable') await enableUser(user.id, reason)
    if (action === 'unlock') await unlockUser(user.id, reason)
    setActing(null)
    await queryClient.invalidateQueries({ queryKey: ['platform'] })
  }

  const actionButton = (user: PlatformUser, action: UserAction, label: string, danger = false) => (
    <button type="button" onClick={() => setActing({ id: user.id, action })}
      className={`text-sm underline ${danger ? 'text-red-700' : ''}`}>{label}</button>
  )

  return (
    <div className="flex flex-col gap-3">
      <label htmlFor="user-search" className="text-sm">Search users by email or name (at least 2 letters)</label>
      <input id="user-search" type="search" placeholder="For example: ali" value={search}
        onChange={(e) => setSearch(e.target.value)} className="h-10 max-w-sm rounded-lg border border-zinc-400 px-3 text-sm" />

      {debounced.length >= 2 && users.isPending && <p className="text-sm text-zinc-600">Searching…</p>}
      {users.data?.length === 0 && <p className="text-sm text-zinc-600">No users found.</p>}

      {users.data && users.data.length > 0 && (
        <ul className="flex flex-col gap-2">
          {users.data.map((u) => (
            <li key={u.id} className="rounded-xl border border-zinc-300 bg-white p-3">
              <div className="flex flex-wrap items-center justify-between gap-3">
                <div>
                  <span className="font-medium">{u.displayName}</span> <span className="text-sm text-zinc-600">{u.email}</span>
                  <div className="mt-1 flex flex-wrap gap-2">
                    <StatusBadge ok={u.status === 'Active'} okText="Active" badText="Disabled" />
                    {u.isLockedOut && <StatusBadge ok={false} okText="" badText="Locked out" />}
                    {u.isPlatformAdmin && <span className="rounded-full bg-blue-100 px-2 py-0.5 text-xs font-medium text-blue-800">Platform admin</span>}
                    <span className="text-xs text-zinc-500">Member of {u.organizationCount} organization(s)</span>
                  </div>
                </div>
                {/* Platform admins can only be changed on the server (rule 2). */}
                {!u.isPlatformAdmin && acting?.id !== u.id && (
                  <div className="flex gap-3">
                    {u.status === 'Active' ? actionButton(u, 'disable', 'Disable', true) : actionButton(u, 'enable', 'Enable')}
                    {u.isLockedOut && actionButton(u, 'unlock', 'Unlock')}
                  </div>
                )}
              </div>
              {acting?.id === u.id && (
                <ReasonForm actionLabel={acting.action[0].toUpperCase() + acting.action.slice(1)}
                  onConfirm={(reason) => run(u, acting.action, reason)} onCancel={() => setActing(null)} />
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

// ---------- system health ----------

function HealthTab() {
  const health = useQuery({ queryKey: ['platform', 'health'], queryFn: getPlatformHealth, refetchInterval: 30_000 })

  if (health.isPending) return <p className="text-sm text-zinc-600">Checking…</p>
  if (health.isError) return <p role="alert" className="text-sm text-red-700">Could not check the system health.</p>

  const h = health.data
  const services = [
    { name: 'Database (SQL Server)', value: h.database },
    { name: 'Cache', value: h.cache },
    { name: 'File storage', value: h.storage },
  ]

  return (
    <div className="flex flex-col gap-4">
      <div className="grid gap-3 sm:grid-cols-3">
        {services.map((s) => (
          <div key={s.name} className="rounded-xl border border-zinc-300 bg-white p-4">
            <p className="text-sm text-zinc-600">{s.name}</p>
            <p className="mt-2"><StatusBadge ok={s.value.endsWith('up')} okText={s.value} badText={s.value} /></p>
          </div>
        ))}
      </div>

      <section aria-labelledby="queue-title" className="rounded-xl border border-zinc-300 bg-white p-4">
        <h2 id="queue-title" className="text-sm font-semibold">Email queue (the outbox)</h2>
        <dl className="mt-2 grid grid-cols-3 gap-3 text-sm">
          <div><dt className="text-zinc-600">Waiting</dt><dd className="text-xl font-semibold tabular-nums">{h.emailsWaiting}</dd></div>
          <div><dt className="text-zinc-600">Being retried</dt><dd className="text-xl font-semibold tabular-nums">{h.emailsRetrying}</dd></div>
          <div>
            <dt className="text-zinc-600">Failed (gave up)</dt>
            <dd className={`text-xl font-semibold tabular-nums ${h.emailsFailed > 0 ? 'text-red-700' : ''}`}>{h.emailsFailed}</dd>
          </div>
        </dl>
      </section>

      <p className="text-xs text-zinc-500">
        Checked {formatDateTime(h.checkedAt)} · refreshes every 30 seconds ·{' '}
        <button type="button" onClick={() => void health.refetch()} className="underline">Check now</button>
      </p>
    </div>
  )
}

// ---------- platform audit log ----------

function AuditTab() {
  const audit = useQuery({ queryKey: ['platform', 'audit'], queryFn: getPlatformAudit })

  if (audit.isPending) return <p className="text-sm text-zinc-600">Loading…</p>
  if (audit.isError) return <p role="alert" className="text-sm text-red-700">Could not load the audit log.</p>
  if (audit.data.length === 0) return <p className="text-sm text-zinc-600">No platform actions yet.</p>

  return (
    <div className="overflow-x-auto rounded-xl border border-zinc-300 bg-white">
      <table className="w-full min-w-[640px] text-left text-sm">
        <thead className="border-b border-zinc-300 bg-zinc-50 text-xs text-zinc-600">
          <tr>
            <th scope="col" className="p-3">When</th>
            <th scope="col" className="p-3">Who</th>
            <th scope="col" className="p-3">What</th>
            <th scope="col" className="p-3">Target</th>
            <th scope="col" className="p-3">Reason</th>
          </tr>
        </thead>
        <tbody>
          {audit.data.map((a) => (
            <tr key={a.id} className="border-b border-zinc-200 last:border-0">
              <td className="whitespace-nowrap p-3 text-zinc-600">{formatDateTime(a.createdAt)}</td>
              <td className="p-3 font-medium">{a.actorName ?? '—'}</td>
              <td className="p-3">{describePlatformAction(a.action)}</td>
              <td className="p-3">{a.targetName}</td>
              <td className="p-3">{a.reason}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  )
}