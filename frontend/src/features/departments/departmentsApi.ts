import { ApiError, tenantFetch } from '../../services/http'

export interface Department {
  id: string
  name: string
  parentDepartmentId: string | null
  memberCount: number
}

export interface MemberDepartment {
  memberId: string
  userId: string
  departmentId: string | null
}

// From GET /api/members: only the fields this feature needs.
export interface MemberSummary {
  memberId: string
  email: string
  displayName?: string
  name?: string
}

export interface DepartmentInput {
  name: string
  parentDepartmentId: string | null
}

export const getDepartments = () => tenantFetch<Department[]>('/api/departments')

export const createDepartment = (input: DepartmentInput) =>
  tenantFetch<Department>('/api/departments', { method: 'POST', body: JSON.stringify(input) })

export const updateDepartment = (id: string, input: DepartmentInput) =>
  tenantFetch<Department>(`/api/departments/${id}`, { method: 'PATCH', body: JSON.stringify(input) })

export const deleteDepartment = (id: string) => tenantFetch<void>(`/api/departments/${id}`, { method: 'DELETE' })

export const getMemberDepartments = () => tenantFetch<MemberDepartment[]>('/api/members/departments')

export const getMemberList = () => tenantFetch<MemberSummary[]>('/api/members')

export const assignDepartment = (memberId: string, departmentId: string | null) =>
  tenantFetch<MemberDepartment>(`/api/members/${memberId}/department`, {
    method: 'PATCH',
    body: JSON.stringify({ departmentId }),
  })

export const memberName = (member: MemberSummary | undefined) =>
  member?.displayName ?? member?.name ?? member?.email ?? 'Unknown member'

export interface TreeRow {
  department: Department
  depth: number
}

// Departments in tree order: each parent, then its children (depth = how far to indent).
export function departmentTree(departments: Department[]): TreeRow[] {
  const rows: TreeRow[] = []
  const visit = (parentId: string | null, depth: number) => {
    for (const department of departments.filter((d) => d.parentDepartmentId === parentId)) {
      rows.push({ department, depth })
      visit(department.id, depth + 1)
    }
  }
  visit(null, 0)
  return rows
}

// The most useful message from an API error: the first field error, else the title.
export function problemMessage(err: unknown, fallback: string): string {
  if (err instanceof ApiError) {
    const firstFieldError = Object.values(err.problem?.errors ?? {})[0]?.[0]
    return firstFieldError ?? err.problem?.title ?? fallback
  }
  return 'Cannot reach the server.'
}