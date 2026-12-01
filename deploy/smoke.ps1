# Smoke test of the full Compose stack (PostgreSQL, Migrator, API, Worker) on Windows. The Linux twin is deploy/smoke.sh; both do the same steps.
#   pwsh deploy/smoke.ps1            (also works in Windows PowerShell 5.1)
#   $env:ESTR_SMOKE_KEEP = '1'; pwsh deploy/smoke.ps1     leave the stack running afterwards; tear it down with
#                                    docker compose -f deploy/compose/compose.yaml -p estr-smoke down -v
# It uses its own Compose project name (estr-smoke) and port (ESTR_SMOKE_PORT, default 18080), so it never touches a stack you run by hand.
# Steps: up --wait -> migrator exited 0 -> tenant + user + role through the Migrator -> sign in -> ping twice with one Idempotency-Key
#   -> one audit line -> the outbox row is dispatched BY THE WORKER (its log names the row; the API log has no outbox line)
#   -> audit integrity (API check, then the Worker's own scheduled run writes a signed anchor, then the Migrator verifies it)
#   -> restart without deleting the volume: the data is still there -> down -v.
$ErrorActionPreference = 'Continue'   # native commands report through $LASTEXITCODE, checked below
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$composeFile = 'deploy/compose/compose.yaml'
$project = 'estr-smoke'
$port = if ($env:ESTR_SMOKE_PORT) { $env:ESTR_SMOKE_PORT } else { '18080' }
$env:ESTR_API_PORT = $port
if (-not $env:ESTR_AUDIT_INTEGRITY_HOURS) { $env:ESTR_AUDIT_INTEGRITY_HOURS = '0.02' }   # 72 s: the worker's scheduled check runs during the test
$hostName = 'smoke.localhost'
$base = "http://${hostName}:$port"
$tmp = Join-Path $root "artifacts/smoke-$PID"
New-Item -ItemType Directory -Force -Path $tmp | Out-Null

function Dc { & docker compose -f $composeFile -p $project @args; if ($LASTEXITCODE -ne 0) { throw "docker compose $($args -join ' ') failed with exit code $LASTEXITCODE" } }
function DcOut { & docker compose -f $composeFile -p $project @args }   # output wanted, exit code checked by the caller
function Step([string]$text) { Write-Output ''; Write-Output "== $text" }
function Fail([string]$text) { throw "SMOKE FAILED: $text" }
function Db([string]$sql) { ($sql | & docker compose -f $composeFile -p $project exec -T postgres sh -c 'psql -U $POSTGRES_USER -d $POSTGRES_DB -tA') -join "`n" | ForEach-Object { $_.Trim() } }
# curl.exe (shipped with Windows 10+) so that smoke.localhost can be pinned to 127.0.0.1 and the Host header stays exact.
function CurlApi([string[]]$curlArgs) { & curl.exe -sS --resolve "${hostName}:${port}:127.0.0.1" @curlArgs }
function Post-Json([string]$url, [string]$json, [string[]]$headers, [string]$outFile, [string]$headerFile) {
    $body = Join-Path $tmp 'body.json'
    [IO.File]::WriteAllText($body, $json, (New-Object Text.UTF8Encoding($false)))
    $curlArgs = @('-o', $outFile, '-w', '%{http_code}', '-X', 'POST', $url, '-H', 'Content-Type: application/json', '--data-binary', "@$body")
    if ($headerFile) { $curlArgs += @('-D', $headerFile) }
    foreach ($h in $headers) { $curlArgs += @('-H', $h) }
    (CurlApi $curlArgs)
}

$failed = $false
try {
    Step 'secrets (files, never variables)'
    $secretFiles = 'postgres-superuser.password', 'estr-migrator.password', 'estr-migrator.scram', 'estr-app-db.password'
    if (@($secretFiles + 'audit-anchor-key.pem', 'audit-anchor-key.pub.pem' | Where-Object { -not (Test-Path "deploy/compose/secrets/$_") }).Count -gt 0) {
        & powershell -NoProfile -ExecutionPolicy Bypass -File deploy/compose/make-secrets.ps1
        if ($LASTEXITCODE -ne 0) { Fail 'make-secrets.ps1 failed' }
    }
    $secretValues = @($secretFiles | ForEach-Object { (Get-Content -Raw "deploy/compose/secrets/$_").Trim() }) + @((Get-Content 'deploy/compose/secrets/audit-anchor-key.pem')[1])
    function Assert-NoSecret([string]$what, [string]$text) {
        foreach ($v in $secretValues) { if ($v -and $text.Contains($v)) { Fail "$what contains a secret value" } }
    }

    Step 'compose config: no secret value'
    Dc config -q
    $config = (DcOut config) -join "`n"
    Write-Output "lines mentioning 'password' in compose config: $(@($config -split "`n" | Where-Object { $_ -match '(?i)password' }).Count) (secret names and file paths only)"
    Assert-NoSecret 'docker compose config' $config
    if ($config -cmatch '(?m)^\s+[A-Z_]*PASSWORD: ') { Fail 'a *PASSWORD environment variable is set in compose config' }
    Write-Output 'compose config: ok, no secret value, no PASSWORD variable'

    Step 'up --build --wait'
    Dc up -d --build --wait --wait-timeout 300
    Dc ps -a

    Step 'container states'
    $migratorExit = (& docker inspect -f '{{.State.ExitCode}}' (DcOut ps -aq migrator)).Trim()
    Write-Output "migrator exit code: $migratorExit"
    if ($migratorExit -ne '0') { Fail 'migrator did not finish with exit 0' }
    foreach ($service in 'postgres', 'api', 'worker') {
        $health = (& docker inspect -f '{{.State.Health.Status}}' (DcOut ps -q $service)).Trim()
        Write-Output "$service health: $health"
        if ($health -ne 'healthy') { Fail "$service is not healthy" }
    }
    DcOut logs migrator | Where-Object { $_ -match '(apply: done|verify: ok)' } | ForEach-Object { ($_ -replace '^migrator-1\s+\|\s+', '') }

    Step "docker inspect: no password in any container's environment"
    foreach ($cid in @(DcOut ps -aq)) {
        $envText = (& docker inspect -f '{{range .Config.Env}}{{println .}}{{end}}' $cid) -join "`n"
        $name = (& docker inspect -f '{{.Name}}' $cid).Trim()
        Assert-NoSecret "the environment of $name" $envText
        if ($envText -match '(?im)^[A-Za-z_]*PASSWORD=') { Fail "$name has a *PASSWORD= variable" }
        Write-Output "${name}: no secret in env"
    }

    Step 'database roles (TD-040)'
    Write-Output (Db "select string_agg(rolname || ' super=' || rolsuper || ' createrole=' || rolcreaterole || ' bypassrls=' || rolbypassrls || ' login=' || rolcanlogin, '; ' order by rolname) from pg_roles where rolname like 'estr%'")
    if ((Db "select count(*) from pg_roles where rolname in ('estr_owner','estr_migrator','estr_app') and not rolsuper and not rolbypassrls and not rolcreatedb") -ne '3') { Fail 'estr roles must exist without SUPERUSER, BYPASSRLS, CREATEDB' }
    if ((Db "select nspowner::regrole::text from pg_namespace where nspname = 'platform'") -ne 'estr_owner') { Fail 'platform schema is not owned by estr_owner' }

    Step 'tenant, user and role through the Migrator'
    $bytes = New-Object byte[] 12
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create(); try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    $adminPassword = 'Estr-Smoke-' + (($bytes | ForEach-Object { $_.ToString('x2') }) -join '')
    $role = if ($env:ESTR_APP_DB_ROLE) { $env:ESTR_APP_DB_ROLE } else { 'estr_app' }
    DcOut run --rm migrator create-tenant --code smoke --host $hostName --name 'Smoke Co' --app-role $role | Select-String '^create-tenant'
    # The admin password goes through stdin, never an argument nor an environment variable.
    $adminPassword | DcOut run --rm -T migrator create-user --code smoke --username admin --name 'Smoke Admin' --password-file - | Select-String '^create-user'
    DcOut run --rm migrator grant-role --code smoke --username admin --role system_administrator | Select-String '^grant-role'

    Step 'sign in through the API'
    $loginFile = Join-Path $tmp 'login.json'
    # Post-Json writes the body to a file that curl reads (@file): the password is not on curl's command line. The file is removed at once.
    $loginStatus = Post-Json "$base/v1/identity/sessions" (@{ username = 'admin'; password = $adminPassword; client = 'device' } | ConvertTo-Json -Compress) @() $loginFile $null
    Remove-Item (Join-Path $tmp 'body.json') -ErrorAction SilentlyContinue
    if ($loginStatus -ne '200') { Fail "sign-in answered $loginStatus" }
    $token = (Get-Content -Raw -Encoding utf8 $loginFile | ConvertFrom-Json).deviceToken
    if (-not $token) { Fail 'sign-in returned no device token' }
    Write-Output 'sign-in: ok (device session)'
    $meStatus = CurlApi @('-o', (Join-Path $tmp 'me.json'), '-w', '%{http_code}', "$base/v1/identity/me", '-H', "Authorization: Bearer $token")
    Write-Output "me: $meStatus"
    if ($meStatus -ne '200') { Fail "/v1/identity/me answered $meStatus" }

    Step 'ping twice with one Idempotency-Key'
    $key = "smoke-$([DateTimeOffset]::UtcNow.ToUnixTimeSeconds())-$(Get-Random)"
    $headers = @("Authorization: Bearer $token", "Idempotency-Key: $key")
    $first = Post-Json "$base/v1/diagnostics/pings" '{"message":"smoke ping"}' $headers (Join-Path $tmp 'b1.json') (Join-Path $tmp 'h1.txt')
    $second = Post-Json "$base/v1/diagnostics/pings" '{"message":"smoke ping"}' $headers (Join-Path $tmp 'b2.json') (Join-Path $tmp 'h2.txt')
    Write-Output "http ping: $first"
    if ($first -ne '201') { Fail "first ping answered $first" }
    $pingId = (Get-Content -Raw -Encoding utf8 (Join-Path $tmp 'b1.json') | ConvertFrom-Json).id
    $replayId = (Get-Content -Raw -Encoding utf8 (Join-Path $tmp 'b2.json') | ConvertFrom-Json).id
    $replayHeader = Select-String -Path (Join-Path $tmp 'h2.txt') -Pattern '^idempotent-replayed: true' -Quiet
    if (-not $pingId -or $replayId -ne $pingId -or -not $replayHeader) { Fail 'replay did not return the same ping' }
    Write-Output "replay: same id ($second, Idempotent-Replayed: true)"
    $auditLines = Db "select count(*) from t_smoke.audit_log where entity = 'ping' and entity_id = '$pingId'"
    Write-Output "audit lines: $auditLines"
    if ($auditLines -ne '1') { Fail "expected exactly one audit line for the ping, found $auditLines" }
    if ((Db "select count(*) from t_smoke.ping where id = '$pingId'") -ne '1') { Fail 'expected one ping row' }

    Step 'outbox row is dispatched by the worker'
    $outboxId = (Db "select id from t_smoke.outbox where event_type = 'diagnostics.ping.created' and payload->>'pingId' = '$pingId'").Split("`n")[0].Trim()
    if (-not $outboxId) { Fail 'no outbox row for the ping' }
    $dispatched = ''
    for ($i = 0; $i -lt 30 -and $dispatched -ne 't'; $i++) {
        $dispatched = Db "select dispatched_at is not null from t_smoke.outbox where id = '$outboxId'"
        if ($dispatched -ne 't') { Start-Sleep -Seconds 1 }
    }
    if ($dispatched -ne 't') { Fail "outbox row $outboxId was not dispatched within 30 s" }
    $workerLog = (DcOut logs worker) -join "`n"
    if ($workerLog -notmatch [regex]::Escape("Outbox diagnostics.ping.created v1 $outboxId")) { Fail "the worker log has no delivery line for outbox row $outboxId" }
    Write-Output "outbox dispatched by worker: 1 (worker log: Outbox diagnostics.ping.created v1 $outboxId)"
    $apiOutbox = @((DcOut logs api) | Where-Object { $_ -match 'Outbox diagnostics' }).Count
    Write-Output "outbox lines in the API log: $apiOutbox"
    if ($apiOutbox -ne 0) { Fail 'the API delivered outbox events; it must not' }
    Write-Output "$(Db "select attempts from t_smoke.outbox where id = '$outboxId'") attempt(s), dispatched_at set"

    Step "audit integrity: a person's check through the API"
    $checkFile = Join-Path $tmp 'check.json'
    $checkStatus = CurlApi @('-o', $checkFile, '-w', '%{http_code}', '-X', 'POST', "$base/v1/audit/integrity/checks", '-H', "Authorization: Bearer $token")
    $checkText = Get-Content -Raw -Encoding utf8 $checkFile
    Write-Output $checkText
    $check = $checkText | ConvertFrom-Json
    if ($checkStatus -ne '200' -or -not $check.ok -or -not $check.anchoring) { Fail "integrity check failed ($checkStatus): $checkText" }
    Write-Output 'audit integrity (api check): ok, anchoring on'

    Step "audit integrity: the worker's scheduled run anchors the head (every 72 s in this test)"
    $anchored = 0
    for ($i = 0; $i -lt 40 -and $anchored -lt 1; $i++) {
        $anchored = [int](Db "select count(*) from t_smoke.integrity_runs where ran_by like '%audit-integrity%' and ok and anchored_seq is not null")
        if ($anchored -lt 1) { Start-Sleep -Seconds 5 }
    }
    if ($anchored -lt 1) { Fail 'the worker did not write a clean anchored run within 200 s' }
    Write-Output "audit integrity (worker run): $anchored clean anchored run(s)"
    $anchorFiles = @((DcOut run --rm --no-deps --entrypoint ls migrator /var/lib/estr/anchors) | Where-Object { $_ -match '\S' -and $_ -notmatch '^\s*Container' }).Count
    Write-Output "anchor files on the volume: $anchorFiles"
    if ($anchorFiles -lt 1) { Fail 'no anchor file on the anchors volume' }
    DcOut run --rm migrator verify | Select-Object -Last 1

    Step 'worker health covers both loops'
    $health = (DcOut exec -T worker /app/worker-health.sh) -join "`n"
    Write-Output $health
    if ($health -notmatch '(?m)^outbox: alive' -or $health -notmatch '(?m)^audit-integrity: alive') { Fail 'worker health does not report both loops alive' }

    Step 'restart without deleting the volume: data survives'
    Dc down
    Dc up -d --wait --wait-timeout 300
    $after = Db "select count(*) from t_smoke.audit_log where entity = 'ping' and entity_id = '$pingId'"
    Write-Output "audit lines after restart: $after"
    if ($after -ne '1') { Fail 'the ping audit line is gone after restart' }
    DcOut run --rm migrator verify | Select-Object -Last 1
    Dc ps
}
catch {
    $failed = $true
    Write-Output $_.Exception.Message
    Write-Output ''
    Write-Output '== logs (last 60 lines per service)'
    DcOut logs --tail 60
}
finally {
    if ($env:ESTR_SMOKE_KEEP -eq '1') { Write-Output "`nstack left running (ESTR_SMOKE_KEEP=1): $base" }
    else { Step 'tear down (down -v)'; DcOut down -v --remove-orphans }
    Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
}
if ($failed) { exit 1 }
Write-Output "`nSMOKE OK"
