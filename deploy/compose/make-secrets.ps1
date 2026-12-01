# Creates the development/staging secrets of the Compose stack as FILES in deploy/compose/secrets/ (never env vars, never committed).
# The Linux twin is make-secrets.sh; both write the same files (the list and who reads each one is at the top of make-secrets.sh).
# Safe to run twice: an existing file is kept. To change the database passwords, delete the files AND the volume (`down -v`).
# The audit anchor key is NEVER replaced: a new key would orphan every anchor the old one signed (ADR-020).
# Windows: the folder's ACL is reduced to the current user (no inherited access). Docker Desktop shows the files to containers as 0777
# root whatever the ACL, so this layout is for development only; production keeps secrets in a secret store (deploy/README.md).
# Needs the .NET SDK (the key and the verifier are made by the Migrator itself). Nothing is printed except file names.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$root = Split-Path -Parent (Split-Path -Parent $here)
$secrets = Join-Path $here 'secrets'
$migratorProject = Join-Path $root 'src/Hosts/Estr.Migrator'

$envFile = Join-Path $here '.env'
if ((Test-Path $envFile) -and (Select-String -Path $envFile -Pattern '^(POSTGRES_PASSWORD|ESTR_APP_DB_PASSWORD)=' -Quiet)) {
    throw "$envFile still holds passwords from the old layout. Delete it (secrets are files now; .env.example lists the settings)."
}

function New-Secret([int]$bytes) {
    # Windows PowerShell 5.1 runs on .NET Framework: RandomNumberGenerator.Create(), not .Fill()
    $buffer = New-Object byte[] $bytes
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($buffer) } finally { $rng.Dispose() }
    return (($buffer | ForEach-Object { $_.ToString('x2') }) -join '')
}

function New-PasswordFile([string]$name) {
    $path = Join-Path $secrets $name
    if (Test-Path $path) { Write-Output "kept $name"; return }
    [IO.File]::WriteAllText($path, (New-Secret 24), (New-Object Text.UTF8Encoding($false)))
    Write-Output "wrote $name"
}

function Invoke-Migrator([string[]]$arguments) {
    & dotnet run --project $migratorProject -- @arguments
    if ($LASTEXITCODE -ne 0) { throw "Estr.Migrator $($arguments[0]) failed with exit code $LASTEXITCODE" }
}

New-Item -ItemType Directory -Force -Path $secrets | Out-Null
# Only the current user (and SYSTEM, which Docker Desktop's file sharing needs) can open the folder; nothing inherited from the repository.
& icacls $secrets /inheritance:r /grant:r "$($env:USERNAME):(OI)(CI)F" /grant:r "SYSTEM:(OI)(CI)F" | Out-Null
if ($LASTEXITCODE -ne 0) { throw "icacls could not restrict $secrets" }

New-PasswordFile 'postgres-superuser.password'
New-PasswordFile 'estr-migrator.password'
New-PasswordFile 'estr-app-db.password'
$migratorPassword = Join-Path $secrets 'estr-migrator.password'
$scram = Join-Path $secrets 'estr-migrator.scram'
if (-not (Test-Path $scram) -or ((Get-Item $migratorPassword).LastWriteTimeUtc -gt (Get-Item $scram).LastWriteTimeUtc)) {
    if (Test-Path $scram) { Remove-Item $scram -Confirm:$false }
    Invoke-Migrator @('scram-verifier', '--password-file', $migratorPassword, '--out', $scram)
}

$key = Join-Path $secrets 'audit-anchor-key.pem'
$pub = Join-Path $secrets 'audit-anchor-key.pub.pem'
if ((Test-Path $key) -and (Test-Path $pub)) {
    Write-Output "audit anchor key exists ($key); keeping it."
}
else {
    if ((Test-Path $key) -or (Test-Path $pub)) { throw "Only one half of the audit anchor key pair exists in $secrets. Restore the missing half from your backup; do not create a new key." }
    Invoke-Migrator @('audit-key-new', '--out', $key, '--public-out', $pub)
}
