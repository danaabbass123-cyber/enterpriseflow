import { useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useOrganization } from '../organizations/organizationContext'
import { usePermissions } from '../organizations/usePermissions'
import {
  ACCEPTED_FILES, deleteAttachment, downloadAttachment, formatSize, getAttachments,
  MAX_ATTACHMENT_BYTES, uploadAttachment, type Attachment,
} from './attachmentsApi'
import { formatDateTime, getMe } from './commentsApi'
import { errorMessage } from './tasksApi'

export function AttachmentsSection({ taskId }: { taskId: string }) {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const queryClient = useQueryClient()
  const inputRef = useRef<HTMLInputElement>(null)

  const [uploading, setUploading] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null)

  const me = useQuery({ queryKey: ['me'], queryFn: getMe, staleTime: Infinity })
  const attachmentsKey = ['attachments', organizationId, taskId]
  const attachments = useQuery({ queryKey: attachmentsKey, queryFn: () => getAttachments(taskId) })

  // A new or removed file also adds a line to the task's history.
  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: attachmentsKey })
    await queryClient.invalidateQueries({ queryKey: ['task-history', organizationId, taskId] })
  }

  async function handleFiles(files: FileList | null) {
    const file = files?.[0]
    if (!file) return
    setError(null)

    // Comfort, not security: say "too big" before uploading. The API checks again.
    if (file.size > MAX_ATTACHMENT_BYTES) {
      setError(`“${file.name}” is ${formatSize(file.size)}. The limit is 10 MB.`)
    } else if (file.size === 0) {
      setError(`“${file.name}” is empty.`)
    } else {
      setUploading(file.name)
      try {
        await uploadAttachment(organizationId, taskId, file)
        await refresh()
      } catch (err) {
        setError(err instanceof Error ? err.message : 'The upload failed.')
      } finally {
        setUploading(null)
      }
    }
    if (inputRef.current) inputRef.current.value = '' // allows picking the same file again
  }

  async function handleDownload(attachment: Attachment) {
    setError(null)
    try {
      await downloadAttachment(organizationId, attachment)
    } catch (err) {
      setError(err instanceof Error ? err.message : 'The download failed.')
    }
  }

  async function handleDelete(id: string) {
    setError(null)
    try {
      await deleteAttachment(id)
      setConfirmDeleteId(null)
      await refresh()
    } catch (err) {
      setError(errorMessage(err, 'Could not delete the file.'))
    }
  }

  const canDelete = (a: Attachment) => a.uploadedById === me.data?.id || can('tasks.assign')

  return (
    <div className="flex flex-col gap-4">
      {/* Drop a file here, or use the picker. */}
      <div
        onDragOver={(e) => e.preventDefault()}
        onDrop={(e) => {
          e.preventDefault()
          void handleFiles(e.dataTransfer.files)
        }}
        className="flex flex-col gap-2 rounded-lg border-2 border-dashed border-zinc-300 p-4"
      >
        <label htmlFor={`attach-${taskId}`} className="text-sm font-medium">Add a file</label>
        <input
          id={`attach-${taskId}`}
          ref={inputRef}
          type="file"
          accept={ACCEPTED_FILES}
          disabled={uploading !== null}
          onChange={(e) => void handleFiles(e.target.files)}
          className="block w-full text-sm file:mr-3 file:h-10 file:rounded-lg file:border-0 file:bg-zinc-900 file:px-4 file:font-semibold file:text-white disabled:opacity-60"
        />
        <p className="text-xs text-zinc-500">PDF, images, Word, Excel, PowerPoint, text or CSV · up to 10 MB · or drop a file here</p>
      </div>

      {uploading && <p role="status" className="text-sm text-zinc-700">Uploading “{uploading}”…</p>}
      {error && <p role="alert" className="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">{error}</p>}

      {attachments.isPending && <p className="text-sm text-zinc-600">Loading files…</p>}
      {attachments.isError && <p role="alert" className="text-sm text-red-700">Could not load the files.</p>}
      {attachments.data?.length === 0 && <p className="text-sm text-zinc-600">No files yet.</p>}

      {attachments.data && attachments.data.length > 0 && (
        <ul className="flex flex-col gap-2">
          {attachments.data.map((a) => (
            <li key={a.id} className="flex items-start justify-between gap-3 rounded-lg border border-zinc-200 bg-zinc-50 p-3">
              <div className="min-w-0">
                <button type="button" onClick={() => void handleDownload(a)}
                  className="block max-w-full truncate text-left text-sm font-medium underline" title={`Download ${a.fileName}`}>
                  {a.fileName}
                </button>
                <p className="text-xs text-zinc-500">
                  {formatSize(a.sizeBytes)} · {a.uploadedByName ?? 'Someone'} · {formatDateTime(a.createdAt)}
                </p>
              </div>

              {canDelete(a) && confirmDeleteId !== a.id && (
                <button type="button" onClick={() => setConfirmDeleteId(a.id)} aria-label={`Delete ${a.fileName}`}
                  className="shrink-0 text-sm text-red-700 underline">Delete</button>
              )}
              {confirmDeleteId === a.id && (
                <span className="flex shrink-0 items-center gap-2 text-sm">
                  <button type="button" onClick={() => void handleDelete(a.id)} className="h-8 rounded-lg bg-red-700 px-3 text-white">Delete</button>
                  <button type="button" onClick={() => setConfirmDeleteId(null)} className="h-8 rounded-lg border border-zinc-400 px-3">Cancel</button>
                </span>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}