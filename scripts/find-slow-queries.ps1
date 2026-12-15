# Asks SQL Server which report queries cost the most (DEVELOPMENT ONLY: clears SQL Server's query cache).
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)

function Invoke-Sql($Sql) {
    $composeDir = @("C:\dev\enterpriseflow\backend", "C:\dev\enterpriseflow") | Where-Object {
        (Test-Path "$_\docker-compose.yml") -or (Test-Path "$_\docker-compose.yaml") -or (Test-Path "$_\compose.yml") -or (Test-Path "$_\compose.yaml")
    } | Select-Object -First 1
    Push-Location $composeDir
    $Sql | docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Dev_Passw0rd!" -C -d EnterpriseFlow -I -W -s " | "
    Pop-Location
}

# 1. Start with clean statistics, so we only see the report's queries.
$null = Invoke-Sql "DBCC FREEPROCCACHE WITH NO_INFOMSGS;"

# 2. Run the report 20 times.
$h = @{ Authorization = "Bearer $dana"; "X-Organization-Id" = "$acme" }
1..20 | ForEach-Object { $null = Invoke-WebRequest -Uri "$api/api/reports/overview" -Headers $h -UseBasicParsing }
"Report called 20 times. The most expensive queries:"
""

# 3. Ask SQL Server: which queries read the most pages, and how long did they take?
Invoke-Sql @'
SET NOCOUNT ON;
SELECT TOP 10
    CAST(qs.total_elapsed_time / 1000.0 / qs.execution_count AS decimal(10,1)) AS AvgMs,
    qs.execution_count AS Runs,
    qs.total_logical_reads / qs.execution_count AS AvgPagesRead,
    LEFT(SUBSTRING(q.stmt, CHARINDEX('FROM', q.stmt), 400), 170) AS QueryFromPart
FROM sys.dm_exec_query_stats qs
CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
CROSS APPLY (SELECT REPLACE(REPLACE(SUBSTRING(st.text, qs.statement_start_offset / 2 + 1,
        (CASE qs.statement_end_offset WHEN -1 THEN DATALENGTH(st.text) ELSE qs.statement_end_offset END
         - qs.statement_start_offset) / 2 + 1), CHAR(13), ' '), CHAR(10), ' ') AS stmt) q
WHERE st.text NOT LIKE '%dm_exec_query_stats%' AND st.text NOT LIKE '%OutboxMessages%'
ORDER BY qs.total_logical_reads DESC;
'@