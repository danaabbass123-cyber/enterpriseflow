import { tenantFetch } from '../../services/http'

export type NotificationType =
  | 'TaskAssigned'
  | 'Mentioned'
  | 'RequestAwaitingDecision'
  | 'RequestReturned'
  | 'RequestApproved'
  | 'RequestRejected'

export interface AppNotification {
  id: string
  type: NotificationType
  subject: string
  link: string
  actorName: string | null
  createdAt: string
  readAt: string | null
}

export interface NotificationList {
  unreadCount: number
  items: AppNotification[]
}

export const getNotifications = () => tenantFetch<NotificationList>('/api/notifications')

export const markRead = (id: string) => tenantFetch<void>(`/api/notifications/${id}/read`, { method: 'POST' })

export const markAllRead = () => tenantFetch<void>('/api/notifications/read-all', { method: 'POST' })

// The API stores facts (type, subject, actor); the UI turns them into a sentence.
export function describeNotification(n: AppNotification): string {
  const actor = n.actorName ?? 'Someone'
  switch (n.type) {
    case 'TaskAssigned':
      return `${actor} assigned you “${n.subject}”`
    case 'Mentioned':
      return `${actor} mentioned you on “${n.subject}”`
    case 'RequestAwaitingDecision':
      return `${actor} sent you a request to decide: ${n.subject}`
    case 'RequestReturned':
      return `${actor} returned your request for changes: ${n.subject}`
    case 'RequestApproved':
      return `Your request was approved: ${n.subject}`
    case 'RequestRejected':
      return `Your request was rejected: ${n.subject}`
  }
}