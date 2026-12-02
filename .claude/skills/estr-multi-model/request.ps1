# request.ps1 "<command>"
# Asks the estr broker (outside your sandbox) to run one allowlisted command in
# this worktree: package restores, npm, dotnet test of integration suites,
# Docker and the deploy smoke. Prints the output and exits with its exit code.
param([Parameter(Mandatory, Position = 0)][string]$Command, [int]$TimeoutMinutes = 90)
$run = $PSScriptRoot
$id = '{0:yyyyMMddHHmmss}-{1}' -f (Get-Date), (Get-Random -Maximum 99999)
[IO.File]::WriteAllText((Join-Path $run "$id.tmp"), $Command, (New-Object Text.UTF8Encoding($false)))
Move-Item -LiteralPath (Join-Path $run "$id.tmp") -Destination (Join-Path $run "$id.cmd")
$rc = Join-Path $run "$id.rc"; $deadline = (Get-Date).AddMinutes($TimeoutMinutes)
while (-not (Test-Path $rc)) {
  if ((Get-Date) -gt $deadline) { Write-Output "estr request: no answer after $TimeoutMinutes minutes"; exit 124 }
  Start-Sleep -Seconds 3
}
Start-Sleep -Milliseconds 300
Get-Content -LiteralPath (Join-Path $run "$id.out") -Encoding UTF8
exit [int](Get-Content -LiteralPath $rc -TotalCount 1)
