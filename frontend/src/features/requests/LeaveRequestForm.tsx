import { useId, useState } from 'react'
import { errorMessage, fieldError } from '../tasks/tasksApi'
import { LEAVE_TYPES, type LeaveDetails, type LeaveType } from './requestsApi'

interface LeaveRequestFormProps {
  initial?: LeaveDetails
  onSaveDraft: (details: LeaveDetails) => Promise<void>
  onSubmit: (details: LeaveDetails) => Promise<void>
  onCancel: () => void
}

const FIELDS = ['type', 'startDate', 'endDate', 'reason']

export function LeaveRequestForm({ initial, onSaveDraft, onSubmit, onCancel }: LeaveRequestFormProps) {
  const id = useId()
  const [type, setType] = useState<LeaveType>(initial?.type ?? 'Annual')
  const [startDate, setStartDate] = useState(initial?.startDate ?? '')
  const [endDate, setEndDate] = useState(initial?.endDate ?? '')
  const [reason, setReason] = useState(initial?.reason ?? '')
  const [localError, setLocalError] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [isBusy, setIsBusy] = useState(false)

  async function run(action: (details: LeaveDetails) => Promise<void>) {
    setError(null)
    setLocalError(null)
    if (!startDate || !endDate) {
      setLocalError('Choose a start date and an end date.')
      return
    }
    setIsBusy(true)
    try {
      await action({ type, startDate, endDate, reason: reason.trim() || null })
    } catch (err) {
      setError(err)
    } finally {
      setIsBusy(false)
    }
  }

  const hasFieldError = FIELDS.some((f) => fieldError(error, f))
  const generalError = localError ?? (error != null && !hasFieldError ? errorMessage(error, 'Could not save the request.') : null)
  const inputClass = 'h-11 rounded-lg border border-zinc-400 bg-white px-3'

  return (
    <form onSubmit={(e) => { e.preventDefault(); void run(onSubmit) }} className="flex flex-col gap-4" noValidate>
      {generalError && <p role="alert" className="rounded-lg border border-red-300 bg-red-50 p-3 text-sm text-red-800">{generalError}</p>}

      <div className="grid gap-4 sm:grid-cols-3">
        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-type`} className="text-sm font-medium">Leave type</label>
          <select id={`${id}-type`} value={type} onChange={(e) => setType(e.target.value as LeaveType)} className={inputClass}>
            {LEAVE_TYPES.map((t) => <option key={t} value={t}>{t}</option>)}
          </select>
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-start`} className="text-sm font-medium">First day</label>
          <input id={`${id}-start`} type="date" value={startDate} onChange={(e) => setStartDate(e.target.value)}
            aria-describedby={fieldError(error, 'startDate') ? `${id}-start-error` : undefined} className={inputClass} />
          {fieldError(error, 'startDate') && <p id={`${id}-start-error`} className="text-sm text-red-700">{fieldError(error, 'startDate')}</p>}
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-end`} className="text-sm font-medium">Last day</label>
          <input id={`${id}-end`} type="date" value={endDate} min={startDate || undefined} onChange={(e) => setEndDate(e.target.value)}
            aria-describedby={fieldError(error, 'endDate') ? `${id}-end-error` : undefined} className={inputClass} />
          {fieldError(error, 'endDate') && <p id={`${id}-end-error`} className="text-sm text-red-700">{fieldError(error, 'endDate')}</p>}
        </div>
      </div>

      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-reason`} className="text-sm font-medium">Reason (optional)</label>
        <textarea id={`${id}-reason`} value={reason} onChange={(e) => setReason(e.target.value)} rows={3} maxLength={1000}
          className="rounded-lg border border-zinc-400 bg-white p-3" />
        {fieldError(error, 'reason') && <p className="text-sm text-red-700">{fieldError(error, 'reason')}</p>}
      </div>

      <div className="flex flex-wrap gap-2">
        <button type="submit" disabled={isBusy} className="h-11 rounded-lg bg-zinc-900 px-4 font-semibold text-white disabled:opacity-60">
          {isBusy ? 'Saving...' : 'Submit for approval'}
        </button>
        <button type="button" disabled={isBusy} onClick={() => void run(onSaveDraft)}
          className="h-11 rounded-lg border border-zinc-400 bg-white px-4 font-medium disabled:opacity-60">Save as draft</button>
        <button type="button" onClick={onCancel} className="h-11 rounded-lg px-4 text-zinc-700 underline">Cancel</button>
      </div>
    </form>
  )
}