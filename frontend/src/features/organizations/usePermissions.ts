import { useQuery } from '@tanstack/react-query'
import { useOrganization } from './organizationContext'
import { getMyPermissions } from './organizationsApi'

// "Can I do X in the active organization?" Used ONLY to show or hide buttons.
// The API always checks again: hiding a button is not security.
export function usePermissions() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''

  const { data } = useQuery({
    queryKey: ['permissions', organizationId],
    queryFn: getMyPermissions,
    enabled: organizationId !== '',
  })

  return {
    can: (permission: string) => data?.permissions.includes(permission) ?? false,
  }
}