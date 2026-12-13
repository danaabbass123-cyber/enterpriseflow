import type { ProblemDetails } from '../types/problem'

const ORGANIZATION_STORAGE_KEY = 'ef.activeOrganizationId'

let accessToken: string | null = null
let refreshPromise: Promise<boolean> | null = null
let activeOrganizationId: string | null = readStoredOrganizationId()

function readStoredOrganizationId(): string | null {
  try {
    return localStorage.getItem(ORGANIZATION_STORAGE_KEY)
  } catch {
    return null
  }
}

export function setAccessToken(token: string | null) {
  accessToken = token
}

export function hasAccessToken() {
  return accessToken !== null
}

// For the SignalR connection, which must put the token in the URL (Day 11 part 3).
export function getAccessToken() {
  return accessToken
}

export function getActiveOrganizationId() {
  return activeOrganizationId
}

export function setActiveOrganizationId(id: string | null) {
  activeOrganizationId = id
  try {
    if (id) localStorage.setItem(ORGANIZATION_STORAGE_KEY, id)
    else localStorage.removeItem(ORGANIZATION_STORAGE_KEY)
  } catch {
    // Storage unavailable (private mode): keep it in memory only.
  }
}

export class ApiError extends Error {
  status: number
  problem: ProblemDetails | null

  constructor(status: number, problem: ProblemDetails | null) {
    super(problem?.title ?? `Request failed with status ${status}`)
    this.status = status
    this.problem = problem
  }
}

export function refreshAccessToken(): Promise<boolean> {
  refreshPromise ??= (async () => {
    try {
      const response = await fetch('/api/auth/refresh', { method: 'POST', credentials: 'same-origin' })
      if (!response.ok) {
        accessToken = null
        return false
      }
      const body = (await response.json()) as { accessToken: string }
      accessToken = body.accessToken
      return true
    } finally {
      refreshPromise = null
    }
  })()
  return refreshPromise
}

// For requests that do NOT belong to one organization (auth, my profile, my organizations).
export async function apiFetch<T>(path: string, init: RequestInit = {}, retry = true): Promise<T> {
  const headers = new Headers(init.headers)
  if (init.body && !headers.has('Content-Type')) headers.set('Content-Type', 'application/json')
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`)

  const response = await fetch(path, { ...init, headers, credentials: 'same-origin' })

  if (response.status === 401 && retry && !path.startsWith('/api/auth/')) {
    if (await refreshAccessToken()) return apiFetch<T>(path, { ...init, headers }, false)
  }

  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as ProblemDetails | null
    throw new ApiError(response.status, problem)
  }

  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}

// For requests INSIDE the active organization: adds X-Organization-Id (the server verifies it).
export function tenantFetch<T>(path: string, init: RequestInit = {}): Promise<T> {
  if (!activeOrganizationId) return Promise.reject(new Error('No organization selected.'))
  const headers = new Headers(init.headers)
  headers.set('X-Organization-Id', activeOrganizationId)
  return apiFetch<T>(path, { ...init, headers })
}