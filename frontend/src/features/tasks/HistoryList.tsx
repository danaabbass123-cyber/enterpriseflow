import { useQuery } from '@tanstack/react-query'
import { formatDate } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { formatDateTime, getTaskHistory, type TaskActivity } from './commentsApi'
import { TASK_STATUS_LABELS, type TaskStatus } from './tasksApi'

export function HistoryList({ taskId }: { taskId: string }) {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''

  const history = useQuery({ queryKey: ['task-history', organizationId, taskId], queryFn: () => getTaskHistory(taskId) })

  if (history.isPending) return <p className="text-sm text-zinc-600">Loading history...</p>
  if (history.isError) return <p role="alert" className="text-sm text-red-700">Could not load the history.</p>
  if (history.data.length === 0) return <p className="text-sm text-zinc-600">No changes recorded yet.</p>

  return (
    <ol className="flex flex-col gap-3">
      {history.data.map((a) => (
        <li key={a.id} className="border-l-2 border-zinc-300 pl-3">
          <p className="text-sm">
            <span className="font-semibold">{a.userName ?? 'Someone'}</span> {describe(a)}
          </p>
          {a.kind === 'CommentEdited' && (
            <p className="mt-1 text-sm">
              <del className="text-zinc-500">{a.oldValue}</del>
              <br />
              <ins className="no-underline">{a.newValue}</ins>
            </p>
          )}
          <p className="text-xs text-zinc-500">{formatDateTime(a.createdAt)}</p>
        </li>
      ))}
    </ol>
  )
}

const FIELD_LABELS: Record<string, string> = {
  Title: 'the title',
  Description: 'the description',
  Status: 'the status',
  Priority: 'the priority',
  Assignee: 'the assignee',
  DueDate: 'the due date',
}

function describe(a: TaskActivity): string {
  switch (a.kind) {
    case 'Created':
      return 'created the task'
    case 'Commented':
      return 'commented'
    case 'CommentEdited':
      return 'edited a comment:'
          case 'Attached':
      return `attached the file "${a.newValue}"`
    case 'AttachmentRemoved':
      return `removed the file "${a.oldValue}"`
    default:
      if (a.field === 'IsDeleted') return a.newValue === 'True' ? 'deleted the task' : 'restored the task'
      return `changed ${FIELD_LABELS[a.field ?? ''] ?? a.field} from ${show(a.field, a.oldValue)} to ${show(a.field, a.newValue)}`
  }
}

function show(field: string | null, value: string | null): string {
  if (value === null || value === '') return field === 'Assignee' ? 'Unassigned' : 'empty'
  if (field === 'Status') return TASK_STATUS_LABELS[value as TaskStatus] ?? value
  if (field === 'DueDate') return formatDate(value)
  if (field === 'Title' || field === 'Description') return `"${value.length > 60 ? `${value.slice(0, 60)}...` : value}"`
  return value
}