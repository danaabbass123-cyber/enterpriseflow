import { useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { keepPreviousData, useQuery, useQueryClient } from '@tanstack/react-query'
import { useDebouncedValue } from '../../hooks/useDebouncedValue'
import { formatDate, isOverdue } from '../../utils/dates'
import { useOrganization } from '../organizations/organizationContext'
import { usePermissions } from '../organizations/usePermissions'
import { ProjectForm } from './ProjectForm'
import { createProject, getProjects, STATUS_LABELS, type ProjectInput, type ProjectStatus } from './projectsApi'

const PAGE_SIZE = 10

export function ProjectsPage() {
  const { activeOrganization } = useOrganization()
  const organizationId = activeOrganization?.id ?? ''
  const { can } = usePermissions()
  const navigate = useNavigate()
  const queryClient = useQueryClient()

  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [sort, setSort] = useState('dueDate')
  const [page, setPage] = useState(1)
  const [showCreate, setShowCreate] = useState(false)
  const debouncedSearch = useDebouncedValue(search.trim())

  const params = { search: debouncedSearch, status, sort, page, pageSize: PAGE_SIZE }
  const projects = useQuery({
    queryKey: ['projects', organizationId, params],
    queryFn: () => getProjects(params),
    placeholderData: keepPreviousData,
  })

  const totalCount = projects.data?.totalCount ?? 0
  const totalPages = Math.max(1, Math.ceil(totalCount / PAGE_SIZE))
  const hasFilters = debouncedSearch !== '' || status !== ''

  async function handleCreate(input: ProjectInput) {
    const created = await createProject(input)
    await queryClient.invalidateQueries({ queryKey: ['projects', organizationId] })
    navigate(`/projects/${created.id}`)
  }

  return (
    <div className="mx-auto flex max-w-5xl flex-col gap-5">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h1 className="text-2xl font-semibold">Projects</h1>
        {can('projects.create') && !showCreate && (
          <button type="button" onClick={() => setShowCreate(true)}
            className="h-11 rounded-lg bg-zinc-800 px-5 font-semibold text-white">
            + New project
          </button>
        )}
      </div>

      {showCreate && (
        <ProjectForm submitLabel="Create project" onSubmit={handleCreate} onCancel={() => setShowCreate(false)} />
      )}

      <div className="flex flex-wrap items-end gap-3">
        <div className="flex min-w-60 flex-1 flex-col gap-1">
          <label htmlFor="project-search" className="text-xs text-zinc-600">Search</label>
          <input id="project-search" type="search" placeholder="Project name" value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1) }}
            className="h-10 rounded-lg border border-zinc-400 px-3 text-sm" />
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="project-status-filter" className="text-xs text-zinc-600">Status</label>
          <select id="project-status-filter" value={status} onChange={(e) => { setStatus(e.target.value); setPage(1) }}
            className="h-10 rounded-lg border border-zinc-400 bg-white px-2 text-sm">
            <option value="">All statuses</option>
            {(Object.keys(STATUS_LABELS) as ProjectStatus[]).map((value) => (
              <option key={value} value={value}>{STATUS_LABELS[value]}</option>
            ))}
          </select>
        </div>
        <div className="flex flex-col gap-1">
          <label htmlFor="project-sort" className="text-xs text-zinc-600">Sort by</label>
          <select id="project-sort" value={sort} onChange={(e) => { setSort(e.target.value); setPage(1) }}
            className="h-10 rounded-lg border border-zinc-400 bg-white px-2 text-sm">
            <option value="dueDate">Due date</option>
            <option value="name">Name (A–Z)</option>
            <option value="newest">Newest first</option>
          </select>
        </div>
      </div>

      {projects.isPending && <p className="text-zinc-600">Loading projects…</p>}
      {projects.isError && <p role="alert" className="text-red-700">Could not load the projects.</p>}

      {projects.data && projects.data.items.length === 0 && (
        <p className="rounded-xl border border-dashed border-zinc-400 bg-white p-8 text-center text-zinc-600">
          {hasFilters ? 'No projects match your search.' : 'No projects yet.'}
        </p>
      )}

      {projects.data && projects.data.items.length > 0 && (
        <div className="overflow-x-auto rounded-xl border border-zinc-300 bg-white">
          <table className="w-full min-w-[640px] text-left text-sm">
            <thead className="border-b border-zinc-300 text-zinc-600">
              <tr>
                <th scope="col" className="px-4 py-3 font-semibold">Name</th>
                <th scope="col" className="px-4 py-3 font-semibold">Owner</th>
                <th scope="col" className="px-4 py-3 font-semibold">Status</th>
                <th scope="col" className="px-4 py-3 font-semibold">Due date</th>
              </tr>
            </thead>
            <tbody>
              {projects.data.items.map((project) => (
                <tr key={project.id} className="border-b border-zinc-200 last:border-0">
                  <td className="px-4 py-3 font-medium">
                    <Link to={`/projects/${project.id}`} className="underline">{project.name}</Link>
                  </td>
                  <td className="px-4 py-3">{project.ownerName}</td>
                  <td className="px-4 py-3">
                    <span className="rounded-full border border-zinc-400 px-2.5 py-0.5 text-xs">{STATUS_LABELS[project.status]}</span>
                  </td>
                  <td className="px-4 py-3">
                    {formatDate(project.dueDate)}
                    {isOverdue(project.dueDate, project.status) && (
                      <span className="ml-2 font-semibold text-red-700">Overdue</span>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {totalCount > 0 && (
        <nav aria-label="Pagination" className="flex items-center justify-end gap-3 text-sm text-zinc-600">
          {projects.isFetching && <span>Updating…</span>}
          <span>Page {page} of {totalPages} · {totalCount} projects</span>
          <button type="button" aria-label="Previous page" disabled={page <= 1} onClick={() => setPage(page - 1)}
            className="h-11 w-11 rounded-lg border border-zinc-300 bg-white disabled:opacity-40">‹</button>
          <button type="button" aria-label="Next page" disabled={page >= totalPages} onClick={() => setPage(page + 1)}
            className="h-11 w-11 rounded-lg border border-zinc-300 bg-white disabled:opacity-40">›</button>
        </nav>
      )}
    </div>
  )
}