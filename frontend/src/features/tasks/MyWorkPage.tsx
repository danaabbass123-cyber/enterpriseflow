import { Link } from 'react-router'
import { useQuery } from '@tanstack/react-query'
import { formatDate } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { getMyTasks, isTaskOverdue, PRIORITY_STYLES, TASK_STATUS_LABELS } from './tasksApi'

export function MyWorkPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''

  const tasks = useQuery({ queryKey: ['my-tasks', organizationId], queryFn: getMyTasks })

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-5">
      <div>
        <h1 className="text-2xl font-semibold">My work</h1>
        <p className="mt-1 text-sm text-zinc-600">Your open tasks in {activeOrganization?.name}, soonest due first.</p>
      </div>

      {tasks.isPending && <p className="text-zinc-600">Loading your tasks...</p>}
      {tasks.isError && <p role="alert" className="text-red-700">Could not load your tasks.</p>}
      {tasks.data?.length === 0 && (
        <p className="rounded-xl border border-zinc-300 bg-white p-5 text-zinc-600">Nothing is assigned to you right now.</p>
      )}

      {tasks.data && tasks.data.length > 0 && (
        <ul className="flex flex-col gap-3">
          {tasks.data.map((task) => {
            const overdue = isTaskOverdue(task)
            return (
              <li key={task.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-zinc-300 bg-white p-4">
                <div className="min-w-0">
                  <Link to={`/projects/${task.projectId}/board`} className="font-medium hover:underline">{task.title}</Link>
                  <p className="mt-1 text-sm text-zinc-600">{TASK_STATUS_LABELS[task.status]}</p>
                </div>
                <div className="flex items-center gap-3 text-sm">
                  <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${PRIORITY_STYLES[task.priority]}`}>{task.priority}</span>
                  <span className={overdue ? 'font-semibold text-red-700' : 'text-zinc-600'}>
                    {task.dueDate ? formatDate(task.dueDate) : 'No due date'}
                    {overdue && ' · Overdue'}
                  </span>
                </div>
              </li>
            )
          })}
        </ul>
      )}
    </div>
  )
}