import { useId, useState } from 'react'
import type { Member } from '../organizations/organizationsApi'
import {
  errorMessage, fieldError, isConflict, PRIORITIES, TASK_COLUMNS,
  type Task, type TaskFormValues, type TaskPriority, type TaskStatus,
} from './tasksApi'

interface TaskFormProps {
  initial?: Task
  members: Member[]
  canAssign: boolean
  showStatus?: boolean
  submitLabel: string
  onSubmit: (values: TaskFormValues) => Promise<void>
  onCancel: () => void
  onReload?: () => void
}

export function TaskForm({ initial, members, canAssign, showStatus = false, submitLabel, onSubmit, onCancel, onReload }: TaskFormProps) {
  const id = useId()
  // Concept 6: the form remembers the version it was OPENED with, even if the board refreshes meanwhile.
  const [rowVersion] = useState(initial?.rowVersion ?? '')
  const [title, setTitle] = useState(initial?.title ?? '')
  const [description, setDescription] = useState(initial?.description ?? '')
  const [status, setStatus] = useState<TaskStatus>(initial?.status ?? 'Todo')
  const [priority, setPriority] = useState<TaskPriority>(initial?.priority ?? 'Medium')
  const [assigneeId, setAssigneeId] = useState(initial?.assigneeId ?? '')
  const [dueDate, setDueDate] = useState(initial?.dueDate ?? '')
  const [error, setError] = useState<unknown>(null)
  const [isSaving, setIsSaving] = useState(false)

  async function save() {
    setError(null)
    setIsSaving(true)
    try {
      await onSubmit({
        rowVersion,
        title: title.trim(),
        description: description.trim() || null,
        status,
        priority,
        assigneeId: assigneeId || null,
        dueDate: dueDate || null,
      })
    } catch (err) {
      setError(err)
    } finally {
      setIsSaving(false)
    }
  }

  const titleError = fieldError(error, 'title')
  const assigneeError = fieldError(error, 'assigneeId')
  const inputClass = 'h-11 rounded-lg border border-zinc-400 bg-white px-3'

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault()
        void save()
      }}
      className="flex flex-col gap-4"
      noValidate
    >
      {error != null && (
        <div role="alert" className="rounded-lg border border-red-300 bg-red-50 p-3 text-sm text-red-800">
          {isConflict(error)
            ? 'Someone else changed this task while you were editing. Load the latest version, then make your change again.'
            : errorMessage(error, 'Could not save the task.')}
          {isConflict(error) && onReload && (
            <button type="button" onClick={onReload} className="ml-2 font-semibold underline">
              Load latest version
            </button>
          )}
        </div>
      )}

      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-title`} className="text-sm font-medium">Title</label>
        <input id={`${id}-title`} value={title} onChange={(e) => setTitle(e.target.value)} maxLength={200} required
          aria-invalid={titleError ? true : undefined} aria-describedby={titleError ? `${id}-title-error` : undefined}
          className={inputClass} />
        {titleError && <p id={`${id}-title-error`} className="text-sm text-red-700">{titleError}</p>}
      </div>

      <div className="flex flex-col gap-1">
        <label htmlFor={`${id}-description`} className="text-sm font-medium">Description</label>
        <textarea id={`${id}-description`} value={description} onChange={(e) => setDescription(e.target.value)}
          rows={4} maxLength={4000} className="rounded-lg border border-zinc-400 bg-white p-3" />
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        {showStatus && (
          <div className="flex flex-col gap-1">
            <label htmlFor={`${id}-status`} className="text-sm font-medium">Status</label>
            <select id={`${id}-status`} value={status} onChange={(e) => setStatus(e.target.value as TaskStatus)} className={inputClass}>
              {TASK_COLUMNS.map((c) => <option key={c.status} value={c.status}>{c.label}</option>)}
            </select>
          </div>
        )}

        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-priority`} className="text-sm font-medium">Priority</label>
          <select id={`${id}-priority`} value={priority} onChange={(e) => setPriority(e.target.value as TaskPriority)} className={inputClass}>
            {PRIORITIES.map((p) => <option key={p} value={p}>{p}</option>)}
          </select>
        </div>

        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-assignee`} className="text-sm font-medium">Assignee</label>
          <select id={`${id}-assignee`} value={assigneeId} onChange={(e) => setAssigneeId(e.target.value)}
            disabled={!canAssign} aria-describedby={assigneeError ? `${id}-assignee-error` : undefined}
            className={`${inputClass} disabled:bg-zinc-100`}>
            <option value="">Unassigned</option>
            {members.map((m) => <option key={m.userId} value={m.userId}>{m.displayName}</option>)}
          </select>
          {assigneeError && <p id={`${id}-assignee-error`} className="text-sm text-red-700">{assigneeError}</p>}
        </div>

        <div className="flex flex-col gap-1">
          <label htmlFor={`${id}-due`} className="text-sm font-medium">Due date</label>
          <input id={`${id}-due`} type="date" value={dueDate} onChange={(e) => setDueDate(e.target.value)} className={inputClass} />
        </div>
      </div>

      <div className="flex gap-2">
        <button type="submit" disabled={isSaving} className="h-11 rounded-lg bg-zinc-900 px-4 font-semibold text-white disabled:opacity-60">
          {isSaving ? 'Saving...' : submitLabel}
        </button>
        <button type="button" onClick={onCancel} className="h-11 rounded-lg border border-zinc-400 bg-white px-4 font-medium">
          Cancel
        </button>
      </div>
    </form>
  )
}