import { Link } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { formatDate } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { formatDateTime } from '../tasks/commentsApi'
import { getInbox } from './requestsApi'

export function ApprovalsPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''

  const inbox = useQuery({ queryKey: ['approvals', organizationId], queryFn: getInbox })

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-5">
      <div>
        <h1 className="text-2xl font-semibold">Approvals</h1>
        <p className="mt-1 text-sm text-zinc-600">Requests waiting for your decision, oldest first.</p>
      </div>

      {inbox.isPending && <p className="text-zinc-600">Loading...</p>}
      {inbox.isError && <p role="alert" className="text-red-700">Could not load your approvals.</p>}
      {inbox.data?.length === 0 && (
        <p className="rounded-xl border border-zinc-300 bg-white p-5 text-zinc-600">Nothing is waiting for you.</p>
      )}

      {inbox.data && inbox.data.length > 0 && (
        <ul className="flex flex-col gap-3">
          {inbox.data.map((r) => (
            <li key={r.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-zinc-300 bg-white p-4">
              <div>
                <p className="font-medium">{r.submitterName} · {r.type} leave</p>
                <p className="mt-1 text-sm text-zinc-600">
                  {formatDate(r.startDate)} – {formatDate(r.endDate)}
                  {' · '}
                  {r.state === 'HrReview' ? 'HR step' : 'Manager step'}
                  {r.submittedAt && ` · submitted ${formatDateTime(r.submittedAt)}`}
                </p>
              </div>
              <Link to={`/requests/${r.id}`} className="h-10 rounded-lg bg-zinc-900 px-4 py-2 text-sm font-semibold text-white">Review</Link>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}