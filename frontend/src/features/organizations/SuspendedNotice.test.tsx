import { afterEach, describe, expect, it, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { SuspendedNotice } from './SuspendedNotice'

afterEach(cleanup)

describe('SuspendedNotice', () => {
  it('explains that the company is suspended', () => {
    render(
      <QueryClientProvider client={new QueryClient()}>
        <SuspendedNotice />
      </QueryClientProvider>,
    )

    expect(screen.getByText('This company is suspended')).toBeTruthy()
  })

  it('"Try again" reloads the permissions', () => {
    const queryClient = new QueryClient()
    const invalidate = vi.spyOn(queryClient, 'invalidateQueries')
    render(
      <QueryClientProvider client={queryClient}>
        <SuspendedNotice />
      </QueryClientProvider>,
    )

    fireEvent.click(screen.getByRole('button', { name: 'Try again' }))

    expect(invalidate).toHaveBeenCalledWith({ queryKey: ['permissions'] })
  })
})