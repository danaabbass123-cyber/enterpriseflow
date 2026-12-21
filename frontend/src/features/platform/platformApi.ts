import { apiFetch, ApiError } from '../../services/http'

// Platform world: apiFetch sends NO X-Organization-Id. These addresses are above all companies.
export interface PlatformOrganization {
  id: string
  name: string
  slug: string
  isSuspended: boolean
  suspendedAt: string | null
  suspensionReason: string | null
  createdAt: string
  memberCount: number
  projectCount: number
  taskCount: number
  lastActivityAt: string | null
  ownerEmail: string | null
}

export interface PlatformUser {
  id: string
  email: string
  displayName: string
  status: string // "Active" or "Disabled"
  isLockedOut: boolean
  lockoutEndsAt: string | null
  isPlatformAdmin: boolean
  organizationCount: number
  createdAt: string
}

export interface PlatformHealth {
  database: string // "up" or "down"
  cache: string    // e.g. "Redis: up"
  storage: string  // e.g. "Azure Blob: up"
  emailsWaiting: number
  emailsRetrying: number
  emailsFailed: number
  checkedAt: string
}

export interface PlatformAuditEntry {
  id: string
  actorName: string | null
  action: string
  targetType: string
  targetName: string
  reason: string
  createdAt: string
}

// 200 = platform admin, 403 = not. Anything else is a real error.
export async function getIsPlatformAdmin(): Promise<boolean> {
  try {
    await apiFetch<{ isPlatformAdmin: boolean }>('/api/platform/me')
    return true
  } catch (err) {
    if (err instanceof ApiError && err.status === 403) return false
    throw err
  }
}

const withSearch = (path: string, search: string) => (search ? `${path}?search=${encodeURIComponent(search)}` : path)
const act = (path: string, reason: string) => apiFetch<void>(path, { method: 'POST', body: JSON.stringify({ reason }) })

export const listOrganizations = (search: string) => apiFetch<PlatformOrganization[]>(withSearch('/api/platform/organizations', search))
export const suspendOrganization = (id: string, reason: string) => act(`/api/platform/organizations/${id}/suspend`, reason)
export const reactivateOrganization = (id: string, reason: string) => act(`/api/platform/organizations/${id}/reactivate`, reason)

export const searchUsers = (search: string) => apiFetch<PlatformUser[]>(withSearch('/api/platform/users', search))
export const disableUser = (id: string, reason: string) => act(`/api/platform/users/${id}/disable`, reason)
export const enableUser = (id: string, reason: string) => act(`/api/platform/users/${id}/enable`, reason)
export const unlockUser = (id: string, reason: string) => act(`/api/platform/users/${id}/unlock`, reason)

export const getPlatformHealth = () => apiFetch<PlatformHealth>('/api/platform/health')
export const getPlatformAudit = () => apiFetch<PlatformAuditEntry[]>('/api/platform/audit')

// "Organization.Suspended" -> "Suspended organization"
export function describePlatformAction(action: string): string {
  const [target, verb] = action.split('.')
  return `${verb ?? ''} ${(target ?? '').toLowerCase()}`.trim()
}