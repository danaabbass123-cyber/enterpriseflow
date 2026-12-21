import { useQueryClient } from '@tanstack/react-query'

export function SuspendedNotice() {
  const queryClient = useQueryClient()

  return (
    <div className="mx-auto mt-16 max-w-lg rounded-lg border border-amber-300 bg-amber-50 p-6">
      <h2 className="text-lg font-semibold text-amber-900">This company is suspended</h2>
      <p className="mt-2 text-sm text-amber-900">
        The platform administrator has suspended this company, so its projects, tasks and
        requests can't be opened right now. Contact your administrator for more details.
      </p>
      <p className="mt-2 text-sm text-amber-900">
        If you belong to another company, switch to it using the selector in the sidebar.
      </p>
      <button
        type="button"
        onClick={() => void queryClient.invalidateQueries({ queryKey: ['permissions'] })}
        className="mt-4 rounded-md bg-amber-600 px-3 py-1.5 text-sm font-medium text-white hover:bg-amber-700"
      >
        Try again
      </button>
    </div>
  )
}