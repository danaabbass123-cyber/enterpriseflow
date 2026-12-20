# Day 13 admin part 2: the organization admin overview (DEVELOPMENT ONLY).
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)

function Show-Overview($Token, $Org, $Title) {
    $o = (Invoke-Api GET '/api/admin/overview' $Token $Org).Body
    ''
    '===== ' + $Title + ': ' + $o.organizationName + ' ====='
    'Active members: ' + $o.activeMembers
    $o.membersByRole | Format-Table role, count -AutoSize
    'Pending invitations: ' + $o.pendingInvitations + ' | expired, never accepted: ' + $o.expiredInvitations
    $o.nextInvitations | Format-Table email, role, expiresAt -AutoSize
    'Departments: ' + $o.departments + ' | members without a department: ' + $o.membersWithoutDepartment
    'Members without a manager (cannot submit leave requests): ' + $o.membersWithoutManager + ' -> ' + ($o.peopleWithoutManager -join ', ')
    'Files: ' + $o.attachments + ' (' + [math]::Round($o.attachmentBytes / 1KB, 1) + ' KB)'
    'Latest admin actions:'
    $o.recentAdminActions | Format-Table at, userName, action -AutoSize
}

# 1. Dana (Owner of Acme)
Show-Overview $dana $acme 'Dana in Acme'

# 2. An invitation: the pending count goes up by 1
$email = 'newhire' + (Get-Random) + '@acme.com'
$invite = Invoke-Api POST ('/api/organizations/' + $acme + '/invites') $dana $acme @{ email = $email; roleId = '00000000-0000-0000-0000-000000000004' }
'2. Invite ' + $email + ': ' + $invite.Status
$after = (Invoke-Api GET '/api/admin/overview' $dana $acme).Body
'   Pending invitations now: ' + $after.pendingInvitations

# 3. Ali is a Member in Acme: no org.manage
'3. Ali (Member) opens Acme overview: ' + (Invoke-Api GET '/api/admin/overview' $ali $acme).Status

# 4. Ali is the Owner of Beta: he gets BETA's overview, never Acme's
Show-Overview $ali $beta 'Ali in Beta'