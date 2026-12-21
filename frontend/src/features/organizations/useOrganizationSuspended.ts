import { useCallback, useSyncExternalStore } from 'react'
import { useQueryClient, type Query } from '@tanstack/react-query'

// The API answers 403 with code "organization_suspended" when the
// selected company is suspended (TenantResolutionMiddleware, Day 13).
function isSuspendedError(error: unknown): boolean {
  if (typeof error !== 'object' || error === null) return false
  const e = error as { status?: unknown; problem?: { code?: unknown } | null }
  return e.status === 403 && e.problem?.code === 'organization_suspended'
}

// We only watch the permissions query: AppShell always uses it, so it stays
// active while the notice is shown. Old companies' queries (no observers)
// are ignored, so switching company clears the notice.
function permissionsQuerySuspended(queries: Query[]): boolean {
  return queries.some(
    (q) =>
      q.queryKey[0] === 'permissions' &&
      q.getObserversCount() > 0 &&
      q.state.status === 'error' &&
      isSuspendedError(q.state.error),
  )
}

export function useOrganizationSuspended(): boolean {
  const queryClient = useQueryClient()
  const cache = queryClient.getQueryCache()

  const subscribe = useCallback((onChange: () => void) => cache.subscribe(onChange), [cache])
  const getSnapshot = useCallback(() => permissionsQuerySuspended(cache.getAll()), [cache])

  return useSyncExternalStore(subscribe, getSnapshot)
}