import { useState } from 'react'
import { useNavigate } from 'react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useOrganization } from '../organizations/organizationContext'
import { formatDateTime } from '../tasks/commentsApi'
import { describeNotification, getNotifications, markAllRead, markRead, type AppNotification } from './notificationsApi'

export function NotificationBell() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const queryClient = useQueryClient()
  const navigate = useNavigate()
  const [isOpen, setIsOpen] = useState(false)
  const notificationsKey = ['notifications', organizationId]

  const notifications = useQuery({ queryKey: notificationsKey, queryFn: getNotifications, enabled: organizationId !== '' })
  const unread = notifications.data?.unreadCount ?? 0

  async function open(notification: AppNotification) {
    setIsOpen(false)
    if (!notification.readAt) {
      try {
        await markRead(notification.id)
      } catch {
        // Not being able to mark it read must not stop the person from opening it.
      }
      await queryClient.invalidateQueries({ queryKey: notificationsKey })
    }
    navigate(notification.link)
  }

  async function readAll() {
    await markAllRead()
    await queryClient.invalidateQueries({ queryKey: notificationsKey })
  }

  return (
    <div className="relative mb-3" onKeyDown={(e) => { if (e.key === 'Escape') setIsOpen(false) }}>
      <button
        type="button"
        onClick={() => setIsOpen((current) => !current)}
        aria-expanded={isOpen}
        aria-controls="notification-panel"
        className="flex h-10 w-full items-center justify-between rounded-lg border border-zinc-300 bg-white px-3 text-sm"
      >
        <span><span aria-hidden="true">🔔</span> Notifications</span>
        {unread > 0 && (
          <span className="rounded-full bg-red-600 px-2 text-xs font-semibold text-white">
            {unread}<span className="sr-only"> unread</span>
          </span>
        )}
      </button>

      {isOpen && (
        <>
          {/* An invisible layer over the whole page: clicking anywhere outside the list closes it. */}
          <button
            type="button"
            aria-label="Close notifications"
            tabIndex={-1}
            onClick={() => setIsOpen(false)}
            className="fixed inset-0 z-30 cursor-default"
          />

          <div
            id="notification-panel"
            className="absolute left-0 right-0 top-full z-40 mt-2 flex max-h-96 flex-col overflow-y-auto rounded-lg border border-zinc-300 bg-white shadow-lg sm:w-80"
          >
            <div className="flex items-center justify-between gap-2 border-b border-zinc-200 px-3 py-2 text-xs">
              <span className="font-semibold">Notifications</span>
              <div className="flex items-center gap-3">
                {unread > 0 && (
                  <button type="button" onClick={() => void readAll()} className="underline">Mark all as read</button>
                )}
                <button
                  type="button"
                  onClick={() => setIsOpen(false)}
                  aria-label="Close notifications"
                  className="flex h-7 w-7 items-center justify-center rounded-md text-base hover:bg-zinc-100"
                >
                  ×
                </button>
              </div>
            </div>

            {notifications.isPending && <p className="p-3 text-sm text-zinc-600">Loading...</p>}
            {notifications.data?.items.length === 0 && <p className="p-3 text-sm text-zinc-600">Nothing yet.</p>}

            <ul>
              {notifications.data?.items.map((n) => (
                <li key={n.id}>
                  <button
                    type="button"
                    onClick={() => void open(n)}
                    className={`flex w-full flex-col gap-0.5 border-b border-zinc-100 px-3 py-2 text-left text-sm hover:bg-zinc-50 ${
                      n.readAt ? 'text-zinc-600' : 'bg-blue-50 font-medium text-zinc-900'
                    }`}
                  >
                    <span>{describeNotification(n)}</span>
                    <span className="text-xs font-normal text-zinc-500">
                      {formatDateTime(n.createdAt)}{!n.readAt && ' · new'}
                    </span>
                  </button>
                </li>
              ))}
            </ul>
          </div>
        </>
      )}
    </div>
  )
}