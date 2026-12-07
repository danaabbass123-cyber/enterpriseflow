import { apiFetch, tenantFetch } from '../../services/http'

export interface MyOrganization {
  id: string
  name: string
  slug: string
  role: string
}

export interface Member {
  memberId: string
  userId: string
  displayName: string
  email: string
  roleId: string
  role: string
  joinedAt: string
}

export interface InvitationCreated {
  invitationId: string
  email: string
  expiresAt: string
  token: string
}

export interface MyPermissions {
  organizationId: string
  permissions: string[]
}

export const ROLE_OPTIONS = [
  { id: '00000000-0000-0000-0000-000000000002', name: 'Admin' },
  { id: '00000000-0000-0000-0000-000000000003', name: 'Project manager' },
  { id: '00000000-0000-0000-0000-000000000004', name: 'Member' },
  { id: '00000000-0000-0000-0000-000000000005', name: 'Approver' },
]

export const MEMBER_ROLE_ID = '00000000-0000-0000-0000-000000000004'

// No organization header: these are about ME, across all my organizations.
export const getMyOrganizations = () => apiFetch<MyOrganization[]>('/api/me/organizations')

export const createOrganization = (name: string) =>
  apiFetch<MyOrganization>('/api/organizations', { method: 'POST', body: JSON.stringify({ name }) })

export const acceptInvitation = (token: string) =>
  apiFetch<{ organizationId: string }>(`/api/invites/${encodeURIComponent(token)}/accept`, { method: 'POST' })

// With the organization header: these are INSIDE the active organization.
export const getMyPermissions = () => tenantFetch<MyPermissions>('/api/me/permissions')

export const getMembers = () => tenantFetch<Member[]>('/api/members')

export const inviteMember = (organizationId: string, email: string, roleId: string) =>
  tenantFetch<InvitationCreated>(`/api/organizations/${organizationId}/invites`, {
    method: 'POST',
    body: JSON.stringify({ email, roleId }),
  })