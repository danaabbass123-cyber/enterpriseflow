import { useState } from 'react'
import { keepPreviousData, useQuery } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import { useOrganization } from '../organizations/organizationContext'
import { getMembers, ROLE_OPTIONS } from '../organizations/organizationsApi'
import { formatDateTime } from '../tasks/commentsApi'
import { getAuditLog, type AuditEntry } from './auditApi'

const PAGE_SIZE = 25

const ENTITY_LABELS: Record<string, string> = {
  Organization: 'organization',
  OrganizationMember: 'member',
  Invitation: 'invitation',
}

const VERB_LABELS: Record<string, string> = { Created: 'created', Updated: 'updated', Deleted: 'deleted' }

const ROLE_NAMES: Record<string, string> = Object.fromEntries([
  ['00000000-0000-0000-0000-000000000001', 'Owner'],
  ...ROLE_OPTIONS.map((r) => [r.id, r.name]),
])

// Technical fields nobody needs to read in the log.
const HIDDEN_FIELDS = ['organizationid', 'userid', 'invitedbyid', 'createdat', 'joinedat']

export function AuditLogPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const [page, setPage] = useState(1)

  const log = useQuery({
    queryKey: ['audit-log', organizationId, page],
    queryFn: () => getAuditLog(page, PAGE_SIZE),
    placeholderData: keepPreviousData,
    retry: false,
  })
  const members = useQuery({ queryKey: ['members', organizationId], queryFn: getMembers })

  // "member Ali" instead of a member id.
  function target(entry: AuditEntry): string {
    const member = members.data?.find((m) => m.memberId === entry.entityId)
    const label = ENTITY_LABELS[entry.entityType] ?? entry.entityType
    return member ? `${label} ${member.displayName}` : label
  }

  if (log.isPending) return <p className="text-zinc-600">Loading the audit log...</p>

  if (log.isError) {
    const forbidden = log.error instanceof ApiError && log.error.status === 403
    return (
      <p role="alert" className="text-red-700">
        {forbidden ? 'You do not have access to the audit log.' : 'Could not load the audit log.'}
      </p>
    )
  }

  const { items, totalCount } = log.data
  const pageCount = Math.max(1, Math.ceil(totalCount / PAGE_SIZE))

  return (
    <div className="flex flex-col gap-5">
      <div>
        <h1 className="text-2xl font-semibold">Audit log</h1>
        <p className="mt-1 text-sm text-zinc-600">
          Who did what in {activeOrganization?.name}. Entries cannot be edited or deleted.
        </p>
      </div>

      {items.length === 0 ? (
        <p className="rounded-xl border border-zinc-300 bg-white p-5 text-zinc-600">Nothing recorded yet.</p>
      ) : (
        <div className="overflow-x-auto rounded-xl border border-zinc-300 bg-white">
          <table className="w-full text-left text-sm">
            <caption className="sr-only">Audit log entries, newest first</caption>
            <thead className="border-b border-zinc-300 bg-zinc-50 text-xs text-zinc-600">
              <tr>
                <th scope="col" className="p-3">When</th>
                <th scope="col" className="p-3">Who</th>
                <th scope="col" className="p-3">What</th>
                <th scope="col" className="p-3">Details</th>
              </tr>
            </thead>
            <tbody>
              {items.map((entry) => {
                const verb = entry.action.split('.')[1] ?? ''
                return (
                  <tr key={entry.id} className="border-b border-zinc-200 align-top last:border-0">
                    <td className="whitespace-nowrap p-3 text-zinc-600">{formatDateTime(entry.createdAt)}</td>
                    <td className="p-3 font-medium">{entry.userName ?? 'System'}</td>
                    <td className="p-3">{VERB_LABELS[verb] ?? verb} {target(entry)}</td>
                    <td className="p-3">
                      <ul className="flex flex-col gap-0.5">
                        {describeChanges(entry.changes).map((line) => <li key={line}>{line}</li>)}
                      </ul>
                    </td>
                  </tr>
                )
              })}
            </tbody>
          </table>
        </div>
      )}

      <div className="flex items-center gap-3 text-sm">
        <button type="button" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}
          className="h-10 rounded-lg border border-zinc-400 bg-white px-4 disabled:opacity-50">Previous</button>
        <span>Page {page} of {pageCount}{log.isFetching && ' (updating...)'}</span>
        <button type="button" disabled={page >= pageCount} onClick={() => setPage((p) => p + 1)}
          className="h-10 rounded-lg border border-zinc-400 bg-white px-4 disabled:opacity-50">Next</button>
      </div>
    </div>
  )
}

// {"RoleId":{"old":"...04","new":"...03"}}  ->  "Role: Member -> Project manager"
function describeChanges(changes: Record<string, unknown>): string[] {
  return Object.entries(changes)
    .filter(([key]) => !HIDDEN_FIELDS.includes(key.toLowerCase()))
    .flatMap(([key, value]) => {
      if (isOldNew(value)) return [`${label(key)}: ${readable(key, value.old)} → ${readable(key, value.new)}`]
      if (value === null || value === undefined) return []
      return [`${label(key)}: ${readable(key, value)}`]
    })
}

function isOldNew(value: unknown): value is { old: unknown; new: unknown } {
  return typeof value === 'object' && value !== null && 'old' in value && 'new' in value
}

function label(key: string): string {
  const name = key.replace(/Id$/, '')
  return name.replace(/([a-z])([A-Z])/g, '$1 $2') // "ExpiresAt" -> "Expires At"
}

function readable(key: string, value: unknown): string {
  if (value === null || value === undefined || value === '') return 'empty'
  const text = String(value)
  if (key.toLowerCase() === 'roleid') return ROLE_NAMES[text] ?? text
  if (/^\d{4}-\d{2}-\d{2}T/.test(text)) return formatDateTime(text)
  return text
}