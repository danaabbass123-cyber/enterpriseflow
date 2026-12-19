# Day 13 admin part 1: the platform admin (DEVELOPMENT ONLY: local test accounts).
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)

function Try-Login($Email, $Password) {
    if (-not $Password) { $Password = 'Secret12345' }
    $body = @{ email = $Email; password = $Password } | ConvertTo-Json
    try {
        $null = Invoke-RestMethod -Method Post -Uri ($api + '/api/auth/login') -ContentType 'application/json' -Body $body
        return 200
    } catch {
        return [int]$_.Exception.Response.StatusCode
    }
}
$reason = @{ reason = 'Demo: testing the platform admin' }
$noReason = @{ reason = ' ' }

# ---------- two worlds ----------
$s1 = (Invoke-Api GET '/api/platform/organizations' $ali $null).Status
'1. Ali (not a platform admin) opens the platform:   ' + $s1
''
'2. Dana (platform admin) sees all companies, numbers only:'
(Invoke-Api GET '/api/platform/organizations' $dana $null).Body | Format-Table name, memberCount, projectCount, taskCount, lastActivityAt, isSuspended, ownerEmail -AutoSize
$s3 = (Invoke-Api GET '/api/projects' $dana $beta).Status
'3. Dana opens Beta projects (she is not a member):  ' + $s3

# ---------- suspend a company ----------
$s4 = (Invoke-Api POST ('/api/platform/organizations/' + $beta + '/suspend') $dana $null $noReason).Status
'4. Suspend Beta WITHOUT a reason:                   ' + $s4
$s5 = (Invoke-Api POST ('/api/platform/organizations/' + $beta + '/suspend') $dana $null $reason).Status
'5. Suspend Beta with a reason:                      ' + $s5
$s6 = (Invoke-Api GET '/api/projects' $ali $beta).Status
'6. Ali (Owner of Beta) opens Beta projects:         ' + $s6
$s7 = (Invoke-Api GET '/api/projects' $ali $acme).Status
'7. Ali still works normally in Acme:                ' + $s7
$s8 = (Invoke-Api POST ('/api/platform/organizations/' + $beta + '/reactivate') $dana $null $reason).Status
'8. Reactivate Beta:                                 ' + $s8
$s9 = (Invoke-Api GET '/api/projects' $ali $beta).Status
'9. Ali opens Beta projects again:                   ' + $s9
''
'10. Beta OWN audit log shows what the platform did:'
$betaLog = (Invoke-Api GET '/api/audit-logs?pageSize=10' $ali $beta).Body.items | Where-Object { $_.entityType -eq 'Organization' }
$betaLog | Format-Table createdAt, userName, action, @{ n = 'changes'; e = { $_.changes | ConvertTo-Json -Compress } } -AutoSize

# ---------- users ----------
$aliUser = @((Invoke-Api GET '/api/platform/users?search=ali@beta' $dana $null).Body)[0]
'11. Find Ali: ' + $aliUser.email + ' | status ' + $aliUser.status + ' | member of ' + $aliUser.organizationCount + ' organizations'
$s12 = (Invoke-Api POST ('/api/platform/users/' + $danaId + '/disable') $dana $null $reason).Status
'12. Dana tries to disable HERSELF:                   ' + $s12
$s13 = (Invoke-Api POST ('/api/platform/users/' + $aliUser.id + '/disable') $dana $null $reason).Status
'13. Disable Ali:                                     ' + $s13
'14. Ali tries to log in:                             ' + (Try-Login 'ali@beta.com')
$s15 = (Invoke-Api POST ('/api/platform/users/' + $aliUser.id + '/enable') $dana $null $reason).Status
'15. Enable Ali:                                      ' + $s15
'16. Ali logs in:                                     ' + (Try-Login 'ali@beta.com')
''
'Waiting 60 seconds, so the login rate limit (10 per minute) starts fresh...'
Start-Sleep -Seconds 60
1..5 | ForEach-Object { $null = Try-Login 'ali@beta.com' 'WrongPassword!' }
'17. After 5 wrong passwords, Ali (correct password): ' + (Try-Login 'ali@beta.com')
$s18 = (Invoke-Api POST ('/api/platform/users/' + $aliUser.id + '/unlock') $dana $null $reason).Status
'18. Unlock Ali:                                      ' + $s18
'19. Ali logs in:                                     ' + (Try-Login 'ali@beta.com')
''
'20. System health:'
(Invoke-Api GET '/api/platform/health' $dana $null).Body | Format-List
'21. The platform audit log:'
(Invoke-Api GET '/api/platform/audit' $dana $null).Body | Format-Table createdAt, actorName, action, targetName, reason -AutoSize