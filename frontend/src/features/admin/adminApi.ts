import { tenantFetch } from '../../services/http'

// Company world: tenantFetch sends the active organization; the API filters everything to it.
export interface AdminOverview {
  organizationName: string
  organizationCreatedAt: string
  activeMembers: number
  membersByRole: { role: string; count: number }[]
  pendingInvitations: number
  expiredInvitations: number
  nextInvitations: { email: string; role: string; createdAt: string; expiresAt: string }[]
  departments: number
  membersWithoutDepartment: number
  membersWithoutManager: number
  peopleWithoutManager: string[]
  attachments: number
  attachmentBytes: number
  recentAdminActions: { at: string; userName: string | null; action: string }[]
  generatedAt: string
}

export const getAdminOverview = () => tenantFetch<AdminOverview>('/api/admin/overview')

const ENTITY_NAMES: Record<string, string> = {
  Organization: 'Organization',
  OrganizationMember: 'Member',
  Invitation: 'Invitation',
  Department: 'Department',
  LeaveRequest: 'Leave request',
  WorkflowDefinition: 'Approval workflow',
}

// "OrganizationMember.Updated" -> "Member updated"
export function describeAction(action: string): string {
  const [entity, verb] = action.split('.')
  return `${ENTITY_NAMES[entity] ?? entity} ${(verb ?? '').toLowerCase()}`
}