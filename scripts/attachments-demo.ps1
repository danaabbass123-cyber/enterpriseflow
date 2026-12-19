# Day 13 part 1: uploads, the 6 rules, downloads and isolation (DEVELOPMENT ONLY).
iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)

# Sends one file with curl.exe (multipart form, field "file"). -Name overrides the file name the server sees.
function Send-File($Token, $Org, $TaskId, $Path, $Name) {
    $field = if ($Name) { "file=@$Path;filename=$Name" } else { "file=@$Path" }
    $out = @(curl.exe -s -w "`n%{http_code}" -H "Authorization: Bearer $Token" -H "X-Organization-Id: $Org" -F $field "$api/api/tasks/$TaskId/attachments")
    $status = [int]$out[-1]
    $text = ($out | Select-Object -SkipLast 1) -join "`n"
    $body = $null
    try { $body = $text | ConvertFrom-Json } catch { $body = $text }
    [pscustomobject]@{ Status = $status; Body = $body }
}
function Show-Error($r) { if ($r.Body.errors) { $r.Body.errors.file[0] } else { "" } }

# ---------- test files ----------
$dir = "$env:TEMP\ef-demo"
$null = New-Item -ItemType Directory -Force $dir
[IO.File]::WriteAllText("$dir\plan.pdf", "%PDF-1.4`n% EnterpriseFlow demo`n%%EOF`n")
[IO.File]::WriteAllText("$dir\notes.txt", "Meeting notes: launch on Friday.")
[IO.File]::WriteAllBytes("$dir\photo.png", [byte[]]((0x4D, 0x5A) + (New-Object byte[] 200)))   # starts with MZ = a program
$big = New-Object byte[] 11010048; [Text.Encoding]::ASCII.GetBytes("%PDF-").CopyTo($big, 0)
[IO.File]::WriteAllBytes("$dir\big.pdf", $big)                                                  # 10.5 MB
[IO.File]::WriteAllBytes("$dir\huge.pdf", (New-Object byte[] (12MB)))                          # 12 MB

# ---------- a task to attach to ----------
$project = (Invoke-Api POST "/api/projects" $dana $acme @{ name = "Attachments demo $(Get-Random)" }).Body
$task = (Invoke-Api POST "/api/tasks" $dana $acme @{ projectId = $project.id; title = "Prepare the launch" }).Body

# ---------- the 6 rules ----------
$pdf = Send-File $dana $acme $task.id "$dir\plan.pdf"
"1. A real PDF:                     $($pdf.Status) | stored as $($pdf.Body.contentType)"
$txt = Send-File $dana $acme $task.id "$dir\notes.txt"
"2. A text file:                    $($txt.Status)"
$exe = Send-File $dana $acme $task.id "$dir\photo.png"
"3. 'photo.png' that is a program:  $($exe.Status) | $(Show-Error $exe)"
$fake = Send-File $dana $acme $task.id "$dir\plan.pdf" "plan.png"
"4. A PDF named .png:               $($fake.Status)"
$tooBig = Send-File $dana $acme $task.id "$dir\big.pdf"
"5. 10.5 MB:                        $($tooBig.Status) | $(Show-Error $tooBig)"
$huge = Send-File $dana $acme $task.id "$dir\huge.pdf"
"6. 12 MB (stopped before reading): $($huge.Status)"
$sneaky = Send-File $dana $acme $task.id "$dir\notes.txt" "../../evil.txt"
"7. Name '../../evil.txt':          $($sneaky.Status) | saved as '$($sneaky.Body.fileName)'"

""
"The task's attachments:"
(Invoke-Api GET "/api/tasks/$($task.id)/attachments" $dana $acme).Body | Format-Table fileName, contentType, sizeBytes, uploadedByName -AutoSize

# ---------- downloads ----------
$h = @{ Authorization = "Bearer $dana"; "X-Organization-Id" = "$acme" }
$r = Invoke-WebRequest -Uri "$api/api/attachments/$($pdf.Body.id)/download" -Headers $h -UseBasicParsing
$firstBytes = [Text.Encoding]::ASCII.GetString($r.RawContentStream.ToArray(), 0, 8)
"8. Download:  $($r.StatusCode) | starts with '$firstBytes'"
"   Content-Disposition:    $($r.Headers['Content-Disposition'])"
"   X-Content-Type-Options: $($r.Headers['X-Content-Type-Options'])"
"9. Ali, working in Beta, downloads Acme's file:   $((Invoke-Api GET "/api/attachments/$($pdf.Body.id)/download" $ali $beta).Status)"

# ---------- delete ----------
"10. Ali (Member, not the uploader) deletes it:    $((Invoke-Api DELETE "/api/attachments/$($pdf.Body.id)" $ali $acme).Status)"
"11. Dana (the uploader) deletes it:               $((Invoke-Api DELETE "/api/attachments/$($pdf.Body.id)" $dana $acme).Status)"
"12. Download after delete:                        $((Invoke-Api GET "/api/attachments/$($pdf.Body.id)/download" $dana $acme).Status)"

""
"The task's history:"
(Invoke-Api GET "/api/tasks/$($task.id)/history" $dana $acme).Body | Format-Table userName, kind, oldValue, newValue -AutoSize