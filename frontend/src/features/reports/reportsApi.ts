import { getAccessToken, refreshAccessToken, tenantFetch } from '../../services/http'

// Empty string = "not set": the API then uses its default (the last 12 weeks, everyone).
export interface ReportFilters {
  from: string
  to: string
  departmentId: string
  memberId: string
}

export const emptyFilters: ReportFilters = { from: '', to: '', departmentId: '', memberId: '' }

export interface ReportOverview {
  filter: { from: string; to: string; departmentName: string | null; memberName: string | null }
  cards: { activeProjects: number; overdueTasks: number; openRequests: number; pendingApprovals: number; pendingForMe: number }
  completions: { weekStart: string; count: number }[]
  responseTimes: { weekStart: string; averageHours: number | null; decisions: number }[]
  workload: { departmentId: string | null; team: string; openTasks: number; overdueTasks: number }[]
  deadlines: { taskId: string; projectId: string; title: string; projectName: string; assigneeName: string | null; dueDate: string }[]
  activity: ActivityItem[]
  generatedAt: string
}

export interface ActivityItem {
  at: string
  userName: string | null
  taskTitle: string
  projectId: string
  kind: string
  field: string | null
  oldValue: string | null
  newValue: string | null
}

function toQuery(filters: ReportFilters): string {
  const query = new URLSearchParams()
  if (filters.from) query.set('from', filters.from)
  if (filters.to) query.set('to', filters.to)
  if (filters.departmentId) query.set('departmentId', filters.departmentId)
  if (filters.memberId) query.set('memberId', filters.memberId)
  return query.toString()
}

export const getOverview = (filters: ReportFilters) => {
  const query = toQuery(filters)
  return tenantFetch<ReportOverview>(`/api/reports/overview${query ? `?${query}` : ''}`)
}

export type ExportFormat = 'csv' | 'xlsx' | 'pdf'

// A download is a FILE, not JSON, so it can't go through tenantFetch. We send the same two headers
// ourselves, then hand the file to the browser as a download.
export async function downloadExport(organizationId: string, filters: ReportFilters, format: ExportFormat) {
  const query = toQuery(filters)
  const url = `/api/reports/overview/export?${query ? `${query}&` : ''}format=${format}`
  const send = () =>
    fetch(url, { headers: { Authorization: `Bearer ${getAccessToken() ?? ''}`, 'X-Organization-Id': organizationId } })

  let response = await send()
  if (response.status === 401) {
    await refreshAccessToken() // the 15-minute token expired: get a new one, try once more
    response = await send()
  }
  if (!response.ok) throw new Error(`Export failed (${response.status}).`)

  const blob = await response.blob()
  const disposition = response.headers.get('Content-Disposition') ?? ''
  const fileName = /filename="?([^";]+)"?/.exec(disposition)?.[1] ?? `enterpriseflow-overview.${format}`

  const link = document.createElement('a')
  link.href = URL.createObjectURL(blob)
  link.download = fileName
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 1000) // free the memory once the download started
}