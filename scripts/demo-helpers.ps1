# Demo helpers (DEVELOPMENT ONLY: local test accounts). Load with:
#   iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)
$ProgressPreference = 'SilentlyContinue'
$global:api = "http://localhost:5233"

function Invoke-Api($Method, $Path, $Token, $Org, $Body, $Extra = @{}) {
    $headers = @{ Authorization = "Bearer $Token" } + $Extra
    if ($Org) { $headers["X-Organization-Id"] = "$Org" }
    $params = @{ Method = $Method; Uri = "$api$Path"; Headers = $headers; ContentType = "application/json"; UseBasicParsing = $true }
    if ($Body) { $params["Body"] = ($Body | ConvertTo-Json -Depth 5) }
    try {
        $r = Invoke-WebRequest @params
        [pscustomobject]@{ Status = [int]$r.StatusCode; Body = $(if ($r.Content) { $r.Content | ConvertFrom-Json } else { $null }) }
    } catch {
        $text = $_.ErrorDetails.Message
        if (-not $text -and $_.Exception.Response) {
            $reader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
            $reader.BaseStream.Position = 0
            $reader.DiscardBufferedData()
            $text = $reader.ReadToEnd()
        }
        [pscustomobject]@{ Status = [int]$_.Exception.Response.StatusCode; Body = $text }
    }
}
function Get-Token($Email) {
    $body = @{ email = $Email; password = "Secret12345" } | ConvertTo-Json
    (Invoke-RestMethod -Method Post -Uri "$api/api/auth/login" -ContentType "application/json" -Body $body).accessToken
}
function Get-OrgId($Token, $Name) {
    ((Invoke-Api GET "/api/me/organizations" $Token).Body | Where-Object { $_.name -eq $Name }).id
}
# Tokens live 15 minutes: run Connect-Demo again when you get 401s.
function Connect-Demo {
    $global:dana   = Get-Token "dana@acme.com"
    $global:ali    = Get-Token "ali@beta.com"
    $global:danaId = (Invoke-Api GET "/api/me" $global:dana).Body.id
    $global:aliId  = (Invoke-Api GET "/api/me" $global:ali).Body.id
    $global:acme   = Get-OrgId $global:dana "Acme Corp"
    $global:beta   = Get-OrgId $global:ali "Beta Ltd"
    "Logged in. Acme: $global:acme | Beta: $global:beta"
}
Connect-Demo