# One command to get the marketplace running on a new Windows machine. Needs only Docker Desktop.
#   .\setup.ps1
# Run it again any time to update: your data is kept.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

docker compose version *> $null
if ($LASTEXITCODE -ne 0) { throw 'Docker with the compose plugin is needed: https://docs.docker.com/get-docker/' }

if (-not (Test-Path .env)) {
    Copy-Item .env.example .env
    Write-Host 'Created .env from .env.example (edit it to change ports, passwords or the AI model).'
}

Write-Host 'Building and starting. The first run downloads images and demo photos: a few minutes.'
docker compose up -d --build --wait
if ($LASTEXITCODE -ne 0) { throw 'docker compose failed, see the messages above.' }

# A setting from the environment (it wins, like in docker compose), otherwise from .env, read the way
# docker compose reads it: quotes around the value are removed, and in a value without quotes " #"
# starts a comment ("DEMO_DATA=false   # no test accounts" is false).
$settings = @{}
Get-Content .env | Where-Object { $_ -match '^\s*([A-Za-z_]+)=(.*)$' } | ForEach-Object {
    $name = $Matches[1]
    $value = $Matches[2].Trim()
    if ($value -match '^"([^"]*)"' -or $value -match "^'([^']*)'") { $value = $Matches[1] }
    else { $value = ($value -replace '\s#.*$', '').Trim() }
    $settings[$name] = $value
}
function Setting($name, $default) {
    $value = [Environment]::GetEnvironmentVariable($name)
    if (-not $value) { $value = $settings[$name] }
    if ($value) { $value } else { $default }
}

$site = Setting 'SITE_ADDRESS' ':80'
$url = if ($site.StartsWith(':')) { "http://localhost:$(Setting 'HTTP_PORT' '8080')" } else { "https://$site" }

Write-Host ''
Write-Host "Marketplace is running: $url"
if ((Setting 'DEMO_DATA' 'true') -ne 'false') {
    Write-Host "Test accounts (password $(Setting 'DEMO_PASSWORD' 'Passw0rd!')): seller, premium, admin"
}
Write-Host 'Stop it with: docker compose down'
