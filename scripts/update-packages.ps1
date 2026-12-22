Set-Location C:\dev\enterpriseflow\backend

$infra = 'src/EnterpriseFlow.Infrastructure'
$api   = 'src/EnterpriseFlow.Api'
$tests = 'tests/EnterpriseFlow.IntegrationTests'

# Security fixes
dotnet add $infra package MailKit --version 4.18.2
dotnet add $infra package Microsoft.Extensions.Identity.Core --version 10.0.16
dotnet add $infra package Microsoft.Bcl.Cryptography --version 10.0.16   # pin: brought in by SqlClient/JwtBearer
dotnet add $tests package Microsoft.AspNetCore.SignalR.Client --version 10.0.16

# Keep every Microsoft package on the same patch version
dotnet add $infra package Microsoft.EntityFrameworkCore.SqlServer --version 10.0.16
dotnet add $infra package Microsoft.Extensions.Caching.StackExchangeRedis --version 10.0.16
dotnet add $infra package Microsoft.Extensions.Hosting.Abstractions --version 10.0.16
dotnet add $api package Microsoft.AspNetCore.Authentication.JwtBearer --version 10.0.16
dotnet add $api package Microsoft.AspNetCore.OpenApi --version 10.0.16
dotnet add $api package Microsoft.EntityFrameworkCore.Design --version 10.0.16
dotnet add $api package Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore --version 10.0.16
dotnet add $tests package Microsoft.AspNetCore.Mvc.Testing --version 10.0.16

Write-Host 'Package updates finished' -ForegroundColor Green