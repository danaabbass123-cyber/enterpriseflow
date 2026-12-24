# Day 14: names and settings for the Azure deployment.
# This file has NO secrets, so it can be committed: it documents our infrastructure.
$rg        = 'enterpriseflow-rg'
$location  = 'francecentral'
$sqlServer = 'ef-sql-dana26'        # must be unique in all of Azure
$sqlDb     = 'enterpriseflow'
$sqlAdmin  = 'efadmin'
$storage   = 'efdana26files'        # unique in all of Azure, lowercase letters/digits only
$envName   = 'enterpriseflow-env'
$appName   = 'enterpriseflow'
$ghUser    = 'danaabbass123-cyber'
$image     = "ghcr.io/$ghUser/enterpriseflow"

# Secrets live OUTSIDE the repository, in your Windows user folder. Created once, reused afterwards.
$secretsFile = Join-Path $HOME 'enterpriseflow-azure-secrets.json'
if (-not (Test-Path $secretsFile)) {
    function New-Secret([int]$length) {
        # Cryptographically secure random bytes, not Get-Random.
        $chars = [char[]]'ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789'
        $bytes = New-Object byte[] $length
        [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
        -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
    }
    [pscustomobject]@{
        SqlPassword   = (New-Secret 24) + 'Aa1!'
        JwtSigningKey = New-Secret 64
    } | ConvertTo-Json | Set-Content $secretsFile
    Write-Host "Created $secretsFile - keep it private, never commit or share it." -ForegroundColor Yellow
}
$secrets = Get-Content $secretsFile -Raw | ConvertFrom-Json
$sqlConnection = "Server=tcp:$sqlServer.database.windows.net,1433;Initial Catalog=$sqlDb;User ID=$sqlAdmin;" +
                 "Password=$($secrets.SqlPassword);Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;"