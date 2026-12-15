# Shows a cache miss, a cache hit, and that a change clears the cache (fresh numbers, never stale ones).
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)
$h = @{ Authorization = "Bearer $dana"; "X-Organization-Id" = "$acme" }
function Get-Report {
    $r = Invoke-WebRequest -Uri "$api/api/reports/overview" -Headers $h -UseBasicParsing
    [pscustomobject]@{ Ms = ($r.Headers['Server-Timing'] -split 'dur=')[1]; Overdue = ($r.Content | ConvertFrom-Json).cards.overdueTasks }
}

$null = Invoke-Api POST "/api/projects" $dana $acme @{ name = "Cache demo $(Get-Random)" } # a change first = a clean start
$a = Get-Report; "1. First call (computed by SQL): $($a.Ms) ms | overdue $($a.Overdue)"
$b = Get-Report; "2. Same report again (Redis):     $($b.Ms) ms | overdue $($b.Overdue)"

$project = (Invoke-Api POST "/api/projects" $dana $acme @{ name = "Cache demo $(Get-Random)" }).Body
$late = (Get-Date).AddDays(-2).ToString("yyyy-MM-dd")
$null = Invoke-Api POST "/api/tasks" $dana $acme @{ projectId = $project.id; title = "Cache demo late task"; dueDate = $late }
$c = Get-Report; "3. After adding an overdue task:  $($c.Ms) ms | overdue $($c.Overdue)  (must be $($b.Overdue + 1))"
$d = Get-Report; "4. Again (Redis, fresh numbers):  $($d.Ms) ms | overdue $($d.Overdue)"