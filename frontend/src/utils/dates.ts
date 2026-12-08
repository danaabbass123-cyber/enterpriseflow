// Dates from the API look like "2026-12-20" (a day, no time).

export function formatDate(value: string | null): string {
  if (!value) return '—'
  const [year, month, day] = value.split('-').map(Number)
  return new Date(year, month - 1, day).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}

export function todayAsIsoDate(): string {
  const now = new Date()
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}-${String(now.getDate()).padStart(2, '0')}`
}

export function isOverdue(dueDate: string | null, status: string): boolean {
  return dueDate !== null && status !== 'Completed' && dueDate < todayAsIsoDate()
}