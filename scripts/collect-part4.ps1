$root = 'C:\dev\enterpriseflow'
$out  = "$root\part4-files.txt"
$testDir = "$root\backend\tests\EnterpriseFlow.IntegrationTests"

$all = Get-ChildItem $testDir -Recurse -Filter *.cs | Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' }

"==== LIST OF INTEGRATION TEST FILES ====" | Set-Content $out
$all | ForEach-Object { $_.FullName.Replace($root, '') } | Add-Content $out

# Helpers / fixtures (files not ending in Tests.cs) + two example test files
$wanted = $all | Where-Object { $_.Name -notlike '*Tests.cs' -or $_.Name -like 'PlatformAdminTests.cs' -or $_.Name -like '*Attach*' }

# Frontend: test setup + the API client (where ApiError lives)
$front = @("$root\frontend\package.json", "$root\frontend\vite.config.ts")
$apiError = Get-ChildItem "$root\frontend\src" -Recurse -Include *.ts, *.tsx | Select-String -Pattern 'class ApiError' -List | ForEach-Object { $_.Path }
$front += $apiError

foreach ($f in @($wanted.FullName) + $front) {
    if ($f -and (Test-Path $f)) {
        "" | Add-Content $out
        "==== $($f.Replace($root, '')) ====" | Add-Content $out
        Get-Content $f -Raw | Add-Content $out
    }
}
Write-Host "Saved to $out" -ForegroundColor Green