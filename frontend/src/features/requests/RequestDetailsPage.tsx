import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import { formatDate } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { getMembers } from '../organizations/organizationsApi'
import { usePermissions } from '../organizations/usePermissions'
import { formatDateTime, getMe } from '../tasks/commentsApi'
import { errorMessage, isConflict } from '../tasks/tasksApi'
import { LeaveRequestForm } from './LeaveRequestForm'
import {
  ACTION_LABELS, APPROVER_ROLES, cancelRequest, decide, delegateRequest, getRequest,
  STATE_LABELS, STATE_STYLES, submitRequest, updateRequest, type LeaveRequest,
} from './requestsApi'

type Mode = 'view' | 'edit' | 'reject' | 'return' | 'delegate' | 'cancel'

export function RequestDetailsPage() {
  const { requestId = '' } = useParams()
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const queryClient = useQueryClient()
  const requestKey = ['request', organizationId, requestId]

  const [mode, setMode] = useState<Mode>('view')
  const [reason, setReason] = useState('')
  const [delegateTo, setDelegateTo] = useState('')
  const [error, setError] = useState<unknown>(null)
  const [isBusy, setIsBusy] = useState(false)

  const me = useQuery({ queryKey: ['me'], queryFn: getMe, staleTime: Infinity })
  const request = useQuery({ queryKey: requestKey, queryFn: () => getRequest(requestId), retry: false })
  const members = useQuery({ queryKey: ['members', organizationId], queryFn: getMembers, enabled: can('requests.approve') })

  async function apply(updated: LeaveRequest) {
    queryClient.setQueryData(requestKey, updated)
    await queryClient.invalidateQueries({ queryKey: ['my-requests', organizationId] })
    await queryClient.invalidateQueries({ queryKey: ['approvals', organizationId] })
    setMode('view')
    setReason('')
    setDelegateTo('')
  }

  async function act(call: () => Promise<LeaveRequest>) {
    setError(null)
    setIsBusy(true)
    try {
      await apply(await call())
    } catch (err) {
      setError(err)
    } finally {
      setIsBusy(false)
    }
  }

  async function reload() {
    setError(null)
    setMode('view')
    await request.refetch()
  }

  if (request.isPending) return <p className="text-zinc-600">Loading request...</p>

  if (request.isError) {
    const notFound = request.error instanceof ApiError && request.error.status === 404
    return (
      <div className="flex flex-col gap-3">
        <p role="alert" className="text-red-700">{notFound ? 'Request not found.' : 'Could not load the request.'}</p>
        <Link to="/requests" className="underline">Back to my requests</Link>
      </div>
    )
  }

  const r = request.data
  const isSubmitter = r.submitterId === me.data?.id
  const isApprover = r.currentApproverId !== null && r.currentApproverId === me.data?.id
  const isEditable = r.state === 'Draft' || r.state === 'Returned'
  const isOpen = isEditable || r.state === 'ManagerReview' || r.state === 'HrReview'
  const delegates = (members.data ?? []).filter(
    (m) => APPROVER_ROLES.includes(m.role) && m.userId !== me.data?.id && m.userId !== r.submitterId)

  const button = 'h-10 rounded-lg px-4 text-sm font-semibold disabled:opacity-60'

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-5">
      <Link to={isSubmitter ? '/requests' : '/approvals'} className="text-sm text-zinc-600 underline">
        {isSubmitter ? 'Back to my requests' : 'Back to approvals'}
      </Link>

      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold">{r.type} leave · {formatDate(r.startDate)} – {formatDate(r.endDate)}</h1>
          <p className="mt-1 text-sm text-zinc-600">
            Requested by {r.submitterName}
            {isOpen && r.currentApproverName && ` · waiting for ${r.currentApproverName}`}
            {r.workflowVersion && ` · workflow v${r.workflowVersion}`}
          </p>
        </div>
        <span className={`rounded-full px-3 py-1 text-xs font-semibold ${STATE_STYLES[r.state]}`}>{STATE_LABELS[r.state]}</span>
      </div>

      {error != null && (
        <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border border-red-300 bg-red-50 p-3 text-sm text-red-800">
          <span>{errorMessage(error, 'Could not complete the action.')}</span>
          {isConflict(error) && (
            <button type="button" onClick={() => void reload()} className="font-semibold underline">Reload the latest version</button>
          )}
        </div>
      )}

      {mode === 'edit' ? (
        <section className="rounded-xl border border-zinc-300 bg-white p-5">
          <h2 className="mb-4 text-lg font-semibold">Edit request</h2>
          <LeaveRequestForm
            initial={{ type: r.type, startDate: r.startDate, endDate: r.endDate, reason: r.reason }}
            onSaveDraft={async (details) => apply(await updateRequest(r.id, r.rowVersion, details))}
            onSubmit={async (details) => {
              const saved = await updateRequest(r.id, r.rowVersion, details)
              queryClient.setQueryData(requestKey, saved) // keep the new version even if submitting fails
              await apply(await submitRequest(r.id, saved.rowVersion))
            }}
            onCancel={() => setMode('view')}
          />
        </section>
      ) : (
        <dl className="grid gap-4 rounded-xl border border-zinc-300 bg-white p-5 sm:grid-cols-3">
          <div><dt className="text-xs text-zinc-600">Type</dt><dd className="mt-1 font-medium">{r.type}</dd></div>
          <div><dt className="text-xs text-zinc-600">Dates</dt><dd className="mt-1 font-medium">{formatDate(r.startDate)} – {formatDate(r.endDate)}</dd></div>
          <div><dt className="text-xs text-zinc-600">Submitted</dt><dd className="mt-1 font-medium">{r.submittedAt ? formatDateTime(r.submittedAt) : 'Not yet'}</dd></div>
          <div className="sm:col-span-3"><dt className="text-xs text-zinc-600">Reason</dt><dd className="mt-1 whitespace-pre-line">{r.reason ?? 'No reason given.'}</dd></div>
        </dl>
      )}

      {/* The buttons follow the state machine: only the moves allowed for YOU, NOW. */}
      {mode === 'view' && (isSubmitter && isOpen || isApprover) && (
        <section aria-label="Actions" className="flex flex-wrap gap-2">
          {isSubmitter && isEditable && (
            <>
              <button type="button" disabled={isBusy} onClick={() => void act(() => submitRequest(r.id, r.rowVersion))}
                className={`${button} bg-zinc-900 text-white`}>Submit for approval</button>
              <button type="button" onClick={() => setMode('edit')} className={`${button} border border-zinc-400 bg-white`}>Edit</button>
            </>
          )}
          {isApprover && (
            <>
              <button type="button" disabled={isBusy} onClick={() => void act(() => decide(r.id, 'approve', r.rowVersion, null))}
                className={`${button} bg-green-700 text-white`}>Approve</button>
              <button type="button" onClick={() => setMode('return')} className={`${button} border border-zinc-400 bg-white`}>Return for changes</button>
              <button type="button" onClick={() => setMode('reject')} className={`${button} border border-red-300 bg-white text-red-700`}>Reject</button>
              <button type="button" onClick={() => setMode('delegate')} className={`${button} border border-zinc-400 bg-white`}>Delegate</button>
            </>
          )}
          {isSubmitter && isOpen && (
            <button type="button" onClick={() => setMode('cancel')} className={`${button} text-red-700 underline`}>Cancel request</button>
          )}
        </section>
      )}

      {(mode === 'reject' || mode === 'return') && (
        <section className="flex flex-col gap-2 rounded-xl border border-zinc-300 bg-white p-5">
          <label htmlFor="decision-reason" className="text-sm font-medium">
            {mode === 'reject' ? 'Why are you rejecting this request?' : 'What should the employee change?'} (required)
          </label>
          <textarea id="decision-reason" value={reason} onChange={(e) => setReason(e.target.value)} rows={3} maxLength={1000}
            className="rounded-lg border border-zinc-400 bg-white p-3" />
          <div className="flex gap-2">
            <button type="button" disabled={isBusy || !reason.trim()}
              onClick={() => void act(() => decide(r.id, mode, r.rowVersion, reason.trim()))}
              className={`${button} ${mode === 'reject' ? 'bg-red-700' : 'bg-zinc-900'} text-white`}>
              {mode === 'reject' ? 'Reject request' : 'Return to employee'}
            </button>
            <button type="button" onClick={() => setMode('view')} className={`${button} border border-zinc-400 bg-white`}>Back</button>
          </div>
        </section>
      )}

      {mode === 'delegate' && (
        <section className="flex flex-col gap-2 rounded-xl border border-zinc-300 bg-white p-5">
          <label htmlFor="delegate-to" className="text-sm font-medium">Hand this decision to</label>
          <select id="delegate-to" value={delegateTo} onChange={(e) => setDelegateTo(e.target.value)}
            className="h-11 rounded-lg border border-zinc-400 bg-white px-3">
            <option value="">Choose an approver...</option>
            {delegates.map((m) => <option key={m.userId} value={m.userId}>{m.displayName} ({m.role})</option>)}
          </select>
          <label htmlFor="delegate-reason" className="text-sm font-medium">Note (optional)</label>
          <input id="delegate-reason" value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000}
            className="h-11 rounded-lg border border-zinc-400 bg-white px-3" />
          <div className="flex gap-2">
            <button type="button" disabled={isBusy || !delegateTo}
              onClick={() => void act(() => delegateRequest(r.id, r.rowVersion, delegateTo, reason.trim() || null))}
              className={`${button} bg-zinc-900 text-white`}>Delegate</button>
            <button type="button" onClick={() => setMode('view')} className={`${button} border border-zinc-400 bg-white`}>Back</button>
          </div>
        </section>
      )}

      {mode === 'cancel' && (
        <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border border-red-300 bg-red-50 p-3 text-sm text-red-800">
          <span>Cancel this request? This cannot be undone.</span>
          <button type="button" disabled={isBusy} onClick={() => void act(() => cancelRequest(r.id, r.rowVersion))}
            className={`${button} bg-red-700 text-white`}>Yes, cancel it</button>
          <button type="button" onClick={() => setMode('view')} className={`${button} border border-zinc-400 bg-white`}>Keep it</button>
        </div>
      )}

      <section aria-labelledby="timeline-title" className="rounded-xl border border-zinc-300 bg-white p-5">
        <h2 id="timeline-title" className="mb-3 text-sm font-semibold text-zinc-600">Timeline</h2>
        {r.timeline.length === 0 ? (
          <p className="text-sm text-zinc-600">Nothing has happened yet: this request is still a draft.</p>
        ) : (
          <ol className="flex flex-col gap-3">
            {r.timeline.map((t) => (
              <li key={t.id} className="border-l-2 border-zinc-300 pl-3">
                <p className="text-sm"><span className="font-semibold">{t.actorName}</span> {ACTION_LABELS[t.action] ?? t.action}</p>
                {t.reason && <p className="mt-1 text-sm italic text-zinc-700">“{t.reason}”</p>}
                <p className="text-xs text-zinc-500">
                  {formatDateTime(t.createdAt)} · {STATE_LABELS[t.fromState]} → {STATE_LABELS[t.toState]}
                </p>
              </li>
            ))}
          </ol>
        )}
      </section>
    </div>
  )
}