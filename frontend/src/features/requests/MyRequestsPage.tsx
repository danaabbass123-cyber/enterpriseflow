import { useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { formatDate } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { LeaveRequestForm } from './LeaveRequestForm'
import { createRequest, getMyRequests, STATE_LABELS, STATE_STYLES, type LeaveDetails } from './requestsApi'

export function MyRequestsPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const [isCreating, setIsCreating] = useState(false)
  const idempotencyKey = useRef<string | null>(null)

  const requests = useQuery({ queryKey: ['my-requests', organizationId], queryFn: getMyRequests })

  // Concept 6: the key is made on the FIRST click and reused by any repeat click, until the request is created.
  async function create(details: LeaveDetails, submit: boolean) {
    idempotencyKey.current ??= crypto.randomUUID()
    const created = await createRequest(details, submit, idempotencyKey.current)
    idempotencyKey.current = null
    await queryClient.invalidateQueries({ queryKey: ['my-requests', organizationId] })
    setIsCreating(false)
    navigate(`/requests/${created.id}`)
  }

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">My requests</h1>
        {!isCreating && (
          <button type="button" onClick={() => setIsCreating(true)}
            className="h-11 rounded-lg bg-zinc-900 px-4 font-semibold text-white">+ New leave request</button>
        )}
      </div>

      {isCreating && (
        <section aria-labelledby="new-request-title" className="rounded-xl border border-zinc-300 bg-white p-5">
          <h2 id="new-request-title" className="mb-4 text-lg font-semibold">New leave request</h2>
          <LeaveRequestForm
            onSaveDraft={(details) => create(details, false)}
            onSubmit={(details) => create(details, true)}
            onCancel={() => setIsCreating(false)}
          />
        </section>
      )}

      {requests.isPending && <p className="text-zinc-600">Loading your requests...</p>}
      {requests.isError && <p role="alert" className="text-red-700">Could not load your requests.</p>}
      {requests.data?.length === 0 && !isCreating && (
        <p className="rounded-xl border border-zinc-300 bg-white p-5 text-zinc-600">You have no requests yet.</p>
      )}

      {requests.data && requests.data.length > 0 && (
        <ul className="flex flex-col gap-3">
          {requests.data.map((r) => (
            <li key={r.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-zinc-300 bg-white p-4">
              <div>
                <Link to={`/requests/${r.id}`} className="font-medium hover:underline">
                  {r.type} leave · {formatDate(r.startDate)} – {formatDate(r.endDate)}
                </Link>
                {r.currentApproverName && <p className="mt-1 text-sm text-zinc-600">Waiting for {r.currentApproverName}</p>}
              </div>
              <span className={`rounded-full px-3 py-1 text-xs font-semibold ${STATE_STYLES[r.state]}`}>{STATE_LABELS[r.state]}</span>
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}