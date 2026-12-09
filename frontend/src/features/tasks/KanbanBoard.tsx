import {
  DndContext, KeyboardSensor, PointerSensor, useDraggable, useDroppable, useSensor, useSensors,
  type DragEndEvent,
} from '@dnd-kit/core'
import { formatDate } from '../../utils/dates'
import { isTaskOverdue, PRIORITY_STYLES, TASK_COLUMNS, type Task, type TaskStatus } from './tasksApi'

interface KanbanBoardProps {
  tasks: Task[]
  canMove: boolean
  onMove: (task: Task, status: TaskStatus) => void
  onOpen: (task: Task) => void
}

export function KanbanBoard({ tasks, canMove, onMove, onOpen }: KanbanBoardProps) {
  const sensors = useSensors(
    useSensor(PointerSensor, { activationConstraint: { distance: 5 } }), // mouse/touch: a real drag, not a click
    useSensor(KeyboardSensor),                                           // Space to pick up, arrows, Space to drop
  )

  function handleDragEnd({ active, over }: DragEndEvent) {
    const task = active.data.current?.task as Task | undefined
    const status = over?.id as TaskStatus | undefined
    if (task && status && status !== task.status) onMove(task, status)
  }

  return (
    <DndContext sensors={sensors} onDragEnd={handleDragEnd}>
      <div className="grid gap-4 md:grid-cols-3">
        {TASK_COLUMNS.map((column) => (
          <BoardColumn
            key={column.status}
            status={column.status}
            label={column.label}
            tasks={tasks.filter((t) => t.status === column.status).sort((a, b) => a.sortOrder - b.sortOrder)}
            canMove={canMove}
            onOpen={onOpen}
          />
        ))}
      </div>
    </DndContext>
  )
}

interface BoardColumnProps {
  status: TaskStatus
  label: string
  tasks: Task[]
  canMove: boolean
  onOpen: (task: Task) => void
}

// A column is a "drop zone": its id is the status a card gets when dropped here.
function BoardColumn({ status, label, tasks, canMove, onOpen }: BoardColumnProps) {
  const { setNodeRef, isOver } = useDroppable({ id: status })

  return (
    <section
      ref={setNodeRef}
      aria-labelledby={`column-${status}`}
      className={`flex min-h-64 flex-col gap-3 rounded-xl border p-3 transition-colors ${
        isOver ? 'border-blue-500 bg-blue-50' : 'border-zinc-300 bg-zinc-50'
      }`}
    >
      <h2 id={`column-${status}`} className="flex items-center justify-between text-sm font-semibold text-zinc-700">
        {label}
        <span className="rounded-full bg-zinc-200 px-2 text-xs">{tasks.length}</span>
      </h2>
      {tasks.length === 0 && <p className="text-sm text-zinc-500">No tasks</p>}
      {tasks.map((task) => (
        <TaskCard key={task.id} task={task} canMove={canMove} onOpen={onOpen} />
      ))}
    </section>
  )
}

interface TaskCardProps {
  task: Task
  canMove: boolean
  onOpen: (task: Task) => void
}

// A card is "draggable" by its handle; clicking the title opens the details.
function TaskCard({ task, canMove, onOpen }: TaskCardProps) {
  const { attributes, listeners, setNodeRef, setActivatorNodeRef, transform, isDragging } = useDraggable({
    id: task.id,
    data: { task },
    disabled: !canMove,
  })
  const style = transform ? { transform: `translate3d(${transform.x}px, ${transform.y}px, 0)` } : undefined
  const overdue = isTaskOverdue(task)

  return (
    <article
      ref={setNodeRef}
      style={style}
      className={`rounded-lg border border-zinc-300 bg-white p-3 shadow-sm ${isDragging ? 'relative z-10 opacity-90 shadow-lg' : ''}`}
    >
      <div className="flex items-start gap-2">
        {canMove && (
          <button
            type="button"
            ref={setActivatorNodeRef}
            {...listeners}
            {...attributes}
            aria-label={`Move task: ${task.title}`}
            className="h-8 w-8 shrink-0 cursor-grab rounded text-zinc-500 hover:bg-zinc-100"
          >
            ⠿
          </button>
        )}
        <button type="button" onClick={() => onOpen(task)} className="min-w-0 flex-1 py-1 text-left font-medium hover:underline">
          {task.title}
        </button>
      </div>
      <div className="mt-2 flex flex-wrap items-center gap-2 text-xs">
        <span className={`rounded-full px-2 py-0.5 font-medium ${PRIORITY_STYLES[task.priority]}`}>{task.priority}</span>
        <span className="text-zinc-600">{task.assigneeName ?? 'Unassigned'}</span>
        {task.dueDate && (
          <span className={overdue ? 'font-semibold text-red-700' : 'text-zinc-600'}>
            {formatDate(task.dueDate)}
            {overdue && ' · Overdue'}
          </span>
        )}
      </div>
    </article>
  )
}