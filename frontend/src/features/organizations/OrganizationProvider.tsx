import { useState, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { getActiveOrganizationId, setActiveOrganizationId } from '../../services/http'
import { useAuth } from '../auth/authContext'
import { OrganizationContext } from './organizationContext'
import { getMyOrganizations } from './organizationsApi'

export function OrganizationProvider({ children }: { children: ReactNode }) {
  const { user } = useAuth()
  const queryClient = useQueryClient()
  const [activeId, setActiveId] = useState<string | null>(getActiveOrganizationId())

  const { data: organizations = [], isPending } = useQuery({
    queryKey: ['my-organizations'],
    queryFn: getMyOrganizations,
    enabled: user !== null,
  })

  // A stored ID only counts if it is really one of MY organizations.
  const activeOrganization = organizations.find((o) => o.id === activeId) ?? null

  function selectOrganization(id: string) {
    setActiveOrganizationId(id)
    setActiveId(id)
    // Concept 1 in the browser: never show cached data from the previous organization.
    queryClient.removeQueries({
      predicate: (query) => !['me', 'my-organizations'].includes(String(query.queryKey[0])),
    })
  }

  function clearOrganization() {
    setActiveOrganizationId(null)
    setActiveId(null)
  }

  return (
    <OrganizationContext.Provider
      value={{
        organizations,
        activeOrganization,
        isLoading: user !== null && isPending,
        selectOrganization,
        clearOrganization,
      }}
    >
      {children}
    </OrganizationContext.Provider>
  )
}