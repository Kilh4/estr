# Developer commands on Windows. Every run writes its full output to artifacts/logs/<command>.log.
#   pwsh eng/dev.ps1 build        dotnet build Estr.sln -warnaserror
#   pwsh eng/dev.ps1 test         unit, architecture and integration tests (real PostgreSQL 18 in a Testcontainers container; start Docker Desktop), then golden tests
#   pwsh eng/dev.ps1 test-arch | test-int | test-golden
#   pwsh eng/dev.ps1 db-setup     create estr_dev, the application role, and the tenant "shabeel" (host shabeel.localhost)
#   pwsh eng/dev.ps1 api          run the API on http://localhost:5080
#   pwsh eng/dev.ps1 desktop      run the WPF program against the local API
# Passwords are read from user environment variables, never from files:
#   ESTR_DEV_PG_SUPERPASSWORD     the local PostgreSQL superuser password (set by the installer step); tests use it only with ESTR_TEST_PG_EXTERNAL=1
#   ESTR_APP_DB_PASSWORD          the application role password (created by db-setup if missing)
#   ESTR_DEV_ADMIN_PASSWORD       the dev user 'admin' of tenant shabeel (created by db-setup if missing)
param([Parameter(Mandatory = $true)][string]$Command)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$logs = Join-Path $root 'artifacts/logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

function UserEnv([string]$name) {
    $v = [Environment]::GetEnvironmentVariable($name, 'Process')
    if (-not $v) { $v = [Environment]::GetEnvironmentVariable($name, 'User') }
    return $v
}
$super = UserEnv 'ESTR_DEV_PG_SUPERPASSWORD'
if ($super) { $env:ESTR_TEST_PG_PASSWORD = $super; $env:PGPASSWORD = $super }

function Run([string]$name, [scriptblock]$block) {
    $log = Join-Path $logs "$name.log"
    "== $name $(Get-Date -Format o)" | Out-File $log -Encoding utf8
    & $block *>&1 | ForEach-Object { "$_" } | Out-File -FilePath $log -Append -Encoding utf8
    $code = $LASTEXITCODE
    "== exit $code" | Out-File $log -Append -Encoding utf8
    Write-Output "$name exit=$code log=$log"
    return $code
}

switch ($Command) {
    'build' { Run 'build' { dotnet build Estr.sln -warnaserror -nologo -v:minimal } | Out-Host }
    'test-unit' { Run 'test-unit' { dotnet test --project tests/Estr.UnitTests --output Detailed } | Out-Host }
    'test-arch' { Run 'test-arch' { dotnet test --project tests/Estr.ArchitectureTests --output Detailed } | Out-Host }
    'test-int' { Run 'test-int' { dotnet test --project tests/Estr.IntegrationTests --output Detailed } | Out-Host }
    'test-golden' { Run 'test-golden' { dotnet test --project tests/Estr.GoldenTests --output Detailed } | Out-Host }
    'test' {
        Run 'test-unit' { dotnet test --project tests/Estr.UnitTests --output Detailed } | Out-Host
        Run 'test-arch' { dotnet test --project tests/Estr.ArchitectureTests --output Detailed } | Out-Host
        Run 'test-int' { dotnet test --project tests/Estr.IntegrationTests --output Detailed } | Out-Host
        Run 'test-golden' { dotnet test --project tests/Estr.GoldenTests --output Detailed } | Out-Host
    }
    'db-setup' {
        if (-not (UserEnv 'ESTR_APP_DB_PASSWORD')) {
            # Windows PowerShell 5.1 runs on .NET Framework: RandomNumberGenerator.Create(), not .Fill()
            $bytes = New-Object byte[] 24; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
            [Environment]::SetEnvironmentVariable('ESTR_APP_DB_PASSWORD', (($bytes | ForEach-Object { $_.ToString('x2') }) -join ''), 'User')
        }
        if (-not (UserEnv 'ESTR_DEV_ADMIN_PASSWORD')) {
            $bytes = New-Object byte[] 18; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
            [Environment]::SetEnvironmentVariable('ESTR_DEV_ADMIN_PASSWORD', ('Estr-' + (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')), 'User')
        }
        $env:ESTR_DEV_ADMIN_PASSWORD = UserEnv 'ESTR_DEV_ADMIN_PASSWORD'
        $env:ESTR_APP_DB_PASSWORD = UserEnv 'ESTR_APP_DB_PASSWORD'
        $psql = 'C:\Program Files\PostgreSQL\18\bin\psql.exe'
        Run 'db-setup' {
            $exists = & $psql -h localhost -U postgres -d postgres -tAc "SELECT 1 FROM pg_database WHERE datname = 'estr_dev'"
            if (-not $exists) { & $psql -h localhost -U postgres -d postgres -c 'CREATE DATABASE estr_dev' }
            $cs = 'Host=localhost;Port=5432;Database=estr_dev;Username=postgres'
            dotnet run --project src/Hosts/Estr.Migrator -- apply --connection $cs --app-role estr_app --app-password-env ESTR_APP_DB_PASSWORD
            & $psql -h localhost -U postgres -d postgres -c 'GRANT CONNECT ON DATABASE estr_dev TO estr_app'
            $tenant = & $psql -h localhost -U postgres -d estr_dev -tAc "SELECT 1 FROM platform.tenants WHERE code = 'shabeel'"
            if (-not $tenant) { dotnet run --project src/Hosts/Estr.Migrator -- create-tenant --connection $cs --app-role estr_app --code shabeel --host shabeel.localhost --name 'شركة شبيل العربية للمقاولات المحدودة' }
            $admin = & $psql -h localhost -U postgres -d estr_dev -tAc "SELECT 1 FROM t_shabeel.users WHERE username_key = 'admin'"
            if (-not $admin) { dotnet run --project src/Hosts/Estr.Migrator -- create-user --connection $cs --code shabeel --username admin --name 'مدير النظام' --password-env ESTR_DEV_ADMIN_PASSWORD }
            dotnet run --project src/Hosts/Estr.Migrator -- grant-role --connection $cs --code shabeel --username admin --role system_administrator
            # Audit anchors (ADR-020). Development keeps the key and the anchors in the user's profile; production keeps the
            # key in a secret store and the anchors on storage the database host cannot change.
            $estrHome = Join-Path $env:LOCALAPPDATA 'Estr'
            $anchors = Join-Path $estrHome 'audit-anchors'
            $keyFile = Join-Path $estrHome 'audit-anchor-key.pem'
            $pubFile = Join-Path $estrHome 'audit-anchor-key.pub.pem'
            New-Item -ItemType Directory -Force -Path $anchors | Out-Null
            if (-not (Test-Path $keyFile)) { dotnet run --project src/Hosts/Estr.Migrator -- audit-key-new --out $keyFile --public-out $pubFile }
            [Environment]::SetEnvironmentVariable('Estr__Audit__AnchorDirectory', $anchors, 'User')
            [Environment]::SetEnvironmentVariable('Estr__Audit__AnchorKeyFile', $keyFile, 'User')
            dotnet run --project src/Hosts/Estr.Migrator -- audit-anchor --connection $cs --anchors $anchors --anchor-key $keyFile
            dotnet run --project src/Hosts/Estr.Migrator -- verify --connection $cs --anchors $anchors --anchor-key $pubFile
        } | Out-Host
    }
    'api' {
        $env:ESTR_APP_DB_PASSWORD = UserEnv 'ESTR_APP_DB_PASSWORD'
        $env:Estr__Audit__AnchorDirectory = UserEnv 'Estr__Audit__AnchorDirectory'
        $env:Estr__Audit__AnchorKeyFile = UserEnv 'Estr__Audit__AnchorKeyFile'
        dotnet run --project src/Hosts/Estr.Api
    }
    'desktop' { dotnet run --project src/Clients/Estr.Desktop }
    default { throw "unknown command '$Command'" }
}
