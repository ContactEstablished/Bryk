<#
.SYNOPSIS
  Stops any running Bryk.API, rebuilds, and starts it on https://localhost:60129 (the Vite proxy target).
  Logs go to %TEMP%\bryk-api.log / bryk-api.err.
#>
$ErrorActionPreference = 'Stop'
$proj = Join-Path $PSScriptRoot '..\..\api\Bryk.API' | Resolve-Path
Get-CimInstance Win32_Process -Filter "Name='dotnet.exe' or Name='Bryk.API.exe'" |
    Where-Object { $_.CommandLine -match 'Bryk\.API' -and $_.ProcessId -ne $PID } |
    ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force -ErrorAction Stop } catch {} }
Start-Sleep -Milliseconds 800
dotnet build $proj -nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Start-Process -WindowStyle Hidden -FilePath dotnet `
    -ArgumentList 'run', '--no-build', '--project', $proj, '--no-launch-profile', '--urls', 'https://localhost:60129' `
    -RedirectStandardOutput "$env:TEMP\bryk-api.log" -RedirectStandardError "$env:TEMP\bryk-api.err"
for ($i = 0; $i -lt 45; $i++) {
    Start-Sleep 2
    try { Invoke-WebRequest -SkipCertificateCheck 'https://localhost:60129/api/v1/wellness/summary' -TimeoutSec 5 | Out-Null; 'API up'; exit 0 } catch {}
}
Get-Content "$env:TEMP\bryk-api.err" -Tail 20
throw 'API did not come up'
