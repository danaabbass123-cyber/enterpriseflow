import { useState, type FormEvent } from 'react'
import { TextField } from '../../components/ui/TextField'
import { ApiError } from '../../services/http'
import { STATUS_LABELS, type Project, type ProjectInput, type ProjectStatus } from './projectsApi'

interface ProjectFormProps {
  initial?: Project
  showStatus?: boolean
  submitLabel: string
  onSubmit: (input: ProjectInput) => Promise<void>
  onCancel: () => void
}

export function ProjectForm({ initial, showStatus = false, submitLabel, onSubmit, onCancel }: ProjectFormProps) {
  const [name, setName] = useState(initial?.name ?? '')
  const [description, setDescription] = useState(initial?.description ?? '')
  const [startDate, setStartDate] = useState(initial?.startDate ?? '')
  const [dueDate, setDueDate] = useState(initial?.dueDate ?? '')
  const [status, setStatus] = useState<ProjectStatus>(initial?.status ?? 'Active')
  const [error, setError] = useState<string | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setFieldErrors({})
    setIsSubmitting(true)
    try {
      await onSubmit({
        name,
        description: description.trim() || null,
        startDate: startDate || null,
        dueDate: dueDate || null,
        status,
      })
    } catch (err) {
      if (err instanceof ApiError) {
        setFieldErrors(err.problem?.errors ?? {})
        setError(err.problem?.title ?? 'Could not save the project.')
      } else {
        setError('Cannot reach the server.')
      }
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <form onSubmit={handleSubmit} className="flex flex-col gap-4 rounded-xl border border-zinc-300 bg-white p-5">
      {error && (
        <p role="alert" className="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">{error}</p>
      )}
      <TextField id="project-name" label="Name" required maxLength={200}
        value={name} onChange={(e) => setName(e.target.value)} error={fieldErrors.name?.[0]} />

      <div className="flex flex-col gap-1.5">
        <label htmlFor="project-description" className="text-sm font-medium">Description</label>
        <textarea id="project-description" rows={3} maxLength={2000}
          value={description} onChange={(e) => setDescription(e.target.value)}
          className="rounded-lg border border-zinc-400 px-3 py-2 text-[15px]" />
      </div>

      <div className="grid gap-4 sm:grid-cols-2">
        <TextField id="project-start" label="Start date" type="date"
          value={startDate} onChange={(e) => setStartDate(e.target.value)} error={fieldErrors.startDate?.[0]} />
        <TextField id="project-due" label="Due date" type="date"
          value={dueDate} onChange={(e) => setDueDate(e.target.value)} error={fieldErrors.dueDate?.[0]} />
      </div>

      {showStatus && (
        <div className="flex flex-col gap-1.5">
          <label htmlFor="project-status" className="text-sm font-medium">Status</label>
          <select id="project-status" value={status} onChange={(e) => setStatus(e.target.value as ProjectStatus)}
            className="h-11 rounded-lg border border-zinc-400 bg-white px-2">
            {(Object.keys(STATUS_LABELS) as ProjectStatus[]).map((value) => (
              <option key={value} value={value}>{STATUS_LABELS[value]}</option>
            ))}
          </select>
        </div>
      )}

      <div className="flex gap-3">
        <button type="submit" disabled={isSubmitting}
          className="h-11 rounded-lg bg-zinc-800 px-5 font-semibold text-white disabled:opacity-60">
          {isSubmitting ? 'Saving…' : submitLabel}
        </button>
        <button type="button" onClick={onCancel}
          className="h-11 rounded-lg border border-zinc-400 bg-white px-5 font-medium">
          Cancel
        </button>
      </div>
    </form>
  )
}