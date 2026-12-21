import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import { BrowserRouter, Route, Routes } from 'react-router'
import { AuthProvider } from '../features/auth/AuthProvider'
import { RequireAuth } from '../features/auth/RequireAuth'
import { SignInPage } from '../features/auth/SignInPage'
import { SignUpPage } from '../features/auth/SignUpPage'
import { AdminOverviewPage } from '../features/admin/AdminOverviewPage'
import { PlatformPage } from '../features/platform/PlatformPage'
import { MembersPage } from '../features/members/MembersPage'
import { AcceptInvitePage } from '../features/organizations/AcceptInvitePage'
import { ChooseOrganizationPage } from '../features/organizations/ChooseOrganizationPage'
import { OrganizationProvider } from '../features/organizations/OrganizationProvider'
import { RequireOrganization } from '../features/organizations/RequireOrganization'
import { AppShell } from './AppShell'
import { ProjectDetailsPage } from '../features/projects/ProjectDetailsPage'
import { ProjectsPage } from '../features/projects/ProjectsPage'
import { BoardPage } from '../features/tasks/BoardPage'
import { MyWorkPage } from '../features/tasks/MyWorkPage'
import { AuditLogPage } from '../features/audit/AuditLogPage'
import { ApprovalSettingsPage } from '../features/requests/ApprovalSettingsPage'
import { ApprovalsPage } from '../features/requests/ApprovalsPage'
import { MyRequestsPage } from '../features/requests/MyRequestsPage'
import { RequestDetailsPage } from '../features/requests/RequestDetailsPage'
import { DashboardPage } from '../features/reports/DashboardPage'
import { DepartmentsPage } from '../features/departments/DepartmentsPage'
const queryClient = new QueryClient()

export function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <OrganizationProvider>
          <BrowserRouter>
            <Routes>
              <Route path="/sign-in" element={<SignInPage />} />
              <Route path="/sign-up" element={<SignUpPage />} />

              <Route element={<RequireAuth />}>
                <Route path="/organizations" element={<ChooseOrganizationPage />} />
                <Route path="/invites/:token" element={<AcceptInvitePage />} />

                <Route element={<RequireOrganization />}>
                  <Route element={<AppShell />}>
                    <Route path="/" element={<DashboardPage />} />
                    <Route path="/members" element={<MembersPage />} />
                    <Route path="/settings" element={<AdminOverviewPage />} />
                    <Route path="/platform" element={<PlatformPage />} />
                    <Route path="/settings/departments" element={<DepartmentsPage />} />
                    <Route path="/projects" element={<ProjectsPage />} />
                    <Route path="/projects/:projectId" element={<ProjectDetailsPage />} />
                    <Route path="/projects/:projectId/board" element={<BoardPage />} />
                    <Route path="/my-work" element={<MyWorkPage />} />
                    <Route path="/audit-log" element={<AuditLogPage />} />
                    <Route path="/requests" element={<MyRequestsPage />} />
                    <Route path="/requests/:requestId" element={<RequestDetailsPage />} />
                    <Route path="/approvals" element={<ApprovalsPage />} />
                    <Route path="/settings/approvals" element={<ApprovalSettingsPage />} />
                  </Route>
                </Route>
              </Route>
            </Routes>
          </BrowserRouter>
        </OrganizationProvider>
      </AuthProvider>
    </QueryClientProvider>
  )
}