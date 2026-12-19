import { useState } from 'react'
import { Link, useParams } from 'react-router'
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import { useOrganization } from '../organizations/organizationContext'
import { getMembers } from '../organizations/organizationsApi'
import { usePermissions } from '../organizations/usePermissions'
import { getProject } from '../projects/projectsApi'
import { CommentsSection } from './CommentsSection'
import { AttachmentsSection } from './AttachmentsSection'
import { HistoryList } from './HistoryList'
import { KanbanBoard } from './KanbanBoard'
import { TaskForm } from './TaskForm'
import {
  createTask, getBoard, moveErrorMessage, toUpdate, updateTask,
  type Task, type TaskFormValues, type TaskStatus,
} from './tasksApi'

type PanelTab = 'details' | 'comments' | 'history' | 'files'

const PANEL_TABS: { id: PanelTab; label: string }[] = [
  { id: 'details', label: 'Details' },
  { id: 'comments', label: 'Comments' },
  { id: 'history', label: 'History' },
  { id: 'files', label: 'Files' },
]
export function BoardPage() {
  const { projectId = '' } = useParams()
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const queryClient = useQueryClient()
  const boardKey = ['tasks', organizationId, projectId]

  const [message, setMessage] = useState<string | null>(null)
  const [isCreating, setIsCreating] = useState(false)
  const [openTaskId, setOpenTaskId] = useState<string | null>(null)
  const [tab, setTab] = useState<PanelTab>('details')
  const [reloadCount, setReloadCount] = useState(0)

  const project = useQuery({ queryKey: ['project', organizationId, projectId], queryFn: () => getProject(projectId), retry: false })
  const board = useQuery({ queryKey: boardKey, queryFn: () => getBoard(projectId), retry: false })
  const members = useQuery({ queryKey: ['members', organizationId], queryFn: getMembers })

  // Optimistic move: show it NOW, undo it if the server says no.
  const moveTask = useMutation({
    mutationFn: ({ task, status }: { task: Task; status: TaskStatus }) => updateTask(task.id, toUpdate(task, { status })),
    onMutate: async ({ task, status }) => {
      setMessage(null)
      await queryClient.cancelQueries({ queryKey: boardKey })
      const previous = queryClient.getQueryData<Task[]>(boardKey)
      queryClient.setQueryData<Task[]>(boardKey, (old) =>
        old?.map((t) => (t.id === task.id ? { ...t, status, sortOrder: Number.MAX_SAFE_INTEGER } : t)))
      return { previous }
    },
    onError: (error, _variables, context) => {
      if (context?.previous) queryClient.setQueryData(boardKey, context.previous) // the card slides back
      setMessage(moveErrorMessage(error))
    },
    onSuccess: (saved) => {
      queryClient.setQueryData<Task[]>(boardKey, (old) => old?.map((t) => (t.id === saved.id ? saved : t)))
    },
    onSettled: async (_data, _error, variables) => {
      await queryClient.invalidateQueries({ queryKey: boardKey })          // get the truth from the server
      await queryClient.invalidateQueries({ queryKey: ['my-tasks', organizationId] })
      await queryClient.invalidateQueries({ queryKey: ['task-history', organizationId, variables.task.id] })
    },
  })

  async function handleCreate(values: TaskFormValues) {
    const created = await createTask({
      projectId,
      title: values.title,
      description: values.description,
      priority: values.priority,
      assigneeId: values.assigneeId,
      dueDate: values.dueDate,
    })
    queryClient.setQueryData<Task[]>(boardKey, (old) => [...(old ?? []), created])
    await queryClient.invalidateQueries({ queryKey: ['my-tasks', organizationId] })
    setIsCreating(false)
  }

  async function handleSave(taskId: string, values: TaskFormValues) {
    const saved = await updateTask(taskId, values) // values.rowVersion = the version the form was opened with
    queryClient.setQueryData<Task[]>(boardKey, (old) => old?.map((t) => (t.id === saved.id ? saved : t)))
    await queryClient.invalidateQueries({ queryKey: ['my-tasks', organizationId] })
    await queryClient.invalidateQueries({ queryKey: ['task-history', organizationId, taskId] })
    setOpenTaskId(null)
  }

  async function handleReload() {
    await queryClient.refetchQueries({ queryKey: boardKey })
    setReloadCount((c) => c + 1) // a new key = the form re-opens with the latest version
  }

  function openTask(task: Task) {
    setOpenTaskId(task.id)
    setTab('details')
  }

  if (project.isPending || board.isPending) return <p className="text-zinc-600">Loading board...</p>

  if (project.isError || board.isError) {
    const error = project.error ?? board.error
    const notFound = error instanceof ApiError && error.status === 404
    return (
      <div className="flex flex-col gap-3">
        <p role="alert" className="text-red-700">{notFound ? 'Project not found.' : 'Could not load the board.'}</p>
        <Link to="/projects" className="underline">Back to projects</Link>
      </div>
    )
  }

  const tasks = board.data
  const selected = tasks.find((t) => t.id === openTaskId) ?? null
  const memberList = members.data ?? []

  return (
    <div className="flex flex-col gap-5">
      <Link to={`/projects/${projectId}`} className="text-sm text-zinc-600 underline">Back to project</Link>

      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">{project.data.name}: board</h1>
        {can('tasks.create') && !isCreating && (
          <button type="button" onClick={() => setIsCreating(true)}
            className="h-11 rounded-lg bg-zinc-900 px-4 font-semibold text-white">+ New task</button>
        )}
      </div>

      {message && (
        <div role="alert" className="flex items-start justify-between gap-3 rounded-lg border border-amber-300 bg-amber-50 p-3 text-sm text-amber-900">
          <span>{message}</span>
          <button type="button" onClick={() => setMessage(null)} className="font-semibold underline">Dismiss</button>
        </div>
      )}

      {isCreating && (
        <section aria-labelledby="new-task-title" className="rounded-xl border border-zinc-300 bg-white p-5">
          <h2 id="new-task-title" className="mb-4 text-lg font-semibold">New task</h2>
          <TaskForm members={memberList} canAssign={can('tasks.assign')} submitLabel="Create task"
            onSubmit={handleCreate} onCancel={() => setIsCreating(false)} />
        </section>
      )}

      <KanbanBoard
        tasks={tasks}
        canMove={can('tasks.update')}
        onMove={(task, status) => moveTask.mutate({ task, status })}
        onOpen={openTask}
      />

      <p className="text-xs text-zinc-500">
        Tip: drag a card by its handle, or open a task and change its Status (works with the keyboard too).
      </p>

      {selected && (
        <div className="fixed inset-0 z-20 flex justify-end bg-black/30">
          <aside
            role="dialog"
            aria-modal="true"
            aria-labelledby="task-panel-title"
            onKeyDown={(e) => { if (e.key === 'Escape') setOpenTaskId(null) }}
            className="flex h-full w-full max-w-md flex-col overflow-y-auto bg-white p-6 shadow-xl"
          >
            <div className="mb-3 flex items-center justify-between gap-3">
              <h2 id="task-panel-title" className="truncate text-lg font-semibold">{selected.title}</h2>
              <button type="button" onClick={() => setOpenTaskId(null)} aria-label="Close task details"
                className="h-10 w-10 shrink-0 rounded-lg text-xl hover:bg-zinc-100">×</button>
            </div>

            <div role="tablist" aria-label="Task sections" className="mb-4 flex gap-1 border-b border-zinc-200">
              {PANEL_TABS.map((t) => (
                <button
                  key={t.id}
                  type="button"
                  role="tab"
                  id={`task-tab-${t.id}`}
                  aria-selected={tab === t.id}
                  aria-controls={`task-panel-${t.id}`}
                  onClick={() => setTab(t.id)}
                  className={`-mb-px h-10 border-b-2 px-3 text-sm ${
                    tab === t.id ? 'border-zinc-900 font-semibold text-zinc-900' : 'border-transparent text-zinc-600 hover:text-zinc-900'
                  }`}
                >
                  {t.label}
                </button>
              ))}
            </div>

            <div role="tabpanel" id={`task-panel-${tab}`} aria-labelledby={`task-tab-${tab}`}>
              {tab === 'details' && (
                <TaskForm
                  key={`${selected.id}-${reloadCount}`}
                  initial={selected}
                  members={memberList}
                  canAssign={can('tasks.assign')}
                  showStatus
                  submitLabel="Save changes"
                  onSubmit={(values) => handleSave(selected.id, values)}
                  onCancel={() => setOpenTaskId(null)}
                  onReload={() => void handleReload()}
                />
              )}
              {tab === 'comments' && (
                <CommentsSection taskId={selected.id} members={memberList} canComment={can('comments.create')} />
              )}
              {tab === 'history' && <HistoryList taskId={selected.id} />}
                            {tab === 'files' && <AttachmentsSection taskId={selected.id} />}
            </div>
          </aside>
        </div>
      )}
    </div>
  )
}