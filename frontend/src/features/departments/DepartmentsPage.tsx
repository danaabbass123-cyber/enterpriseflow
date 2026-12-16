import { useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useOrganization } from '../organizations/organizationContext'
import { usePermissions } from '../organizations/usePermissions'
import {
  assignDepartment, createDepartment, deleteDepartment, departmentTree, getDepartments,
  getMemberDepartments, getMemberList, memberName, problemMessage, updateDepartment, type TreeRow,
} from './departmentsApi'

export function DepartmentsPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const queryClient = useQueryClient()
  const canEditDepartments = can('org.manage')
  const canAssign = can('members.manage')

  const departments = useQuery({ queryKey: ['departments', organizationId], queryFn: getDepartments })
  const assignments = useQuery({ queryKey: ['member-departments', organizationId], queryFn: getMemberDepartments })
  const members = useQuery({ queryKey: ['members', organizationId, 'summary'], queryFn: getMemberList })

  const [name, setName] = useState('')
  const [parentId, setParentId] = useState('')
  const [createError, setCreateError] = useState<string | null>(null)
  const [editingId, setEditingId] = useState<string | null>(null)
  const [editName, setEditName] = useState('')
  const [editParentId, setEditParentId] = useState('')
  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null)
  const [rowError, setRowError] = useState<string | null>(null)
  const [assignError, setAssignError] = useState<string | null>(null)

  const tree = departmentTree(departments.data ?? [])

  // Departments also change the dashboard (filters, workload by team): refresh it too.
  async function refreshAll() {
    await Promise.all([
      queryClient.invalidateQueries({ queryKey: ['departments', organizationId] }),
      queryClient.invalidateQueries({ queryKey: ['member-departments', organizationId] }),
      queryClient.invalidateQueries({ queryKey: ['report', organizationId] }),
    ])
  }

  async function handleCreate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setCreateError(null)
    try {
      await createDepartment({ name, parentDepartmentId: parentId || null })
      setName('')
      setParentId('')
      await refreshAll()
    } catch (err) {
      setCreateError(problemMessage(err, 'Could not create the department.'))
    }
  }

  function startEdit(row: TreeRow) {
    setRowError(null)
    setConfirmDeleteId(null)
    setEditingId(row.department.id)
    setEditName(row.department.name)
    setEditParentId(row.department.parentDepartmentId ?? '')
  }

  async function handleSave(id: string) {
    setRowError(null)
    try {
      await updateDepartment(id, { name: editName, parentDepartmentId: editParentId || null })
      setEditingId(null)
      await refreshAll()
    } catch (err) {
      setRowError(problemMessage(err, 'Could not save the department.'))
    }
  }

  async function handleDelete(id: string) {
    setRowError(null)
    try {
      await deleteDepartment(id)
      setConfirmDeleteId(null)
      await refreshAll()
    } catch (err) {
      setRowError(problemMessage(err, 'Could not delete the department.'))
    }
  }

  async function handleAssign(memberId: string, departmentId: string) {
    setAssignError(null)
    try {
      await assignDepartment(memberId, departmentId || null)
      await refreshAll()
    } catch (err) {
      setAssignError(problemMessage(err, 'Could not change the department.'))
    }
  }

  const departmentOptions = (excludeId?: string) =>
    tree
      .filter((row) => row.department.id !== excludeId)
      .map((row) => (
        <option key={row.department.id} value={row.department.id}>
          {'— '.repeat(row.depth)}{row.department.name}
        </option>
      ))

  return (
    <div className="mx-auto flex max-w-4xl flex-col gap-6">
      <div>
        <h1 className="text-2xl font-semibold">Departments</h1>
        <p className="mt-1 text-sm text-zinc-600">Teams inside {activeOrganization?.name}. They are used by the dashboard filters and “workload by team”.</p>
      </div>

      {canEditDepartments && (
        <form onSubmit={handleCreate} className="flex flex-wrap items-end gap-3 rounded-xl border border-zinc-300 bg-white p-4">
          <div className="flex min-w-56 flex-1 flex-col gap-1">
            <label htmlFor="department-name" className="text-xs text-zinc-600">New department</label>
            <input id="department-name" required maxLength={100} value={name} onChange={(e) => setName(e.target.value)}
              placeholder="For example: Frontend" className="h-10 rounded-lg border border-zinc-400 px-3 text-sm" />
          </div>
          <div className="flex flex-col gap-1">
            <label htmlFor="department-parent" className="text-xs text-zinc-600">Inside (optional)</label>
            <select id="department-parent" value={parentId} onChange={(e) => setParentId(e.target.value)}
              className="h-10 rounded-lg border border-zinc-400 bg-white px-2 text-sm">
              <option value="">— Top level —</option>
              {departmentOptions()}
            </select>
          </div>
          <button type="submit" className="h-10 rounded-lg bg-zinc-800 px-4 text-sm font-semibold text-white">Add</button>
          {createError && <p role="alert" className="w-full text-sm text-red-700">{createError}</p>}
        </form>
      )}

      <section aria-labelledby="departments-title" className="rounded-xl border border-zinc-300 bg-white">
        <h2 id="departments-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">All departments</h2>
        {departments.isPending && <p className="p-4 text-sm text-zinc-600">Loading…</p>}
        {departments.isError && <p role="alert" className="p-4 text-sm text-red-700">Could not load the departments.</p>}
        {departments.data?.length === 0 && <p className="p-4 text-sm text-zinc-600">No departments yet.</p>}
        {rowError && <p role="alert" className="mx-4 mt-3 rounded-lg border border-red-300 bg-red-50 px-3 py-2 text-sm text-red-800">{rowError}</p>}

        <ul>
          {tree.map((row) => {
            const d = row.department
            const isEditing = editingId === d.id
            return (
              <li key={d.id} className="flex flex-wrap items-center gap-3 border-b border-zinc-100 px-4 py-3 last:border-0"
                style={{ paddingLeft: `${1 + row.depth * 1.5}rem` }}>
                {isEditing ? (
                  <>
                    <label className="sr-only" htmlFor={`edit-name-${d.id}`}>Name</label>
                    <input id={`edit-name-${d.id}`} value={editName} maxLength={100} onChange={(e) => setEditName(e.target.value)}
                      className="h-9 flex-1 rounded-lg border border-zinc-400 px-2 text-sm" />
                    <label className="sr-only" htmlFor={`edit-parent-${d.id}`}>Inside</label>
                    <select id={`edit-parent-${d.id}`} value={editParentId} onChange={(e) => setEditParentId(e.target.value)}
                      className="h-9 rounded-lg border border-zinc-400 bg-white px-2 text-sm">
                      <option value="">— Top level —</option>
                      {departmentOptions(d.id)}
                    </select>
                    <button type="button" onClick={() => void handleSave(d.id)} className="h-9 rounded-lg bg-zinc-800 px-3 text-sm text-white">Save</button>
                    <button type="button" onClick={() => setEditingId(null)} className="h-9 rounded-lg border border-zinc-400 px-3 text-sm">Cancel</button>
                  </>
                ) : (
                  <>
                    <span className="flex-1 text-sm">
                      {row.depth > 0 && <span aria-hidden="true" className="text-zinc-400">↳ </span>}
                      <span className="font-medium">{d.name}</span>
                      <span className="ml-2 text-zinc-500">{d.memberCount} {d.memberCount === 1 ? 'member' : 'members'}</span>
                    </span>
                    {canEditDepartments && confirmDeleteId !== d.id && (
                      <>
                        <button type="button" onClick={() => startEdit(row)} className="text-sm underline">Edit</button>
                        <button type="button" onClick={() => { setRowError(null); setConfirmDeleteId(d.id) }} className="text-sm text-red-700 underline">Delete</button>
                      </>
                    )}
                    {confirmDeleteId === d.id && (
                      <span className="flex items-center gap-2 text-sm">
                        Delete “{d.name}”? Its members are kept, with no department.
                        <button type="button" onClick={() => void handleDelete(d.id)} className="h-8 rounded-lg bg-red-700 px-3 text-white">Yes, delete</button>
                        <button type="button" onClick={() => setConfirmDeleteId(null)} className="h-8 rounded-lg border border-zinc-400 px-3">Cancel</button>
                      </span>
                    )}
                  </>
                )}
              </li>
            )
          })}
        </ul>
      </section>

      <section aria-labelledby="people-title" className="rounded-xl border border-zinc-300 bg-white">
        <h2 id="people-title" className="border-b border-zinc-200 px-4 py-3 text-sm font-semibold">Who is in which department</h2>
        {assignError && <p role="alert" className="mx-4 mt-3 text-sm text-red-700">{assignError}</p>}
        <ul>
          {(assignments.data ?? []).map((a) => {
            const person = memberName(members.data?.find((m) => m.memberId === a.memberId))
            return (
              <li key={a.memberId} className="flex items-center justify-between gap-3 border-b border-zinc-100 px-4 py-2 last:border-0">
                <label htmlFor={`member-department-${a.memberId}`} className="text-sm">{person}</label>
                <select id={`member-department-${a.memberId}`} value={a.departmentId ?? ''} disabled={!canAssign}
                  onChange={(e) => void handleAssign(a.memberId, e.target.value)}
                  className="h-9 rounded-lg border border-zinc-400 bg-white px-2 text-sm disabled:opacity-60">
                  <option value="">No department</option>
                  {departmentOptions()}
                </select>
              </li>
            )
          })}
        </ul>
      </section>
    </div>
  )
}