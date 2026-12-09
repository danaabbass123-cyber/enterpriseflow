import { useState } from 'react'
import { Link, useNavigate, useParams } from 'react-router'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../../services/http'
import { formatDate, isOverdue } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { usePermissions } from '../organizations/usePermissions'
import { ProjectForm } from './ProjectForm'
import { deleteProject, getProject, STATUS_LABELS, updateProject, type ProjectInput } from './projectsApi'

export function ProjectDetailsPage() {
  const { projectId = '' } = useParams()
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const queryClient = useQueryClient()
  const navigate = useNavigate()

  const [isEditing, setIsEditing] = useState(false)
  const [confirmDelete, setConfirmDelete] = useState(false)
  const [deleteError, setDeleteError] = useState<string | null>(null)

  const project = useQuery({
    queryKey: ['project', organizationId, projectId],
    queryFn: () => getProject(projectId),
    retry: false,
  })

  async function handleUpdate(input: ProjectInput) {
    const updated = await updateProject(projectId, input)
    queryClient.setQueryData(['project', organizationId, projectId], updated)
    await queryClient.invalidateQueries({ queryKey: ['projects', organizationId] })
    setIsEditing(false)
  }

  async function handleDelete() {
    setDeleteError(null)
    try {
      await deleteProject(projectId)
      queryClient.removeQueries({ queryKey: ['project', organizationId, projectId] })
      await queryClient.invalidateQueries({ queryKey: ['projects', organizationId] })
      navigate('/projects')
    } catch (err) {
      setDeleteError(err instanceof ApiError ? (err.problem?.title ?? 'Could not delete the project.') : 'Cannot reach the server.')
    }
  }

  if (project.isPending) return <p className="text-zinc-600">Loading project…</p>

  if (project.isError) {
    const notFound = project.error instanceof ApiError && project.error.status === 404
    return (
      <div className="mx-auto flex max-w-3xl flex-col gap-3">
        <p role="alert" className="text-red-700">{notFound ? 'Project not found.' : 'Could not load the project.'}</p>
        <Link to="/projects" className="underline">Back to projects</Link>
      </div>
    )
  }

  const p = project.data

  return (
    <div className="mx-auto flex max-w-3xl flex-col gap-5">
      <Link to="/projects" className="text-sm text-zinc-600 underline">← Projects</Link>

      {isEditing ? (
        <ProjectForm initial={p} showStatus submitLabel="Save changes"
          onSubmit={handleUpdate} onCancel={() => setIsEditing(false)} />
      ) : (
        <>
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div>
              <h1 className="text-2xl font-semibold">{p.name}</h1>
              <p className="mt-1 text-sm text-zinc-600">Owner: {p.ownerName}</p>
            </div>
            <div className="flex gap-2">
              {can('projects.update') && (
                <button type="button" onClick={() => setIsEditing(true)}
                  className="h-11 rounded-lg border border-zinc-400 bg-white px-4 font-medium">Edit</button>
              )}
              {can('projects.delete') && !confirmDelete && (
                <button type="button" onClick={() => setConfirmDelete(true)}
                  className="h-11 rounded-lg border border-red-300 bg-white px-4 font-medium text-red-700">Delete</button>
              )}
            </div>
          </div>

          {confirmDelete && (
            <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border border-red-300 bg-red-50 p-3 text-sm text-red-800">
              <span>Delete “{p.name}”? It will disappear from the project list.</span>
              <button type="button" onClick={() => void handleDelete()}
                className="h-10 rounded-lg bg-red-700 px-4 font-semibold text-white">Yes, delete</button>
              <button type="button" onClick={() => setConfirmDelete(false)}
                className="h-10 rounded-lg border border-zinc-400 bg-white px-4">Cancel</button>
              {deleteError && <span>{deleteError}</span>}
            </div>
          )}

          <dl className="grid gap-4 rounded-xl border border-zinc-300 bg-white p-5 sm:grid-cols-3">
            <div>
              <dt className="text-xs text-zinc-600">Status</dt>
              <dd className="mt-1 font-medium">{STATUS_LABELS[p.status]}</dd>
            </div>
            <div>
              <dt className="text-xs text-zinc-600">Start date</dt>
              <dd className="mt-1 font-medium">{formatDate(p.startDate)}</dd>
            </div>
            <div>
              <dt className="text-xs text-zinc-600">Due date</dt>
              <dd className="mt-1 font-medium">
                {formatDate(p.dueDate)}
                {isOverdue(p.dueDate, p.status) && <span className="ml-2 text-red-700">Overdue</span>}
              </dd>
            </div>
          </dl>

          <section aria-labelledby="description-title" className="rounded-xl border border-zinc-300 bg-white p-5">
            <h2 id="description-title" className="text-sm font-semibold text-zinc-600">Description</h2>
            <p className="mt-2 whitespace-pre-line">{p.description ?? 'No description.'}</p>
          </section>

                    <Link to={`/projects/${projectId}/board`}
            className="inline-flex h-11 w-fit items-center rounded-lg bg-zinc-900 px-4 font-semibold text-white">
            Open the task board
          </Link>
        </>
      )}
    </div>
  )
}