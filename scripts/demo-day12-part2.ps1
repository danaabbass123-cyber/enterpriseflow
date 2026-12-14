# Day 12 part 2 demo: reports overview + exports (DEVELOPMENT ONLY: local test accounts).
$ProgressPreference = 'SilentlyContinue'   # PowerShell 5.1's progress bar makes downloads very slow
$api = "http://localhost:5233"

# ---------- helpers ----------
function Invoke-Api($Method, $Path, $Token, $Org, $Body, $Extra = @{}) {
    $headers = @{ Authorization = "Bearer $Token" } + $Extra
    if ($Org) { $headers["X-Organization-Id"] = "$Org" }
    $params = @{ Method = $Method; Uri = "$api$Path"; Headers = $headers; ContentType = "application/json"; UseBasicParsing = $true }
    if ($Body) { $params["Body"] = ($Body | ConvertTo-Json -Depth 5) }
    try {
        $r = Invoke-WebRequest @params
        [pscustomobject]@{ Status = [int]$r.StatusCode; Body = $(if ($r.Content) { $r.Content | ConvertFrom-Json } else { $null }) }
    } catch {
        $text = $_.ErrorDetails.Message
        if (-not $text -and $_.Exception.Response) {
            $reader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
            $reader.BaseStream.Position = 0
            $reader.DiscardBufferedData()
            $text = $reader.ReadToEnd()
        }
        [pscustomobject]@{ Status = [int]$_.Exception.Response.StatusCode; Body = $text }
    }
}
function Get-Token($Email) {
    $body = @{ email = $Email; password = "Secret12345" } | ConvertTo-Json
    (Invoke-RestMethod -Method Post -Uri "$api/api/auth/login" -ContentType "application/json" -Body $body).accessToken
}
function Get-OrgId($Token, $Name) {
    ((Invoke-Api GET "/api/me/organizations" $Token).Body | Where-Object { $_.name -eq $Name }).id
}

# ---------- logins ----------
$dana = Get-Token "dana@acme.com"
$ali  = Get-Token "ali@beta.com"
$aliId = (Invoke-Api GET "/api/me" $ali).Body.id
$acme = Get-OrgId $dana "Acme Corp"
"Logged in. Acme: $acme | Ali: $aliId"

# ---------- 0. Ali back in Frontend ----------
$frontend  = ((Invoke-Api GET "/api/departments" $dana $acme).Body | Where-Object { $_.name -eq "Frontend" }).id
$aliMember = ((Invoke-Api GET "/api/members" $dana $acme).Body | Where-Object { $_.email -eq "ali@beta.com" }).memberId
"0. Ali -> Frontend: $((Invoke-Api PATCH "/api/members/$aliMember/department" $dana $acme @{ departmentId = $frontend }).Status)"

# ---------- some data for today ----------
$project = (Invoke-Api POST "/api/projects" $dana $acme @{ name = "Report demo $(Get-Random)" }).Body
$late = (Get-Date).AddDays(-3).ToString("yyyy-MM-dd")
$soon = (Get-Date).AddDays(5).ToString("yyyy-MM-dd")
$t1 = (Invoke-Api POST "/api/tasks" $dana $acme @{ projectId = $project.id; title = "Late report"; assigneeId = $aliId; dueDate = $late }).Body
$t2 = (Invoke-Api POST "/api/tasks" $dana $acme @{ projectId = $project.id; title = "Client slides"; assigneeId = $aliId; dueDate = $soon }).Body
$t3 = (Invoke-Api POST "/api/tasks" $dana $acme @{ projectId = $project.id; title = "Budget check"; assigneeId = $aliId; dueDate = $soon }).Body
$done = Invoke-Api PATCH "/api/tasks/$($t3.id)" $dana $acme @{ rowVersion = $t3.rowVersion; title = $t3.title; status = "Done"; priority = $t3.priority; assigneeId = $aliId; dueDate = $soon }
"Data: project $($project.id) | 3 tasks created | Budget check -> Done: $($done.Status)"

# ---------- 1. the report ----------
$r = Invoke-WebRequest -Uri "$api/api/reports/overview" -Headers @{ Authorization = "Bearer $dana"; "X-Organization-Id" = "$acme" } -UseBasicParsing
"1. Status $($r.StatusCode) | Server-Timing: $($r.Headers['Server-Timing'])"
$report = $r.Content | ConvertFrom-Json
$report.cards | Format-List | Out-String
"Weeks in the chart: $($report.completions.Count) | completed this week: $($report.completions[-1].count)"
$report.workload | Format-Table team, openTasks, overdueTasks -AutoSize | Out-String
$report.deadlines | Format-Table dueDate, title, projectName, assigneeName -AutoSize | Out-String

# ---------- 2. filters ----------
"2a. Frontend only, overdue tasks:  $((Invoke-Api GET "/api/reports/overview?departmentId=$frontend" $dana $acme).Body.cards.overdueTasks)"
"2b. Member = Ali, overdue tasks:   $((Invoke-Api GET "/api/reports/overview?memberId=$aliId" $dana $acme).Body.cards.overdueTasks)"
"2c. Bad period (from > to):        $((Invoke-Api GET "/api/reports/overview?from=2026-12-10&to=2026-12-01" $dana $acme).Status)"
"2d. Ali (Member, no reports.view): $((Invoke-Api GET "/api/reports/overview" $ali $acme).Status)"

# ---------- 3. exports (the first PDF/Excel can take a few seconds) ----------
$h = @{ Authorization = "Bearer $dana"; "X-Organization-Id" = "$acme" }
foreach ($f in "csv", "xlsx", "pdf") {
    Invoke-WebRequest -Uri "$api/api/reports/overview/export?format=$f" -Headers $h -OutFile "$HOME\Downloads\overview.$f" -UseBasicParsing
    "3. Saved $HOME\Downloads\overview.$f"
}
Start-Process "$HOME\Downloads\overview.pdf"
"Done."