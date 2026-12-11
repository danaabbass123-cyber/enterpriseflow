import { tenantFetch } from '../../services/http'

export interface AuditEntry {
  id: string
  action: string // e.g. "OrganizationMember.Updated"
  entityType: string
  entityId: string
  userId: string | null
  userName: string | null
  changes: Record<string, unknown>
  createdAt: string
}

export interface AuditPage {
  items: AuditEntry[]
  page: number
  pageSize: number
  totalCount: number
}

export const getAuditLog = (page: number, pageSize: number) =>
  tenantFetch<AuditPage>(`/api/audit-logs?page=${page}&pageSize=${pageSize}`)