import { createContext, useContext } from 'react'
import type { MyOrganization } from './organizationsApi'

export interface OrganizationContextValue {
  organizations: MyOrganization[]
  activeOrganization: MyOrganization | null
  isLoading: boolean
  selectOrganization: (id: string) => void
  clearOrganization: () => void
}

export const OrganizationContext = createContext<OrganizationContextValue | null>(null)

export function useOrganization(): OrganizationContextValue {
  const context = useContext(OrganizationContext)
  if (!context) throw new Error('useOrganization must be used inside OrganizationProvider')
  return context
}