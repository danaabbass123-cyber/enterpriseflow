import { tenantFetch } from '../../services/http'

export type LeaveType = 'Annual' | 'Sick' | 'Unpaid'
export type RequestState = 'Draft' | 'ManagerReview' | 'HrReview' | 'Returned' | 'Approved' | 'Rejected' | 'Cancelled'

export interface ApprovalAction {
  id: string
  action: string
  fromState: RequestState
  toState: RequestState
  reason: string | null
  actorId: string
  actorName: string
  createdAt: string
}

export interface LeaveRequest {
  id: string
  type: LeaveType
  startDate: string
  endDate: string
  reason: string | null
  state: RequestState
  submitterId: string
  submitterName: string
  currentApproverId: string | null
  currentApproverName: string | null
  workflowVersion: number | null
  createdAt: string
  submittedAt: string | null
  closedAt: string | null
  rowVersion: string
  timeline: ApprovalAction[]
}

export interface LeaveRequestSummary {
  id: string
  type: LeaveType
  startDate: string
  endDate: string
  state: RequestState
  submitterId: string
  submitterName: string
  currentApproverName: string | null
  createdAt: string
  submittedAt: string | null
}

export interface LeaveDetails {
  type: LeaveType
  startDate: string
  endDate: string
  reason: string | null
}

export interface Workflow {
  id: string | null
  version: number
  hrApproverId: string | null
  hrApproverName: string | null
  publishedAt: string | null
}

export interface MemberManager {
  memberId: string
  userId: string
  managerUserId: string | null
}

export const LEAVE_TYPES: LeaveType[] = ['Annual', 'Sick', 'Unpaid']

export const STATE_LABELS: Record<RequestState, string> = {
  Draft: 'Draft',
  ManagerReview: 'Waiting for manager',
  HrReview: 'Waiting for HR',
  Returned: 'Returned for changes',
  Approved: 'Approved',
  Rejected: 'Rejected',
  Cancelled: 'Cancelled',
}

export const STATE_STYLES: Record<RequestState, string> = {
  Draft: 'bg-zinc-100 text-zinc-700',
  ManagerReview: 'bg-amber-100 text-amber-900',
  HrReview: 'bg-amber-100 text-amber-900',
  Returned: 'bg-blue-100 text-blue-900',
  Approved: 'bg-green-100 text-green-800',
  Rejected: 'bg-red-100 text-red-800',
  Cancelled: 'bg-zinc-200 text-zinc-700',
}

export const ACTION_LABELS: Record<string, string> = {
  Submit: 'submitted the request',
  Approve: 'approved',
  Reject: 'rejected the request',
  Return: 'returned it for changes',
  Cancel: 'cancelled the request',
  Delegate: 'delegated the decision',
}

// Roles that include requests.approve (SRS section 3). Only for filling dropdowns: the API checks again.
export const APPROVER_ROLES = ['Owner', 'Admin', 'Approver']

// ---------- requests ----------

export const getMyRequests = () => tenantFetch<LeaveRequestSummary[]>('/api/requests/mine')
export const getInbox = () => tenantFetch<LeaveRequestSummary[]>('/api/requests/inbox')
export const getRequest = (id: string) => tenantFetch<LeaveRequest>(`/api/requests/${id}`)

// Concept 6: the same Idempotency-Key for the same click = one request, even after a double click.
export const createRequest = (details: LeaveDetails, submit: boolean, idempotencyKey: string) =>
  tenantFetch<LeaveRequest>('/api/requests', {
    method: 'POST',
    headers: { 'Idempotency-Key': idempotencyKey },
    body: JSON.stringify({ ...details, submit }),
  })

export const updateRequest = (id: string, rowVersion: string, details: LeaveDetails) =>
  tenantFetch<LeaveRequest>(`/api/requests/${id}`, { method: 'PATCH', body: JSON.stringify({ rowVersion, ...details }) })

export const submitRequest = (id: string, rowVersion: string) =>
  tenantFetch<LeaveRequest>(`/api/requests/${id}/submit`, { method: 'POST', body: JSON.stringify({ rowVersion }) })

export const cancelRequest = (id: string, rowVersion: string) =>
  tenantFetch<LeaveRequest>(`/api/requests/${id}/cancel`, { method: 'POST', body: JSON.stringify({ rowVersion }) })

export const decide = (id: string, action: 'approve' | 'reject' | 'return', rowVersion: string, reason: string | null) =>
  tenantFetch<LeaveRequest>(`/api/requests/${id}/${action}`, { method: 'POST', body: JSON.stringify({ rowVersion, reason }) })

export const delegateRequest = (id: string, rowVersion: string, newApproverId: string, reason: string | null) =>
  tenantFetch<LeaveRequest>(`/api/requests/${id}/delegate`, {
    method: 'POST',
    body: JSON.stringify({ rowVersion, newApproverId, reason }),
  })

// ---------- settings ----------

export const getManagers = () => tenantFetch<MemberManager[]>('/api/members/managers')

export const setManager = (memberId: string, managerUserId: string | null) =>
  tenantFetch<MemberManager>(`/api/members/${memberId}/manager`, { method: 'PATCH', body: JSON.stringify({ managerUserId }) })

export const getWorkflow = () => tenantFetch<Workflow>('/api/workflows/leave')

export const publishWorkflow = (hrApproverId: string | null) =>
  tenantFetch<Workflow>('/api/workflows/leave/versions', { method: 'POST', body: JSON.stringify({ hrApproverId }) })