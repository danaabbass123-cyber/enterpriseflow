# Demo helpers for testing the API from PowerShell (DEVELOPMENT ONLY: uses the local test accounts).
# Load in any new terminal with:  iex (Get-Content C:\dev\enterpriseflow\scripts\demo-helpers.ps1 -Raw)

$api = "http://localhost:5233"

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
    $o = (Invoke-Api GET "/api/me/organizations" $Token).Body | Where-Object { $_.name -eq $Name }
    $o.id
}

# Fresh logins (tokens live 15 minutes: run "Connect-Demo" again when you get 401s).
function Connect-Demo {
    $script:dana   = Get-Token "dana@acme.com"
    $script:ali    = Get-Token "ali@beta.com"
    $script:danaId = (Invoke-Api GET "/api/me" $script:dana).Body.id
    $script:aliId  = (Invoke-Api GET "/api/me" $script:ali).Body.id
    $script:acme   = Get-OrgId $script:dana "Acme Corp"
    $script:beta   = Get-OrgId $script:ali "Beta Ltd"
    "Logged in. Acme: $script:acme | Beta: $script:beta"
}

Connect-Demo