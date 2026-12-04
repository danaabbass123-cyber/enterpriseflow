import { apiFetch, hasAccessToken, refreshAccessToken, setAccessToken } from '../../services/http'

export interface CurrentUser {
  id: string
  email: string
  name: string
}

interface TokenResponse {
  accessToken: string
  expiresAt: string
}

export async function login(email: string, password: string) {
  const result = await apiFetch<TokenResponse>('/api/auth/login', {
    method: 'POST',
    body: JSON.stringify({ email, password }),
  })
  setAccessToken(result.accessToken)
}

export async function register(email: string, password: string, displayName: string) {
  await apiFetch('/api/auth/register', {
    method: 'POST',
    body: JSON.stringify({ email, password, displayName }),
  })
}

export async function logout() {
  try {
    await apiFetch<void>('/api/auth/logout', { method: 'POST' })
  } finally {
    setAccessToken(null)
  }
}

export function getMe() {
  return apiFetch<CurrentUser>('/api/me')
}

export { hasAccessToken, refreshAccessToken }