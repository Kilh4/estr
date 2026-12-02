# Usage: powershell -File heavy-lock.ps1 -Name <agent> -Command "<command>"
# Runs <command> only while holding an exclusive lock file, so only one Docker/integration-heavy run happens at a time.
param([Parameter(Mandatory)][string]$Name, [Parameter(Mandatory)][string]$Command)
$dir = Join-Path $env:USERPROFILE 'estr-workspace\.locks'; New-Item -ItemType Directory -Force $dir | Out-Null; $lock = Join-Path $dir 'heavy.lock'
while ($true) {
  try { $fs = [System.IO.File]::Open($lock, 'CreateNew', 'Write', 'None'); break }
  catch {
    $age = (Get-Date) - (Get-Item $lock -ErrorAction SilentlyContinue).LastWriteTime
    if ($age -and $age.TotalMinutes -gt 60) { Remove-Item $lock -Force -ErrorAction SilentlyContinue; continue }
    Write-Host "[heavy-lock] waiting; held by: $(Get-Content $lock -ErrorAction SilentlyContinue)"; Start-Sleep -Seconds 30
  }
}
try {
  $w = New-Object System.IO.StreamWriter($fs); $w.Write("$Name $(Get-Date -Format o)"); $w.Flush()
  $free = [math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory/1MB,1)
  Write-Host "[heavy-lock] acquired by $Name; free RAM ${free} GB"
  Invoke-Expression $Command
  $code = $LASTEXITCODE
} finally { $fs.Dispose(); Remove-Item $lock -Force -ErrorAction SilentlyContinue; Write-Host "[heavy-lock] released by $Name" }
exit $code
