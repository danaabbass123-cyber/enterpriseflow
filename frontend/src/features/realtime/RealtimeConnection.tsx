import { useEffect } from 'react'
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { useQueryClient } from '@tanstack/react-query'
import { getAccessToken, refreshAccessToken } from '../../services/http'
import { useOrganization } from '../organizations/organizationContext'

interface ChangedEvent {
  kind: 'task' | 'comment' | 'request' | 'notification'
  id: string
  parentId: string | null
}

// ONE live connection to the hub for the active organization.
// A push only says "this changed": we mark the matching cached data as out of date,
// and TanStack Query re-fetches it through the normal API (with every check).
export function RealtimeConnection() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id
  const queryClient = useQueryClient()

  useEffect(() => {
    if (!organizationId) return

    const connection = new HubConnectionBuilder()
      .withUrl(`/hubs/notifications?organizationId=${organizationId}`, {
        // A WebSocket cannot carry the Authorization header, so the token goes in the URL (Part 3).
        // Connecting happens rarely, so always use a fresh token.
        accessTokenFactory: async () => {
          await refreshAccessToken()
          return getAccessToken() ?? ''
        },
      })
      .withAutomaticReconnect() // network blip? try again by itself
      .configureLogging(LogLevel.Warning)
      .build()

    connection.on('changed', (event: ChangedEvent) => {
      const refresh = (...keys: unknown[][]) =>
        keys.forEach((queryKey) => void queryClient.invalidateQueries({ queryKey }))

      switch (event.kind) {
        case 'notification':
          refresh(['notifications', organizationId])
          break
        case 'task':
                   refresh(['tasks', organizationId, event.parentId], ['my-tasks', organizationId], ['task-history', organizationId, event.id], ['report', organizationId])
          break
        case 'comment':
          refresh(['comments', organizationId, event.id], ['task-history', organizationId, event.id])
          break
        case 'request':
                   refresh(['request', organizationId, event.id], ['my-requests', organizationId], ['approvals', organizationId], ['report', organizationId])
          break
      }
    })

    let stopped = false
    connection.start().catch((error: unknown) => {
      // Not fatal: pages still load and refresh normally, just not instantly.
      if (!stopped) console.warn('Live updates are unavailable right now.', error)
    })

    // Switching organization (or leaving) closes this connection; the effect opens a new one.
    return () => {
      stopped = true
      void connection.stop()
    }
  }, [organizationId, queryClient])

  return null // nothing to show: it only listens
}