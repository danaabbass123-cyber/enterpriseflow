import { ApiError, tenantFetch } from '../../services/http'

export type TaskStatus = 'Todo' | 'InProgress' | 'Done'
export type TaskPriority = 'Low' | 'Medium' | 'High'

export interface Task {
  id: string
  projectId: string
  title: string
  description: string | null
  status: TaskStatus
  priority: TaskPriority
  assigneeId: string | null
  assigneeName: string | null
  dueDate: string | null
  sortOrder: number
  rowVersion: string
  createdAt: string
}

// Everything the PATCH needs. rowVersion = the version the person READ (Concept 6).
export interface TaskFormValues {
  rowVersion: string
  title: string
  description: string | null
  status: TaskStatus
  priority: TaskPriority
  assigneeId: string | null
  dueDate: string | null
}

export interface NewTaskInput {
  projectId: string
  title: string
  description: string | null
  priority: TaskPriority
  assigneeId: string | null
  dueDate: string | null
}

export const TASK_COLUMNS: { status: TaskStatus; label: string }[] = [
  { status: 'Todo', label: 'To do' },
  { status: 'InProgress', label: 'In progress' },
  { status: 'Done', label: 'Done' },
]

export const TASK_STATUS_LABELS: Record<TaskStatus, string> = { Todo: 'To do', InProgress: 'In progress', Done: 'Done' }

export const PRIORITIES: TaskPriority[] = ['Low', 'Medium', 'High']

export const PRIORITY_STYLES: Record<TaskPriority, string> = {
  Low: 'bg-zinc-100 text-zinc-700',
  Medium: 'bg-amber-100 text-amber-900',
  High: 'bg-red-100 text-red-800',
}

export const getBoard = (projectId: string) => tenantFetch<Task[]>(`/api/projects/${projectId}/tasks`)

export const getMyTasks = () => tenantFetch<Task[]>('/api/me/tasks')

export const createTask = (input: NewTaskInput) =>
  tenantFetch<Task>('/api/tasks', { method: 'POST', body: JSON.stringify(input) })

export const updateTask = (id: string, values: TaskFormValues) =>
  tenantFetch<Task>(`/api/tasks/${id}`, { method: 'PATCH', body: JSON.stringify(values) })

// The full PATCH body from a task the person read, plus their changes.
export function toUpdate(task: Task, changes: Partial<Omit<TaskFormValues, 'rowVersion'>> = {}): TaskFormValues {
  return {
    rowVersion: task.rowVersion,
    title: task.title,
    description: task.description,
    status: task.status,
    priority: task.priority,
    assigneeId: task.assigneeId,
    dueDate: task.dueDate,
    ...changes,
  }
}

export function isTaskOverdue(task: Task): boolean {
  if (!task.dueDate || task.status === 'Done') return false
  const today = new Date().toLocaleDateString('en-CA') // YYYY-MM-DD in local time
  return task.dueDate < today
}

// ---------- errors ----------

export const isConflict = (err: unknown) => err instanceof ApiError && err.status === 409

export function errorMessage(err: unknown, fallback: string): string {
  if (err instanceof ApiError) return err.problem?.title ?? fallback
  return 'Cannot reach the server.'
}

export function fieldError(err: unknown, field: string): string | undefined {
  if (!(err instanceof ApiError)) return undefined
  const problem = err.problem as unknown as { errors?: Record<string, string[]> } | null
  return problem?.errors?.[field]?.[0]
}

export function moveErrorMessage(err: unknown): string {
  if (isConflict(err)) return 'Someone else changed this task at the same time. The board was refreshed: check it and try again.'
  if (err instanceof ApiError && err.status === 403) return 'You can only move tasks that are assigned to you.'
  return errorMessage(err, 'Could not move the task.')
}