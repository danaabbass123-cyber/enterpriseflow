# EnterpriseFlow

A **multi-tenant SaaS web application** for managing projects, tasks and approval workflows.
Many companies use the same application and database, and each company sees **only its own data**.

Built with **React + TypeScript**, **ASP.NET Core (.NET 10)**, **SQL Server**, **Redis**, **SignalR** and **Docker**.

---

## Features

**Accounts and security**
- Sign up / sign in with short-lived JWT access tokens and a rotating refresh cookie (reuse detection)
- Rate limiting on authentication routes, account lockout after 5 failed attempts
- Security headers, safe file uploads (real file type check, size limit, safe names), dependency vulnerability checks

**Multi-tenancy, roles and organizations**
- One user can belong to several companies and switch the active company
- Tenant isolation enforced in the data layer (EF Core global query filters) and verified on every request
- Invitations, members, built-in roles (Owner, Admin, Project Manager, Member, Approver) and permission-based authorization
- Departments with a parent/child hierarchy

**Projects and tasks**
- Projects with server-side search, filtering, sorting and paging
- Tasks with assignee, priority, due date and status; Kanban board with drag and drop
- Safe concurrent editing (RowVersion, `409 Conflict` when someone else changed the item)
- Comments with @mentions, automatic task history, file attachments (Azure Blob Storage), "My work" page

**Requests and approvals**
- Leave requests driven by a workflow state machine: submit, approve, reject, return for changes, delegate, cancel
- Workflow versions, a snapshot of the request at submission, idempotent submit, full decision timeline

**Notifications**
- In-app notification centre (read/unread, links to the item)
- Emails through a transactional outbox with retries and backoff
- Real-time updates with SignalR (server-controlled user and company groups)

**Reports**
- Dashboard: overview cards, task completions per week, response time, workload by team, deadlines, activity feed
- Filters (date range, department including sub-departments, member)
- Export to CSV, Excel and PDF; Redis cache with automatic invalidation

**Admin portal**
- Company admin overview (members, invitations, people without a manager)
- Platform administrator: list companies (counts only, never their content), suspend/reactivate companies,
  disable/enable/unlock users, system health; every action requires a reason and is audited
- Append-only audit log per company

---

## Architecture

```mermaid
flowchart LR
    Browser["React SPA<br/>(TypeScript, TanStack Query)"] -->|REST + JWT| API
    Browser <-->|SignalR| API
    subgraph API["ASP.NET Core API (modular monolith)"]
        direction TB
        Api["Api<br/>endpoints, middleware"] --> App["Application<br/>use cases"]
        App --> Domain["Domain<br/>entities, rules"]
        Infra["Infrastructure<br/>EF Core, Redis, Blob, email"] --> App
    end
    API --> SQL[(SQL Server)]
    API --> Redis[(Redis cache)]
    API --> Blob[(Azure Blob Storage)]
    API --> Mail[Email via outbox worker]
```

- **Clean Architecture:** `Domain` depends on nothing; `Application` defines interfaces that `Infrastructure` implements.
  Architecture tests enforce the dependency rules and where tenant filters may be bypassed.
- **Request path:** authentication → tenant resolution (membership verified, suspended companies refused) → permission check → use case → domain rules → persistence.
- **Errors:** one Problem Details shape everywhere (`status`, `code`, `title`, field errors).
- **Isolation rule:** another company's resource returns `404`, never `403`, so existence is never confirmed.

### Repository layout

```
backend/
  src/
    EnterpriseFlow.Domain/          entities and business rules
    EnterpriseFlow.Application/     use cases, DTOs, interfaces
    EnterpriseFlow.Infrastructure/  EF Core, migrations, Redis, Blob storage, email, outbox worker
    EnterpriseFlow.Api/             endpoints, middleware, SignalR hub, Program.cs
  tests/
    EnterpriseFlow.UnitTests/
    EnterpriseFlow.IntegrationTests/   real SQL Server in Docker (Testcontainers)
    EnterpriseFlow.ArchitectureTests/
frontend/                         React + Vite + Tailwind
scripts/                          demo, seed, measurement and check scripts (PowerShell)
docker-compose.yml                local SQL Server, Redis, Mailpit, Azurite
Dockerfile                        production image (website + API in one container)
```

---

## Getting started (local development)

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js 22+](https://nodejs.org/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- EF Core tools: `dotnet tool install --global dotnet-ef --version 10.0.16`

### 1. Start the local services
```powershell
copy .env.example .env        # then set your own local SQL Server password in .env
docker compose up -d
```
| Service | Address |
|---|---|
| SQL Server | `localhost,1433` |
| Redis | `localhost:6379` |
| Mailpit (test inbox) | http://localhost:8025 |
| Azurite (Blob Storage emulator) | `localhost:10000` |

### 2. Configure the API (secrets stay outside Git)
```powershell
cd backend
dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost,1433;Database=EnterpriseFlow;User Id=sa;Password=<your .env password>;TrustServerCertificate=True" --project src/EnterpriseFlow.Api
dotnet user-secrets set "Jwt:SigningKey" "<any random text of at least 32 characters>" --project src/EnterpriseFlow.Api
```
`appsettings.Development.json` already points Redis and Blob storage at the Docker services.

### 3. Create the database
```powershell
dotnet ef database update --project src/EnterpriseFlow.Infrastructure --startup-project src/EnterpriseFlow.Api
```

### 4. Run the API
```powershell
dotnet run --project src/EnterpriseFlow.Api
```
- API: http://localhost:5233
- Health check: http://localhost:5233/health
- OpenAPI document (Development only): http://localhost:5233/openapi/v1.json

### 5. Run the website
```powershell
cd ../frontend
npm install
npm run dev
```
Open http://localhost:5173 and create an account with **Sign up**. Vite forwards `/api` and `/hubs` to the API.

### Optional
- **Make a user platform administrator** (server-only command; there is deliberately no API endpoint for this):
  ```powershell
  dotnet run --project src/EnterpriseFlow.Api -- make-platform-admin someone@example.com
  ```
- **Seed realistic report data** (5,000 tasks): `scripts/seed-report-data.ps1`
- **Check dependencies for known vulnerabilities:** `scripts/check-dependencies.ps1`

---

## Tests and quality checks

```powershell
# Backend: unit, integration (needs Docker running), architecture and security tests
cd backend
dotnet test

# Frontend
cd ../frontend
npm run lint
npm test
npm run build
```

| Layer | What is covered |
|---|---|
| Unit | Workflow state machine, retry/backoff schedule, domain rules |
| Integration | Real EF Core + SQL Server: tenant isolation, permissions, concurrency, outbox, SignalR, reports |
| Architecture | Layer dependencies; tenant filters bypassed only in approved classes |
| Security | Fake file types, oversized uploads, cross-company downloads, tampered/expired/unsigned tokens, security headers |
| Component (Vitest) | Suspension notice and the hook that detects a suspended company |

**CI (GitHub Actions)** runs lint, type check, build and all tests on every push and pull request.
A separate **security workflow** checks NuGet and npm packages for known vulnerabilities on every push and every week, and **Dependabot** proposes updates.

---

## Production image

The website is built and served by the API itself: one address, no CORS, and the refresh cookie and SignalR work unchanged.

```powershell
docker build -t enterpriseflow:local .
scripts/run-container-local.ps1     # runs it on http://localhost:8080 against the local Docker services
```

Configuration comes from environment variables (`ConnectionStrings__Default`, `ConnectionStrings__Blobs`, `Jwt__SigningKey`, ...).
The app fails at startup if a required setting is missing or empty. The container runs as a non-root user.

---

## Roadmap (not built yet)

- Email verification, password reset and a profile page
- Workspace settings (logo, locale, time zone) and subscription plans
- Tags, milestones, labels and subtasks in the UI
- More request templates, reminders and escalation; notification preferences
- End-to-end tests (Playwright)
- Structured logging, OpenTelemetry tracing, metrics and alerts
- Cloud deployment with a staging environment, backups and a monitoring dashboard
- Stretch goals: visual workflow designer, AI activity summaries with strict per-tenant data controls
