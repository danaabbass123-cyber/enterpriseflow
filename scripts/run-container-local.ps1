# Runs the production image on this laptop, against the local docker compose services.
$api = 'C:\dev\enterpriseflow\backend\src\EnterpriseFlow.Api'

function Read-Json($path) {
    if (Test-Path $path) { Get-Content $path -Raw | ConvertFrom-Json } else { $null }
}
$settings = Read-Json "$api\appsettings.json"
$dev = Read-Json "$api\appsettings.Development.json"

# User secrets (dotnet user-secrets), if the project uses them.
$secrets = @{}
dotnet user-secrets list --project $api 2>$null | ForEach-Object {
    if ($_ -match '^\s*(.+?)\s*=\s*(.*)$') { $secrets[$Matches[1]] = $Matches[2] }
}

# Find a setting: user secrets first, then Development, then appsettings.json (like ASP.NET does).
function Find-Setting($key, $section, $name) {
    if ($secrets[$key]) { return $secrets[$key] }
    if ($dev -and $dev.$section.$name) { return $dev.$section.$name }
    if ($settings -and $settings.$section.$name) { return $settings.$section.$name }
    return $null
}

$conn = Find-Setting 'ConnectionStrings:Default' 'ConnectionStrings' 'Default'
if (-not $conn) { throw 'Could not find ConnectionStrings:Default in appsettings, appsettings.Development or user-secrets.' }

# Inside a container, "localhost" is the container itself: use the laptop instead.
$db = $conn -replace 'localhost|127\.0\.0\.1|\(local\)', 'host.docker.internal'
Write-Host "Database: $($db -replace '(?i)(password|pwd)=[^;]*', '$1=***')" -ForegroundColor Cyan

$signingKey = Find-Setting 'Jwt:SigningKey' 'Jwt' 'SigningKey'
if (-not $signingKey) { $signingKey = 'local-container-test-signing-key-0123456789-abcdef' }

# Azurite's public, well-known development key (not a secret).
$blobs = 'DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;' +
         'AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;' +
         'BlobEndpoint=http://host.docker.internal:10000/devstoreaccount1;'

docker run --rm -p 8080:8080 `
  -e ASPNETCORE_ENVIRONMENT=Production `
  -e "ConnectionStrings__Default=$db" `
  -e "ConnectionStrings__Redis=host.docker.internal:6379" `
  -e "ConnectionStrings__Blobs=$blobs" `
  -e "Jwt__SigningKey=$signingKey" `
  -e "Outbox__Enabled=false" `
  enterpriseflow:local