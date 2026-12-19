import { useState } from 'react'
import { Link } from 'react-router'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { formatDate } from '../../utils/dates'
import { formatDateTime } from '../tasks/commentsApi'
import { useOrganization } from '../organizations/organizationContext'
import { getMyPermissions } from '../organizations/organizationsApi'
import { departmentTree, getDepartments, getMemberDepartments, getMemberList, memberName, problemMessage } from '../departments/departmentsApi'
import { CompletionsChart, ResponseTimeChart, WorkloadChart } from './ReportCharts'
import { downloadExport, emptyFilters, getOverview, type ActivityItem, type ExportFormat, type ReportFilters, type ReportOverview } from './reportsApi'

// "/" shows the dashboard to people with reports.view, and a simple home to everyone else.
export function DashboardPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const permissions = useQuery({
    queryKey: ['permissions', organizationId],
    queryFn: getMyPermissions,
    enabled: organizationId !== '',
  })

  if (permissions.isPending) return <p className="text-zinc-600">Loading…</p>
  if (!permissions.data?.permissions.includes('reports.view')) return <SimpleHome />
  return <ReportsDashboard organizationId={organizationId} />
}

function SimpleHome() {
  const links = [
    { to: '/my-work', label: 'My work', text: 'Your open tasks, soonest first.' },
    { to: '/projects', label: 'Projects', text: 'Boards and tasks of your organization.' },
    { to: '/requests', label: 'My requests', text: 'Leave requests and their status.' },
  ]
  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-5">
      <h1 className="text-2xl font-semibold">Welcome back</h1>
      <div className="grid gap-3 sm:grid-cols-3">
        {links.map((l) => (
          <Link key={l.to} to={l.to} className="rounded-xl border border-zinc-300 bg-white p-4 hover:bg-zinc-50">
            <span className="font-semibold">{l.label} →</span>
            <span className="mt-1 block text-sm text-zinc-600">{l.text}</span>
          </Link>
        ))}
      </div>
    </div>
  )
}

function ReportsDashboard({ organizationId }: { organizationId: string }) {
  const [filters, setFilters] = useState<ReportFilters>(emptyFilters)
  const [exporting, setExporting] = useState<ExportFormat | null>(null)
  const [exportError, setExportError] = useState<string | null>(null)

  // The filters are part of the key: each combination has its own cached answer.
  const report = useQuery({
    queryKey: ['report', organizationId, filters],
    queryFn: () => getOverview(filters),
    placeholderData: keepPreviousData,
    retry: false,
  })
  const departments = useQuery({ queryKey: ['departments', organizationId], queryFn: getDepartments })
  const assignments = useQuery({ queryKey: ['member-departments', organizationId], queryFn: getMemberDepartments })
  const members = useQuery({ queryKey: ['members', organizationId, 'summary'], queryFn: getMemberList })

  const people = (assignments.data ?? [])
    .map((a) => ({ userId: a.userId, name: memberName(members.data?.find((m) => m.memberId === a.memberId)) }))
    .sort((a, b) => a.name.localeCompare(b.name))

  const update = (change: Partial<ReportFilters>) => setFilters((current) => ({ ...current, ...change }))
  const hasFilters = filters.from !== '' || filters.to !== '' || filters.departmentId !== '' || filters.memberId !== ''

  async function handleExport(format: ExportFormat) {
    setExportError(null)
    setExporting(format)
    try {
      await downloadExport(organizationId, filters, format)
    } catch {
      setExportError('The download failed. Please try again.')
    } finally {
      setExporting(null)
    }
  }

  const data = report.data

  return (
    <div className="mx-auto flex max-w-6xl flex-col gap-5">
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold">Dashboard</h1>
          {data && (
            <p className="mt-1 text-sm text-zinc-600">
              {formatDate(data.filter.from)} – {formatDate(data.filter.to)}
              {data.filter.departmentName && ` · ${data.filter.departmentName}`}
              {data.filter.memberName && ` · ${data.filter.memberName}`}
              {report.isFetching && ' · Updating…'}
            </p>
          )}
        </div>
        <div className="flex flex-wrap items-center gap-2" aria-label="Download this report">
          {(['csv', 'xlsx', 'pdf'] as ExportFormat[]).map((format) => (
            <button key={format} type="button" disabled={exporting !== null || !data} onClick={() => void handleExport(format)}
              className="h-10 rounded-lg border border-zinc-400 bg-white px-3 text-sm font-medium disabled:opacity-50">
              {exporting === format ? 'Preparing…' : `Download ${format === 'xlsx' ? 'Excel' : format.toUpperCase()}`}
            </button>
          ))}
        </div>
      </div>
      {exportError && <p role="alert" className="text-sm text-red-700">{exportError}</p>}

      {/* Filters: one row above everything they affect. */}
      <div className="flex flex-wrap items-end gap-3 rounded-xl border border-zinc-300 bg-white p-4">
        <div className="flex flex-col gap-1">
          <label htmlFor="report-from" className="text-xs text-zinc-600">From</label>
          <input id="report-from" type="date" value={filters.from} onChange={(e) => update({ from: e.target.value })}
            className="h-10 rounded-lg border border-zinc-400 px-2 text-sm" />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="report-to" className="text-xs text-zinc-600">To</label>
          <input id="report-to" type="date" value={filters.to} onChange={(e) => update({ to: e.target.value })}
            className="h-10 rounded-lg border border-zinc-400 px-2 text-sm" />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="report-department" className="text-xs text-zinc-600">Department</label>
          <select id="report-department" value={filters.departmentId} onChange={(e) => update({ departmentId: e.target.value })}
            className="h-10 rounded-lg border border-zinc-400 bg-white px-2 text-sm">
            <option value="">All departments</option>
            {departmentTree(departments.data ?? []).map((row) => (
              <option key={row.department.id} value={row.department.id}>{'— '.repeat(row.depth)}{row.department.name}</option>
            ))}
          </select>
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="report-member" className="text-xs text-zinc-600">Member</label>
          <select id="report-member" value={filters.memberId} onChange={(e) => update({ memberId: e.target.value })}
            className="h-10 rounded-lg border border-zinc-400 bg-white px-2 text-sm">
            <option value="">Everyone</option>
            {people.map((p) => <option key={p.userId} value={p.userId}>{p.name}</option>)}
          </select>
        </div>
        {hasFilters && (
          <button type="button" onClick={() => setFilters(emptyFilters)} className="h-10 px-2 text-sm underline">Clear filters</button>
        )}
      </div>

      {report.isPending && <p className="text-zinc-600">Loading the report…</p>}
      {report.isError && (
        <p role="alert" className="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">
          {problemMessage(report.error, 'Could not load the report.')}
        </p>
      )}

      {data && (
        <>
          <Cards cards={data.cards} />
          <div className="grid gap-4 lg:grid-cols-2">
            <CompletionsChart data={data.completions} />
            <ResponseTimeChart data={data.responseTimes} />
          </div>
          <WorkloadChart data={data.workload} />
          <div className="grid gap-4 lg:grid-cols-2">
            <Deadlines items={data.deadlines} />
            <Activity items={data.activity} />
          </div>
          <p className="text-xs text-zinc-500">Generated {formatDateTime(data.generatedAt)}. Updates by itself when tasks or requests change.</p>
        </>
      )}
    </div>
  )
}

function Cards({ cards }: { cards: ReportOverview['cards'] }) {
  const items = [
    { label: 'Active projects', value: cards.activeProjects },
    { label: 'Overdue tasks', value: cards.overdueTasks },
    { label: 'Open requests', value: cards.openRequests },
    { label: 'Pending approvals', value: cards.pendingApprovals },
  ]
  return (
    <dl className="grid grid-cols-2 gap-3 lg:grid-cols-4">
      {items.map((item) => (
        <div key={item.label} className="rounded-xl border border-zinc-300 bg-white p-4">
          <dt className="text-sm text-zinc-600">{item.label}</dt>
          <dd className="mt-1 text-3xl font-semibold tabular-nums">{item.value.toLocaleString()}</dd>
          {item.label === 'Pending approvals' && cards.pendingForMe > 0 && (
            <dd className="mt-1 text-sm"><Link to="/approvals" className="underline">{cards.pendingForMe} waiting for you →</Link></dd>
          )}
        </div>
      ))}
    </dl>
  )
}

function Deadlines({ items }: { items: ReportOverview['deadlines'] }) {
  return (
    <section aria-labelledby="deadlines-title" className="rounded-xl border border-zinc-300 bg-white">
      <h2 id="deadlines-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">Upcoming deadlines (next 14 days)</h2>
      {items.length === 0 && <p className="p-4 text-sm text-zinc-600">Nothing due in the next two weeks.</p>}
      <ul>
        {items.map((d) => (
          <li key={d.taskId} className="flex items-center justify-between gap-3 border-b border-zinc-100 px-4 py-2 text-sm last:border-0">
            <span>
              <Link to={`/projects/${d.projectId}/board`} className="font-medium underline">{d.title}</Link>
              <span className="block text-xs text-zinc-500">{d.projectName} · {d.assigneeName ?? 'Unassigned'}</span>
            </span>
            <span className="shrink-0 tabular-nums text-zinc-700">{formatDate(d.dueDate)}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}

const STATUS_NAMES: Record<string, string> = { Todo: 'To do', InProgress: 'In progress', Done: 'Done' }

function describe(a: ActivityItem): string {
  const who = a.userName ?? 'Someone'
  if (a.kind === 'Created') return `${who} created “${a.taskTitle}”`
  if (a.kind === 'Commented') return `${who} commented on “${a.taskTitle}”`
  if (a.kind === 'CommentEdited') return `${who} edited a comment on “${a.taskTitle}”`
    if (a.kind === 'Attached') return `${who} attached “${a.newValue}” to “${a.taskTitle}”`
  if (a.kind === 'AttachmentRemoved') return `${who} removed “${a.oldValue}” from “${a.taskTitle}”`
  if (a.field === 'Status' && a.oldValue && a.newValue)
    return `${who} moved “${a.taskTitle}” from ${STATUS_NAMES[a.oldValue] ?? a.oldValue} to ${STATUS_NAMES[a.newValue] ?? a.newValue}`
  if (a.field === 'Assignee') return `${who} changed who “${a.taskTitle}” is assigned to`
  return `${who} changed the ${(a.field ?? 'details').toLowerCase()} of “${a.taskTitle}”`
}

function Activity({ items }: { items: ActivityItem[] }) {
  return (
    <section aria-labelledby="activity-title" className="rounded-xl border border-zinc-300 bg-white">
      <h2 id="activity-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">Latest activity</h2>
      {items.length === 0 && <p className="p-4 text-sm text-zinc-600">No activity yet.</p>}
      <ul>
        {items.map((a, i) => (
          <li key={`${a.at}-${i}`} className="border-b border-zinc-100 px-4 py-2 text-sm last:border-0">
            <Link to={`/projects/${a.projectId}/board`} className="hover:underline">{describe(a)}</Link>
            <span className="block text-xs text-zinc-500">{formatDateTime(a.at)}</span>
          </li>
        ))}
      </ul>
    </section>
  )
}