import { useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router'
import { TextField } from '../../components/ui/TextField'
import { ApiError } from '../../services/http'
import { register } from './authApi'
import { useAuth } from './authContext'

export function SignUpPage() {
  const { signIn } = useAuth()
  const navigate = useNavigate()
  const [email, setEmail] = useState('')
  const [displayName, setDisplayName] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [fieldErrors, setFieldErrors] = useState<Record<string, string[]>>({})
  const [isSubmitting, setIsSubmitting] = useState(false)

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setError(null)
    setFieldErrors({})
    setIsSubmitting(true)
    try {
      await register(email, password, displayName)
      await signIn(email, password)
      navigate('/')
    } catch (err) {
      if (err instanceof ApiError) {
        setFieldErrors(err.problem?.errors ?? {})
        setError(err.problem?.title ?? 'Registration failed.')
      } else {
        setError('Cannot reach the server.')
      }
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
        <h1 className="text-2xl font-semibold">Create an account</h1>
        {error && (
          <p role="alert" className="rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">
            {error}
          </p>
        )}
        <TextField id="displayName" label="Your name" autoComplete="name" required
          value={displayName} onChange={(e) => setDisplayName(e.target.value)}
          error={fieldErrors.displayName?.[0]} />
        <TextField id="email" label="Email" type="email" autoComplete="email" required
          value={email} onChange={(e) => setEmail(e.target.value)}
          error={fieldErrors.email?.[0]} />
        <TextField id="password" label="Password" type="password" autoComplete="new-password" required
          value={password} onChange={(e) => setPassword(e.target.value)}
          error={fieldErrors.password?.[0]} />
        <button type="submit" disabled={isSubmitting}
          className="h-11 rounded-lg bg-zinc-800 font-semibold text-white disabled:opacity-60">
          {isSubmitting ? 'Creating…' : 'Create account'}
        </button>
        <p className="text-sm text-zinc-600">
          Already have an account? <Link to="/sign-in" className="underline">Sign in</Link>
        </p>
      </form>
    </main>
  )
}