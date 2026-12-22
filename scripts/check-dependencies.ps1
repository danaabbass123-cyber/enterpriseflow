$root = 'C:\dev\enterpriseflow'
$problems = 0

Write-Host '== Backend: NuGet packages ==' -ForegroundColor Cyan
Push-Location "$root\backend"
$out = dotnet list package --vulnerable --include-transitive 2>&1 | Out-String
$dotnetExit = $LASTEXITCODE
Pop-Location
Write-Host $out
if ($dotnetExit -ne 0) {
    Write-Host 'dotnet list package FAILED (see the message above)' -ForegroundColor Red
    $problems++
} elseif ($out -match 'has the following vulnerable packages') {
    Write-Host 'Vulnerable NuGet packages found' -ForegroundColor Red
    $problems++
} else {
    Write-Host 'No vulnerable NuGet packages' -ForegroundColor Green
}

Write-Host ''
Write-Host '== Frontend: npm packages ==' -ForegroundColor Cyan
Push-Location "$root\frontend"
npm audit --audit-level=high
$npmExit = $LASTEXITCODE
Pop-Location
if ($npmExit -ne 0) {
    Write-Host 'npm audit found high or critical problems' -ForegroundColor Red
    $problems++
} else {
    Write-Host 'No high or critical npm problems' -ForegroundColor Green
}

Write-Host ''
if ($problems -eq 0) { Write-Host 'ALL CLEAR' -ForegroundColor Green }
else { Write-Host "$problems check(s) need attention" -ForegroundColor Red }