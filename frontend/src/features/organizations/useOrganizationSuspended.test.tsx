import type { ReactNode } from 'react'
import { afterEach, describe, expect, it } from 'vitest'
import { cleanup, renderHook, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider, useQuery } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import type { ProblemDetails } from '../../types/problem'
import { useOrganizationSuspended } from './useOrganizationSuspended'

afterEach(cleanup)

function problem(code: string): ProblemDetails {
  return { title: 'Forbidden', status: 403, code } as unknown as ProblemDetails
}

// Like AppShell: loads the permissions of one company AND asks "is it suspended?".
function usePermissionsAndSuspended(organizationId: string, load: () => Promise<string[]>) {
  useQuery({ queryKey: ['permissions', organizationId], queryFn: load, retry: false })
  return useOrganizationSuspended()
}

function setup(organizationId: string, load: () => Promise<string[]>) {
  const queryClient = new QueryClient()
  const wrapper = ({ children }: { children: ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  )
  const hook = renderHook(
    ({ org, fn }) => usePermissionsAndSuspended(org, fn),
    { wrapper, initialProps: { org: organizationId, fn: load } },
  )
  return { queryClient, ...hook }
}

describe('useOrganizationSuspended', () => {
  it('is true when the permissions request fails with 403 organization_suspended', async () => {
    const { result } = setup('acme', () => Promise.reject(new ApiError(403, problem('organization_suspended'))))

    await waitFor(() => expect(result.current).toBe(true))
  })

  it('stays false for any other error (another 403, a 500, a network error)', async () => {
    const errors = [
      new ApiError(403, problem('forbidden')),
      new ApiError(500, null),
      new Error('Network down'),
    ]

    for (const error of errors) {
      const { result, queryClient, unmount } = setup('acme', () => Promise.reject(error))
      await waitFor(() => expect(queryClient.getQueryState(['permissions', 'acme'])?.status).toBe('error'))
      expect(result.current).toBe(false)
      unmount()
    }
  })

  it('clears when the user switches to another company', async () => {
    const { result, rerender } = setup('beta', () =>
      Promise.reject(new ApiError(403, problem('organization_suspended'))),
    )
    await waitFor(() => expect(result.current).toBe(true))

    rerender({ org: 'acme', fn: () => Promise.resolve(['projects.view']) })

    await waitFor(() => expect(result.current).toBe(false))
  })
})