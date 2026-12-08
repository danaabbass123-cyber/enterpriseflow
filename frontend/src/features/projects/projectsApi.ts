import { tenantFetch } from '../../services/http'

export type ProjectStatus = 'Active' | 'OnHold' | 'Completed'

export interface Project {
  id: string
  name: string
  description: string | null
  status: ProjectStatus
  ownerId: string
  ownerName: string
  startDate: string | null
  dueDate: string | null
  createdAt: string
}

export interface PagedResult<T> {
  items: T[]
  page: number
  pageSize: number
  totalCount: number
}

export interface ProjectListParams {
  search: string
  status: string
  sort: string
  page: number
  pageSize: number
}

export interface ProjectInput {
  name: string
  description: string | null
  startDate: string | null
  dueDate: string | null
  status: ProjectStatus
}

export const STATUS_LABELS: Record<ProjectStatus, string> = {
  Active: 'Active',
  OnHold: 'On hold',
  Completed: 'Completed',
}

export function getProjects(params: ProjectListParams) {
  const query = new URLSearchParams({
    page: String(params.page),
    pageSize: String(params.pageSize),
    sort: params.sort,
  })
  if (params.search) query.set('search', params.search)
  if (params.status) query.set('status', params.status)
  return tenantFetch<PagedResult<Project>>(`/api/projects?${query}`)
}

export const getProject = (id: string) => tenantFetch<Project>(`/api/projects/${id}`)

export const createProject = (input: ProjectInput) =>
  tenantFetch<Project>('/api/projects', { method: 'POST', body: JSON.stringify(input) })

export const updateProject = (id: string, input: ProjectInput) =>
  tenantFetch<Project>(`/api/projects/${id}`, { method: 'PATCH', body: JSON.stringify(input) })

export const deleteProject = (id: string) => tenantFetch<void>(`/api/projects/${id}`, { method: 'DELETE' })