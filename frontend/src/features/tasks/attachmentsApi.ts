import { getAccessToken, refreshAccessToken, tenantFetch } from '../../services/http'

export interface Attachment {
  id: string
  taskId: string
  fileName: string
  contentType: string
  sizeBytes: number
  uploadedById: string
  uploadedByName: string | null
  createdAt: string
}

export const MAX_ATTACHMENT_BYTES = 10 * 1024 * 1024
// A hint for the file picker only: the API decides by looking at the file's bytes.
export const ACCEPTED_FILES = '.pdf,.png,.jpg,.jpeg,.gif,.docx,.xlsx,.pptx,.txt,.csv'

export const getAttachments = (taskId: string) => tenantFetch<Attachment[]>(`/api/tasks/${taskId}/attachments`)

export const deleteAttachment = (id: string) => tenantFetch<void>(`/api/attachments/${id}`, { method: 'DELETE' })

// Uploads and downloads are not JSON, so they use fetch directly, with the same token + organization headers.
async function sendWithAuth(url: string, organizationId: string, init: RequestInit = {}) {
  const send = () =>
    fetch(url, {
      ...init,
      headers: { Authorization: `Bearer ${getAccessToken() ?? ''}`, 'X-Organization-Id': organizationId },
    })
  let response = await send()
  if (response.status === 401) {
    await refreshAccessToken() // the 15-minute token expired: get a new one, try once more
    response = await send()
  }
  return response
}

export async function uploadAttachment(organizationId: string, taskId: string, file: File): Promise<Attachment> {
  const form = new FormData()
  form.append('file', file, file.name) // the browser sets the multipart Content-Type itself

  const response = await sendWithAuth(`/api/tasks/${taskId}/attachments`, organizationId, { method: 'POST', body: form })
  if (!response.ok) {
    const problem = (await response.json().catch(() => null)) as { title?: string; errors?: Record<string, string[]> } | null
    throw new Error(
      problem?.errors?.file?.[0] ??
        (response.status === 413 ? 'The file is larger than 10 MB.' : problem?.title ?? 'The upload failed.'),
    )
  }
  return (await response.json()) as Attachment
}

export async function downloadAttachment(organizationId: string, attachment: Attachment) {
  const response = await sendWithAuth(`/api/attachments/${attachment.id}/download`, organizationId)
  if (!response.ok) throw new Error(response.status === 404 ? 'This file no longer exists.' : 'The download failed.')

  const link = document.createElement('a')
  link.href = URL.createObjectURL(await response.blob())
  link.download = attachment.fileName
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 1000)
}

export function formatSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`
}