import { useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useOrganization } from '../organizations/organizationContext'
import { getMembers } from '../organizations/organizationsApi'
import { usePermissions } from '../organizations/usePermissions'
import { formatDateTime } from '../tasks/commentsApi'
import { errorMessage, fieldError } from '../tasks/tasksApi'
import { APPROVER_ROLES, getManagers, getWorkflow, publishWorkflow, setManager } from './requestsApi'

export function ApprovalSettingsPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const queryClient = useQueryClient()

  const [rowError, setRowError] = useState<{ memberId: string; message: string } | null>(null)
  const [hrChoice, setHrChoice] = useState<string | null>(null) // null = not changed yet
  const [publishError, setPublishError] = useState<string | null>(null)
  const [publishedMessage, setPublishedMessage] = useState<string | null>(null)
  const [isPublishing, setIsPublishing] = useState(false)

  const members = useQuery({ queryKey: ['members', organizationId], queryFn: getMembers })
  const managers = useQuery({ queryKey: ['managers', organizationId], queryFn: getManagers })
  const workflow = useQuery({ queryKey: ['workflow', organizationId], queryFn: getWorkflow })

  const memberList = members.data ?? []
  const approvers = memberList.filter((m) => APPROVER_ROLES.includes(m.role))
  const managerOf = new Map((managers.data ?? []).map((m) => [m.memberId, m.managerUserId]))
  const canManageMembers = can('members.manage')
  const canManageWorkflow = can('workflows.manage')
  const selectedHr = hrChoice ?? workflow.data?.hrApproverId ?? ''

  async function changeManager(memberId: string, managerUserId: string) {
    setRowError(null)
    try {
      await setManager(memberId, managerUserId || null)
      await queryClient.invalidateQueries({ queryKey: ['managers', organizationId] })
    } catch (err) {
      setRowError({ memberId, message: fieldError(err, 'managerUserId') ?? errorMessage(err, 'Could not change the manager.') })
    }
  }

  async function publish() {
    setPublishError(null)
    setPublishedMessage(null)
    setIsPublishing(true)
    try {
      const published = await publishWorkflow(selectedHr || null)
      await queryClient.invalidateQueries({ queryKey: ['workflow', organizationId] })
      setHrChoice(null)
      setPublishedMessage(`Version ${published.version} published. Requests already in progress keep their version.`)
    } catch (err) {
      setPublishError(fieldError(err, 'hrApproverId') ?? errorMessage(err, 'Could not publish the workflow.'))
    } finally {
      setIsPublishing(false)
    }
  }

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Approval settings</h1>

      <section aria-labelledby="managers-title" className="rounded-xl border border-zinc-300 bg-white p-5">
        <h2 id="managers-title" className="text-lg font-semibold">Step 1: each person's manager</h2>
        <p className="mb-4 mt-1 text-sm text-zinc-600">The manager makes the first decision. Only people who can approve requests appear in the list.</p>

        {members.isPending || managers.isPending ? (
          <p className="text-zinc-600">Loading...</p>
        ) : (
          <table className="w-full text-left text-sm">
            <thead className="border-b border-zinc-300 text-xs text-zinc-600">
              <tr><th scope="col" className="py-2">Person</th><th scope="col" className="py-2">Role</th><th scope="col" className="py-2">Manager</th></tr>
            </thead>
            <tbody>
              {memberList.map((m) => (
                <tr key={m.memberId} className="border-b border-zinc-200 align-top last:border-0">
                  <td className="py-2 font-medium">{m.displayName}</td>
                  <td className="py-2 text-zinc-600">{m.role}</td>
                  <td className="py-2">
                    <label htmlFor={`manager-${m.memberId}`} className="sr-only">Manager of {m.displayName}</label>
                    <select id={`manager-${m.memberId}`} value={managerOf.get(m.memberId) ?? ''} disabled={!canManageMembers}
                      onChange={(e) => void changeManager(m.memberId, e.target.value)}
                      className="h-10 rounded-lg border border-zinc-400 bg-white px-2 disabled:bg-zinc-100">
                      <option value="">No manager</option>
                      {approvers.filter((a) => a.userId !== m.userId).map((a) => (
                        <option key={a.userId} value={a.userId}>{a.displayName}</option>
                      ))}
                    </select>
                    {rowError?.memberId === m.memberId && <p role="alert" className="mt-1 text-red-700">{rowError.message}</p>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      <section aria-labelledby="hr-title" className="flex flex-col gap-3 rounded-xl border border-zinc-300 bg-white p-5">
        <h2 id="hr-title" className="text-lg font-semibold">Step 2: the HR decision</h2>
        <p className="text-sm text-zinc-600">
          {workflow.data && workflow.data.version > 0
            ? `Current: version ${workflow.data.version}, HR approver: ${workflow.data.hrApproverName ?? "the organization's Owner"}${workflow.data.publishedAt ? ` (published ${formatDateTime(workflow.data.publishedAt)})` : ''}.`
            : "Nothing published yet: the organization's Owner gives the HR decision."}
        </p>

        <label htmlFor="hr-approver" className="text-sm font-medium">HR approver</label>
        <select id="hr-approver" value={selectedHr} disabled={!canManageWorkflow} onChange={(e) => setHrChoice(e.target.value)}
          className="h-11 rounded-lg border border-zinc-400 bg-white px-3 disabled:bg-zinc-100">
          <option value="">The organization's Owner (default)</option>
          {approvers.map((a) => <option key={a.userId} value={a.userId}>{a.displayName} ({a.role})</option>)}
        </select>

        {canManageWorkflow && (
          <button type="button" disabled={isPublishing} onClick={() => void publish()}
            className="h-11 w-fit rounded-lg bg-zinc-900 px-4 font-semibold text-white disabled:opacity-60">
            {isPublishing ? 'Publishing...' : 'Publish as a new version'}
          </button>
        )}
        {publishError && <p role="alert" className="text-sm text-red-700">{publishError}</p>}
        {publishedMessage && <p role="status" className="text-sm text-green-800">{publishedMessage}</p>}
      </section>
    </div>
  )
}