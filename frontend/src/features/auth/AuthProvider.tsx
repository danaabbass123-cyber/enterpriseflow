import type { ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { AuthContext } from './authContext'
import { getMe, hasAccessToken, login, logout, refreshAccessToken } from './authApi'

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()

  const { data: user, isPending } = useQuery({
    queryKey: ['me'],
    queryFn: async () => {
      if (!hasAccessToken() && !(await refreshAccessToken())) return null
      return getMe()
    },
    retry: false,
    staleTime: Infinity,
  })

  async function signIn(email: string, password: string) {
    await login(email, password)
    await queryClient.invalidateQueries({ queryKey: ['me'] })
  }

  async function signOut() {
    await logout()
    queryClient.removeQueries({ predicate: (query) => query.queryKey[0] !== 'me' })
    queryClient.setQueryData(['me'], null)
  }

  return (
    <AuthContext.Provider value={{ user: user ?? null, isLoading: isPending, signIn, signOut }}>
      {children}
    </AuthContext.Provider>
  )
}