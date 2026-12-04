import { useState, type FormEvent } from 'react'
import { Link, Navigate, useNavigate } from 'react-router'
import { TextField } from '../../components/ui/TextField'
import { ApiError } from '../../services/http'
import { useAuth } from './authContext'

export function SignInPage() {
  const { user, signIn } = useAuth()
  const navigate = useNavigate()
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)

  if (user) return <Navigate to="/" replace />

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setIsSubmitting(true)
    try {
      await signIn(email, password)
      navigate('/')
    } catch (err) {
      if (err instanceof ApiError && err.status === 429)
        setError(err.problem?.title ?? 'Too many attempts. Wait a minute and try again.')
      else if (err instanceof ApiError) setError(err.problem?.title ?? 'Sign-in failed.')
      else setError('Cannot reach the server.')
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-zinc-100 p-6 text-zinc-800">
      <form
        onSubmit={handleSubmit}
        className="flex w-full max-w-sm flex-col gap-4 rounded-xl border border-zinc-300 bg-white p-8"
      >
        <p className="text-lg font-bold">EnterpriseFlow</p>
        <h1 className="text-2xl font-semibold">Sign in</h1>
        {error && (
          <p role="alert" className="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">
            {error}
          </p>
        )}
        <TextField id="email" label="Email" type="email" autoComplete="email" required
          value={email} onChange={(e) => setEmail(e.target.value)} />
        <TextField id="password" label="Password" type="password" autoComplete="current-password" required
          value={password} onChange={(e) => setPassword(e.target.value)} />
        <button type="submit" disabled={isSubmitting}
          className="h-11 rounded-lg bg-zinc-800 font-semibold text-white disabled:opacity-60">
          {isSubmitting ? 'Signing in…' : 'Sign in'}
        </button>
        <p className="text-sm text-zinc-600">
          No account? <Link to="/sign-up" className="underline">Create one</Link>
        </p>
      </form>
    </main>
  )
}