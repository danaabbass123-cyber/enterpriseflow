import { Fragment, useId, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useOrganization } from '../organizations/organizationContext'
import { addComment, editComment, formatDateTime, getComments, getMe, type Mention } from './commentsApi'
import { errorMessage, fieldError } from './tasksApi'

interface CommentsSectionProps {
  taskId: string
  members: Mention[]
  canComment: boolean
}

export function CommentsSection({ taskId, members, canComment }: CommentsSectionProps) {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const queryClient = useQueryClient()
  const [editingId, setEditingId] = useState<string | null>(null)

  const me = useQuery({ queryKey: ['me'], queryFn: getMe, staleTime: Infinity })
  const comments = useQuery({ queryKey: ['comments', organizationId, taskId], queryFn: () => getComments(taskId) })

  // A new or edited comment also adds a line to the task's history.
  async function refresh() {
    await queryClient.invalidateQueries({ queryKey: ['comments', organizationId, taskId] })
    await queryClient.invalidateQueries({ queryKey: ['task-history', organizationId, taskId] })
  }

  async function handleAdd(content: string, mentionedUserIds: string[]) {
    await addComment(taskId, content, mentionedUserIds)
    await refresh()
  }

  async function handleEdit(commentId: string, content: string, mentionedUserIds: string[]) {
    await editComment(commentId, content, mentionedUserIds)
    setEditingId(null)
    await refresh()
  }

  return (
    <div className="flex flex-col gap-4">
      {comments.isPending && <p className="text-sm text-zinc-600">Loading comments...</p>}
      {comments.isError && <p role="alert" className="text-sm text-red-700">Could not load the comments.</p>}
      {comments.data?.length === 0 && <p className="text-sm text-zinc-600">No comments yet. Start the conversation.</p>}

      {comments.data && comments.data.length > 0 && (
        <ul className="flex flex-col gap-3">
          {comments.data.map((c) => (
            <li key={c.id} className="rounded-lg border border-zinc-200 bg-zinc-50 p-3">
              <div className="flex flex-wrap items-baseline justify-between gap-2 text-xs text-zinc-600">
                <span>
                  <span className="font-semibold text-zinc-800">{c.authorName}</span>
                  {' · '}
                  {formatDateTime(c.createdAt)}
                  {c.editedAt && <span title={`Edited ${formatDateTime(c.editedAt)}`}> (edited)</span>}
                </span>
                {c.authorId === me.data?.id && editingId !== c.id && (
                  <button type="button" onClick={() => setEditingId(c.id)} aria-label="Edit your comment" className="underline">
                    Edit
                  </button>
                )}
              </div>

              {editingId === c.id ? (
                <div className="mt-2">
                  <CommentComposer
                    members={members}
                    initialText={c.content}
                    initialMentions={c.mentions}
                    submitLabel="Save"
                    onSubmit={(content, ids) => handleEdit(c.id, content, ids)}
                    onCancel={() => setEditingId(null)}
                  />
                </div>
              ) : (
                <p className="mt-1 whitespace-pre-line text-sm">
                  <CommentText content={c.content} mentions={c.mentions} />
                </p>
              )}
            </li>
          ))}
        </ul>
      )}

      {canComment && <CommentComposer members={members} submitLabel="Comment" onSubmit={handleAdd} />}
    </div>
  )
}

// "@" followed by the letters typed so far, right before the cursor.
const MENTION_AT_CURSOR = /@([\p{L}\p{N}._-]*)$/u

interface ComposerProps {
  members: Mention[]
  initialText?: string
  initialMentions?: Mention[]
  submitLabel: string
  onSubmit: (content: string, mentionedUserIds: string[]) => Promise<void>
  onCancel?: () => void
}

function CommentComposer({ members, initialText = '', initialMentions = [], submitLabel, onSubmit, onCancel }: ComposerProps) {
  const id = useId()
  const textareaRef = useRef<HTMLTextAreaElement>(null)
  const [text, setText] = useState(initialText)
  const [picked, setPicked] = useState<Mention[]>(initialMentions)
  const [query, setQuery] = useState<string | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [isSaving, setIsSaving] = useState(false)

  const suggestions =
    query === null ? [] : members.filter((m) => m.displayName.toLowerCase().includes(query.toLowerCase())).slice(0, 5)

  function handleChange(value: string, cursor: number) {
    setText(value)
    const match = MENTION_AT_CURSOR.exec(value.slice(0, cursor))
    setQuery(match ? match[1] : null)
  }

  // Replace "@Al" with "@Ali Hassan " and remember Ali's id.
  function pick(member: Mention) {
    const cursor = textareaRef.current?.selectionStart ?? text.length
    const before = text.slice(0, cursor).replace(MENTION_AT_CURSOR, `@${member.displayName} `)
    setText(before + text.slice(cursor))
    setPicked((current) => (current.some((m) => m.userId === member.userId) ? current : [...current, member]))
    setQuery(null)
    textareaRef.current?.focus()
  }

  async function save() {
    const content = text.trim()
    if (!content) return
    // Only people whose "@Name" is still in the text count as mentioned.
    const mentionedUserIds = picked.filter((m) => content.includes(`@${m.displayName}`)).map((m) => m.userId)

    setError(null)
    setIsSaving(true)
    try {
      await onSubmit(content, mentionedUserIds)
      if (!onCancel) {
        setText('')
        setPicked([])
      }
    } catch (err) {
      setError(err)
    } finally {
      setIsSaving(false)
    }
  }

  return (
    <form
      onSubmit={(e) => {
        e.preventDefault()
        void save()
      }}
      className="flex flex-col gap-2"
    >
      <label htmlFor={`${id}-text`} className="text-sm font-medium">
        {onCancel ? 'Edit comment' : 'Add a comment'}
      </label>
      <textarea
        id={`${id}-text`}
        ref={textareaRef}
        value={text}
        onChange={(e) => handleChange(e.target.value, e.target.selectionStart)}
        rows={3}
        maxLength={4000}
        placeholder="Write a comment. Type @ to mention someone."
        className="rounded-lg border border-zinc-400 bg-white p-3 text-sm"
      />

      {suggestions.length > 0 && (
        <ul aria-label="People you can mention" className="rounded-lg border border-zinc-300 bg-white shadow-sm">
          {suggestions.map((m) => (
            <li key={m.userId}>
              <button type="button" onClick={() => pick(m)} className="w-full px-3 py-2 text-left text-sm hover:bg-zinc-100">
                @{m.displayName}
              </button>
            </li>
          ))}
        </ul>
      )}

      {error != null && (
        <p role="alert" className="text-sm text-red-700">
          {fieldError(error, 'mentionedUserIds') ?? fieldError(error, 'content') ?? errorMessage(error, 'Could not save the comment.')}
        </p>
      )}

      <div className="flex gap-2">
        <button type="submit" disabled={isSaving || !text.trim()}
          className="h-10 rounded-lg bg-zinc-900 px-4 text-sm font-semibold text-white disabled:opacity-60">
          {isSaving ? 'Saving...' : submitLabel}
        </button>
        {onCancel && (
          <button type="button" onClick={onCancel} className="h-10 rounded-lg border border-zinc-400 bg-white px-4 text-sm">
            Cancel
          </button>
        )}
      </div>
    </form>
  )
}

// Shows "@Ali Hassan" in bold blue inside the text.
function CommentText({ content, mentions }: { content: string; mentions: Mention[] }) {
  if (mentions.length === 0) return <>{content}</>
  const names = mentions.map((m) => `@${m.displayName}`)
  const pattern = new RegExp(`(${names.map(escapeRegExp).join('|')})`, 'g')
  return (
    <>
      {content.split(pattern).map((part, i) =>
        names.includes(part) ? (
          <strong key={i} className="font-semibold text-blue-700">{part}</strong>
        ) : (
          <Fragment key={i}>{part}</Fragment>
        ),
      )}
    </>
  )
}

function escapeRegExp(value: string) {
  return value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
}