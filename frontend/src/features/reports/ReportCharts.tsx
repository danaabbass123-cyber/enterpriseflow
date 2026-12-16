import type { ReactNode } from 'react'
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts'
import type { ReportOverview } from './reportsApi'

// Colors chosen for meaning and accessibility: one blue for single-series charts,
// blue + orange when two series sit side by side (a pair colorblind readers can tell apart).
const SERIES_1 = '#257de0'
const SERIES_2 = '#f47230'
const GRID = '#e4e4e7'
const AXIS_TEXT = '#71717a'
const TEXT = '#3f3f46'
const tick = { fill: AXIS_TEXT, fontSize: 12 }
const tooltipProps = { itemStyle: { color: TEXT }, labelStyle: { color: TEXT, fontWeight: 600 }, cursor: { fill: '#f4f4f5' } }

function weekLabel(isoDate: string) {
  const [year, month, day] = isoDate.split('-').map(Number)
  return new Date(year, month - 1, day).toLocaleDateString(undefined, { day: 'numeric', month: 'short' })
}

interface ChartCardProps {
  title: string
  description: string
  children: ReactNode
  table: ReactNode
}

// Every chart has a "Show as a table" view: the same numbers for screen readers and anyone who prefers them.
function ChartCard({ title, description, children, table }: ChartCardProps) {
  return (
    <figure className="flex flex-col gap-2 rounded-xl border border-zinc-300 bg-white p-4">
      <figcaption>
        <h2 className="text-sm font-semibold">{title}</h2>
        <p className="text-xs text-zinc-600">{description}</p>
      </figcaption>
      {children}
      <details className="text-sm">
        <summary className="cursor-pointer text-xs text-zinc-600 underline">Show as a table</summary>
        <div className="mt-2 max-h-60 overflow-y-auto">{table}</div>
      </details>
    </figure>
  )
}

function DataTable({ headers, rows }: { headers: string[]; rows: (string | number)[][] }) {
  return (
    <table className="w-full text-left text-xs">
      <thead className="text-zinc-600">
        <tr>{headers.map((h) => <th key={h} scope="col" className="py-1 pr-3 font-semibold">{h}</th>)}</tr>
      </thead>
      <tbody>
        {rows.map((row, i) => (
          <tr key={i} className="border-t border-zinc-100">
            {row.map((cell, j) => <td key={j} className="py-1 pr-3">{cell}</td>)}
          </tr>
        ))}
      </tbody>
    </table>
  )
}

export function CompletionsChart({ data }: { data: ReportOverview['completions'] }) {
  const rows = data.map((w) => ({ week: weekLabel(w.weekStart), count: w.count }))
  return (
    <ChartCard title="Tasks completed per week" description="Tasks moved to Done, by week (weeks start on Monday)."
      table={<DataTable headers={['Week of', 'Tasks completed']} rows={rows.map((r) => [r.week, r.count])} />}>
      <ResponsiveContainer width="100%" height={220}>
        <BarChart data={rows} margin={{ top: 8, right: 8, bottom: 0, left: -16 }}>
          <CartesianGrid vertical={false} stroke={GRID} />
          <XAxis dataKey="week" tick={tick} tickLine={false} axisLine={{ stroke: GRID }} minTickGap={12} />
          <YAxis allowDecimals={false} tick={tick} tickLine={false} axisLine={false} />
          <Tooltip {...tooltipProps} />
          <Bar dataKey="count" name="Tasks completed" fill={SERIES_1} radius={[4, 4, 0, 0]} maxBarSize={28} />
        </BarChart>
      </ResponsiveContainer>
    </ChartCard>
  )
}

export function ResponseTimeChart({ data }: { data: ReportOverview['responseTimes'] }) {
  const rows = data.map((w) => ({ week: weekLabel(w.weekStart), hours: w.averageHours, decisions: w.decisions }))
  const hasData = rows.some((r) => r.hours !== null)
  return (
    <ChartCard title="Request response time" description="Average hours from submitting a request to its final decision."
      table={<DataTable headers={['Week of', 'Average hours', 'Decisions']} rows={rows.map((r) => [r.week, r.hours ?? '—', r.decisions])} />}>
      {hasData ? (
        <ResponsiveContainer width="100%" height={220}>
          <LineChart data={rows} margin={{ top: 8, right: 8, bottom: 0, left: -16 }}>
            <CartesianGrid vertical={false} stroke={GRID} />
            <XAxis dataKey="week" tick={tick} tickLine={false} axisLine={{ stroke: GRID }} minTickGap={12} />
            <YAxis tick={tick} tickLine={false} axisLine={false} />
            <Tooltip {...tooltipProps} cursor={{ stroke: GRID }} />
            <Line dataKey="hours" name="Average response time" unit=" h" stroke={SERIES_1} strokeWidth={2}
              dot={{ r: 4, fill: SERIES_1 }} activeDot={{ r: 6 }} />
          </LineChart>
        </ResponsiveContainer>
      ) : (
        <p className="flex h-[220px] items-center justify-center text-sm text-zinc-500">No requests were decided in this period.</p>
      )}
    </ChartCard>
  )
}

export function WorkloadChart({ data }: { data: ReportOverview['workload'] }) {
  return (
    <ChartCard title="Workload by team" description="Open tasks per department right now, and how many of them are overdue."
      table={<DataTable headers={['Team', 'Open tasks', 'Overdue']} rows={data.map((w) => [w.team, w.openTasks, w.overdueTasks])} />}>
      {data.length > 0 ? (
        <ResponsiveContainer width="100%" height={Math.max(160, data.length * 52 + 40)}>
          <BarChart data={data} layout="vertical" margin={{ top: 0, right: 16, bottom: 0, left: 8 }} barGap={2}>
            <CartesianGrid horizontal={false} stroke={GRID} />
            <XAxis type="number" allowDecimals={false} tick={tick} tickLine={false} axisLine={false} />
            <YAxis type="category" dataKey="team" width={120} tick={tick} tickLine={false} axisLine={false} />
            <Tooltip {...tooltipProps} />
            <Legend iconType="square" wrapperStyle={{ fontSize: 12 }} formatter={(value) => <span style={{ color: TEXT }}>{value}</span>} />
            <Bar dataKey="openTasks" name="Open tasks" fill={SERIES_1} radius={[0, 4, 4, 0]} maxBarSize={16} />
            <Bar dataKey="overdueTasks" name="Overdue" fill={SERIES_2} radius={[0, 4, 4, 0]} maxBarSize={16} />
          </BarChart>
        </ResponsiveContainer>
      ) : (
        <p className="flex h-40 items-center justify-center text-sm text-zinc-500">No open tasks.</p>
      )}
    </ChartCard>
  )
}