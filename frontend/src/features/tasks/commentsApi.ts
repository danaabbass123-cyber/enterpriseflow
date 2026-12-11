import { apiFetch, tenantFetch } from '../../services/http'

export interface Mention {
  userId: string
  displayName: string
}

export interface TaskComment {
  id: string
  taskId: string
  authorId: string
  authorName: string
  content: string
  createdAt: string
  editedAt: string | null
  mentions: Mention[]
}

export interface TaskActivity {
  id: string
  kind: string // Created, Changed, Commented, CommentEdited
  field: string | null
  oldValue: string | null
  newValue: string | null
  userId: string | null
  userName: string | null
  createdAt: string
}

// Who am I? Used to show "Edit" only on my own comments (the API checks again: 403).
export const getMe = () => apiFetch<{ id: string; email: string; name: string }>('/api/me')

export const getComments = (taskId: string) => tenantFetch<TaskComment[]>(`/api/tasks/${taskId}/comments`)

export const addComment = (taskId: string, content: string, mentionedUserIds: string[]) =>
  tenantFetch<TaskComment>(`/api/tasks/${taskId}/comments`, {
    method: 'POST',
    body: JSON.stringify({ content, mentionedUserIds }),
  })

export const editComment = (id: string, content: string, mentionedUserIds: string[]) =>
  tenantFetch<TaskComment>(`/api/comments/${id}`, {
    method: 'PATCH',
    body: JSON.stringify({ content, mentionedUserIds }),
  })

export const getTaskHistory = (taskId: string) => tenantFetch<TaskActivity[]>(`/api/tasks/${taskId}/history`)

// The API sends UTC ("...Z"); the browser shows it in the user's own time zone.
export function formatDateTime(value: string): string {
  return new Date(value).toLocaleString(undefined, { dateStyle: 'medium', timeStyle: 'short' })
}