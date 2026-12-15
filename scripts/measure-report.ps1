# Calls the report 20 times per situation (after 1 warm-up call) and shows the median and the worst time.
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)

function Measure-Report($Name, $Query) {
    $h = @{ Authorization = "Bearer $dana"; "X-Organization-Id" = "$acme" }
    $null = Invoke-WebRequest -Uri "$api/api/reports/overview$Query" -Headers $h -UseBasicParsing   # warm-up, not counted
    $server = @(); $total = @()
    for ($i = 0; $i -lt 20; $i++) {
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $r = Invoke-WebRequest -Uri "$api/api/reports/overview$Query" -Headers $h -UseBasicParsing
        $watch.Stop()
        $server += [int](($r.Headers['Server-Timing'] -split 'dur=')[1])
        $total  += [int]$watch.ElapsedMilliseconds
    }
    $s = $server | Sort-Object; $t = $total | Sort-Object
    [pscustomobject]@{ Situation = $Name; ServerMedian = $s[10]; ServerWorst = $s[-1]; TotalMedian = $t[10]; TotalWorst = $t[-1] }
}

$engineering = ((Invoke-Api GET "/api/departments" $dana $acme).Body | Where-Object { $_.name -eq "Engineering" }).id
$yearAgo = (Get-Date).AddDays(-365).ToString("yyyy-MM-dd")

$report = (Invoke-Api GET "/api/reports/overview" $dana $acme).Body
"Data: overdue tasks $($report.cards.overdueTasks) | completions in the chart $(($report.completions | Measure-Object count -Sum).Sum) | teams $($report.workload.Count)"
""
@(
    Measure-Report "Everything, last 12 weeks" ""
    Measure-Report "Everything, last year" "?from=$yearAgo"
    Measure-Report "Engineering (+ Frontend)" "?departmentId=$engineering"
    Measure-Report "Member = Ali" "?memberId=$aliId"
) | Format-Table -AutoSize
"Times in milliseconds. Target (spec 4.6): under 300."