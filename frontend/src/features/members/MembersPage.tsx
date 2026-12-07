import { useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { TextField } from '../../components/ui/TextField'
import { ApiError } from '../../services/http'
import { useOrganization } from '../organizations/organizationContext'
import {
  getMembers,
  getMyPermissions,
  inviteMember,
  MEMBER_ROLE_ID,
  ROLE_OPTIONS,
  type InvitationCreated,
} from '../organizations/organizationsApi'

export function MembersPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''

  const members = useQuery({ queryKey: ['members', organizationId], queryFn: getMembers })
  const permissions = useQuery({ queryKey: ['permissions', organizationId], queryFn: getMyPermissions })
  const canInvite = permissions.data?.permissions.includes('members.invite') ?? false

  const [email, setEmail] = useState('')
  const [roleId, setRoleId] = useState(MEMBER_ROLE_ID)
  const [invitation, setInvitation] = useState<InvitationCreated | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleInvite(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setInvitation(null)
    setIsSubmitting(true)
    try {
      setInvitation(await inviteMember(organizationId, email, roleId))
      setEmail('')
    } catch (err) {
      if (err instanceof ApiError) setError(err.problem?.errors?.email?.[0] ?? err.problem?.title ?? 'Could not send the invitation.')
      else setError('Cannot reach the server.')
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-6">
      <h1 className="text-2xl font-semibold">Members of {activeOrganization?.name}</h1>

      {members.isPending && <p className="text-zinc-600">Loading members…</p>}
      {members.isError && <p role="alert" className="text-red-700">Could not load the members.</p>}
      {members.data && (
        <div className="overflow-x-auto rounded-xl border border-zinc-300 bg-white">
          <table className="w-full min-w-[520px] text-left text-sm">
            <thead className="border-b border-zinc-300 text-zinc-600">
              <tr>
                <th scope="col" className="px-4 py-3 font-semibold">Name</th>
                <th scope="col" className="px-4 py-3 font-semibold">Email</th>
                <th scope="col" className="px-4 py-3 font-semibold">Role</th>
              </tr>
            </thead>
            <tbody>
              {members.data.map((member) => (
                <tr key={member.memberId} className="border-b border-zinc-200 last:border-0">
                  <td className="px-4 py-3 font-medium">{member.displayName}</td>
                  <td className="px-4 py-3">{member.email}</td>
                  <td className="px-4 py-3">{member.role}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {canInvite && (
        <section aria-labelledby="invite-title" className="flex flex-col gap-3 rounded-xl border border-zinc-300 bg-white p-5">
          <h2 id="invite-title" className="text-lg font-semibold">Invite someone</h2>
          <form onSubmit={handleInvite} className="flex flex-col gap-3">
            <TextField id="invite-email" label="Email" type="email" required
              value={email} onChange={(e) => setEmail(e.target.value)} />
            <div className="flex flex-col gap-1.5">
              <label htmlFor="invite-role" className="text-sm font-medium">Role</label>
              <select id="invite-role" value={roleId} onChange={(e) => setRoleId(e.target.value)}
                className="h-11 rounded-lg border border-zinc-400 bg-white px-2">
                {ROLE_OPTIONS.map((role) => (
                  <option key={role.id} value={role.id}>{role.name}</option>
                ))}
              </select>
            </div>
            {error && <p role="alert" className="text-sm text-red-700">{error}</p>}
            <button type="submit" disabled={isSubmitting}
              className="h-11 self-start rounded-lg bg-zinc-800 px-5 font-semibold text-white disabled:opacity-60">
              {isSubmitting ? 'Inviting…' : 'Send invitation'}
            </button>
          </form>

          {invitation && (
            <div role="status" className="rounded-lg border border-zinc-300 bg-zinc-50 p-3 text-sm">
              <p>Invitation created for <strong>{invitation.email}</strong>.</p>
              <p className="mt-1">Until emails are added (Day 11), share this link with them:</p>
              <p className="mt-1 break-all font-mono text-xs">{`${window.location.origin}/invites/${invitation.token}`}</p>
            </div>
          )}
        </section>
      )}
    </div>
  )
}
