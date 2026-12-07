import { useState, type FormEvent } from 'react'
import { useNavigate } from 'react-router'
import { useQueryClient } from '@tanstack/react-query'
import { TextField } from '../../components/ui/TextField'
import { ApiError } from '../../services/http'
import { useAuth } from '../auth/authContext'
import { useOrganization } from './organizationContext'
import { createOrganization } from './organizationsApi'

export function ChooseOrganizationPage() {
  const { signOut } = useAuth()
  const { organizations, isLoading, selectOrganization, clearOrganization } = useOrganization()
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const [name, setName] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)

  function choose(id: string) {
    selectOrganization(id)
    navigate('/')
  }

  async function handleCreate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setIsSubmitting(true)
    try {
      const organization = await createOrganization(name)
      await queryClient.invalidateQueries({ queryKey: ['my-organizations'] })
      choose(organization.id)
    } catch (err) {
      if (err instanceof ApiError) setError(err.problem?.errors?.name?.[0] ?? err.problem?.title ?? 'Could not create the organization.')
      else setError('Cannot reach the server.')
    } finally {
      setIsSubmitting(false)
    }
  }

  async function handleSignOut() {
    clearOrganization()
    await signOut()
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-zinc-100 p-6 text-zinc-800">
      <div className="flex w-full max-w-md flex-col gap-5 rounded-xl border border-zinc-300 bg-white p-8">
        <h1 className="text-2xl font-semibold">Choose an organization</h1>

        {isLoading && <p className="text-zinc-600">Loading your organizations…</p>}
        {!isLoading && organizations.length === 0 && (
          <p className="text-zinc-600">You are not a member of any organization yet. Create one below, or open an invitation link.</p>
        )}

        <div className="flex flex-col gap-2">
          {organizations.map((organization) => (
            <button
              key={organization.id}
              type="button"
              onClick={() => choose(organization.id)}
              className="flex min-h-14 items-center justify-between rounded-lg border border-zinc-300 px-4 text-left hover:bg-zinc-50"
            >
              <span className="font-semibold">{organization.name}</span>
              <span className="text-sm text-zinc-600">{organization.role}</span>
            </button>
          ))}
        </div>

        <form onSubmit={handleCreate} className="flex flex-col gap-3 border-t border-zinc-200 pt-5">
          <TextField id="org-name" label="Create a new organization" placeholder="Company name" required
            value={name} onChange={(e) => setName(e.target.value)} />
          {error && <p role="alert" className="text-sm text-red-700">{error}</p>}
          <button type="submit" disabled={isSubmitting}
            className="h-11 rounded-lg bg-zinc-800 font-semibold text-white disabled:opacity-60">
            {isSubmitting ? 'Creating…' : 'Create organization'}
          </button>
        </form>

        <button type="button" onClick={() => void handleSignOut()} className="self-start text-sm text-zinc-600 underline">
          Sign out
        </button>
      </div>
    </main>
  )
}