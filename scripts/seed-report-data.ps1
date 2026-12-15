# SEED: adds 10 "Load test" projects and 5,000 tasks (with history) to Acme, for measuring the dashboard.
# DEVELOPMENT ONLY. The tasks part is safe to run twice: the second run does nothing.
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)
"=== SEED STARTED ==="

1..10 | ForEach-Object { $null = Invoke-Api POST "/api/projects" $dana $acme @{ name = "Load test $_" } }
"Projects ready."

$sql = @'
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS, ANSI_PADDING, ANSI_WARNINGS, ARITHABORT, CONCAT_NULL_YIELDS_NULL, QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
GO
DECLARE @org uniqueidentifier = '__ORG__';
DECLARE @dana uniqueidentifier = '__DANA__';
DECLARE @now datetime2 = SYSUTCDATETIME();
DECLARE @today date = CAST(@now AS date);

IF EXISTS (SELECT 1 FROM Tasks WHERE OrganizationId = @org AND Title LIKE N'LT task %')
BEGIN
    PRINT 'Already seeded: nothing to do.';
    RETURN;
END;

DECLARE @projects TABLE (n int IDENTITY(0,1), Id uniqueidentifier);
INSERT @projects (Id) SELECT Id FROM Projects WHERE OrganizationId = @org AND Name LIKE N'Load test %' AND IsDeleted = 0;
DECLARE @projectCount int = (SELECT COUNT(*) FROM @projects);

DECLARE @people TABLE (n int IDENTITY(0,1), UserId uniqueidentifier);
INSERT @people (UserId) SELECT DISTINCT UserId FROM OrganizationMembers WHERE OrganizationId = @org;
DECLARE @peopleCount int = (SELECT COUNT(*) FROM @people);

IF @projectCount = 0 OR @peopleCount = 0
BEGIN
    RAISERROR('No Load test projects or no members found.', 16, 1);
    RETURN;
END;

-- One row per task with its random "dice rolls", saved first so every value stays the same below.
;WITH numbers AS (
    SELECT TOP (5000) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS i
    FROM sys.all_objects a CROSS JOIN sys.all_objects b)
SELECT i,
       NEWID() AS Id,
       ABS(CHECKSUM(NEWID()) % 100) AS StatusRoll,
       ABS(CHECKSUM(NEWID()) % 100) AS PriorityRoll,
       ABS(CHECKSUM(NEWID()) % 1000) AS PersonRoll,
       ABS(CHECKSUM(NEWID()) % 1000) AS ProjectRoll,
       ABS(CHECKSUM(NEWID()) % 121) - 60 AS DueOffset,
       ABS(CHECKSUM(NEWID()) % (90 * 1440)) AS CreatedMinutesAgo,
       ABS(CHECKSUM(NEWID()) % 1000000) AS DoneRoll
INTO #seed FROM numbers;

BEGIN TRANSACTION;

INSERT INTO Tasks (Id, OrganizationId, ProjectId, Title, Description, Status, Priority, AssigneeId, DueDate,
                   SortOrder, CreatedById, CreatedAt, UpdatedAt, IsDeleted)
SELECT s.Id, @org, p.Id, CONCAT(N'LT task ', s.i), NULL,
       CASE WHEN s.StatusRoll < 45 THEN N'Done' WHEN s.StatusRoll < 70 THEN N'InProgress' ELSE N'Todo' END,
       CASE WHEN s.PriorityRoll < 25 THEN N'High' WHEN s.PriorityRoll < 75 THEN N'Medium' ELSE N'Low' END,
       CASE WHEN s.PersonRoll % 10 = 0 THEN NULL ELSE m.UserId END,
       DATEADD(day, s.DueOffset, @today),
       s.i, @dana,
       DATEADD(minute, -s.CreatedMinutesAgo, @now), DATEADD(minute, -s.CreatedMinutesAgo, @now), 0
FROM #seed s
JOIN @projects p ON p.n = s.ProjectRoll % @projectCount
JOIN @people m ON m.n = s.PersonRoll % @peopleCount;

INSERT INTO TaskActivities (Id, OrganizationId, TaskId, UserId, Kind, Field, OldValue, NewValue, CreatedAt)
SELECT NEWID(), @org, t.Id, @dana, N'Created', NULL, NULL, t.Title, t.CreatedAt
FROM Tasks t JOIN #seed s ON s.Id = t.Id;

INSERT INTO TaskActivities (Id, OrganizationId, TaskId, UserId, Kind, Field, OldValue, NewValue, CreatedAt)
SELECT NEWID(), @org, t.Id, COALESCE(t.AssigneeId, @dana), N'Changed', N'Status', N'InProgress', N'Done',
       DATEADD(minute, -(s.DoneRoll % (s.CreatedMinutesAgo + 1)), @now)
FROM Tasks t JOIN #seed s ON s.Id = t.Id
WHERE t.Status = N'Done';

COMMIT;

SELECT (SELECT COUNT(*) FROM Tasks WHERE OrganizationId = @org) AS TasksInAcme,
       (SELECT COUNT(*) FROM TaskActivities WHERE OrganizationId = @org) AS HistoryRowsInAcme;
'@
$sql = $sql.Replace('__ORG__', "$acme").Replace('__DANA__', "$danaId")

$composeDir = @("C:\dev\enterpriseflow\backend", "C:\dev\enterpriseflow") | Where-Object {
    (Test-Path "$_\docker-compose.yml") -or (Test-Path "$_\docker-compose.yaml") -or (Test-Path "$_\compose.yml") -or (Test-Path "$_\compose.yaml")
} | Select-Object -First 1
Push-Location $composeDir
$sql | docker compose exec -T sqlserver /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -P "Dev_Passw0rd!" -C -d EnterpriseFlow -I -b
$exitCode = $LASTEXITCODE
Pop-Location
if ($exitCode -eq 0) { "=== SEED FINISHED ===" } else { "=== SEED FAILED: read the error above ===" }