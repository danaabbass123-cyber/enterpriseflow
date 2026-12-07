import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import { useOrganization } from './organizationContext'
import { acceptInvitation } from './organizationsApi'

export function AcceptInvitePage() {
  const { token = '' } = useParams()
  const { selectOrganization } = useOrganization()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const [error, setError] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleAccept() {
    setError(null)
    setIsSubmitting(true)
    try {
      const result = await acceptInvitation(token)
      await queryClient.invalidateQueries({ queryKey: ['my-organizations'] })
      selectOrganization(result.organizationId)
      navigate('/')
    } catch (err) {
      setError(err instanceof ApiError ? (err.problem?.title ?? 'Could not accept the invitation.') : 'Cannot reach the server.')
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-zinc-100 p-6 text-zinc-800">
      <div className="flex w-full max-w-md flex-col gap-4 rounded-xl border border-zinc-300 bg-white p-8">
        <h1 className="text-2xl font-semibold">You have been invited</h1>
        <p className="text-zinc-600">Accept to join the organization with the role chosen by the person who invited you.</p>
        {error && (
          <p role="alert" className="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">{error}</p>
        )}
        <button type="button" onClick={() => void handleAccept()} disabled={isSubmitting}
          className="h-11 rounded-lg bg-zinc-800 font-semibold text-white disabled:opacity-60">
          {isSubmitting ? 'Joining…' : 'Accept invitation'}
        </button>
        <Link to="/organizations" className="text-sm text-zinc-600 underline">Back to my organizations</Link>
      </div>
    </main>
  )
}