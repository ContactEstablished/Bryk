<#
.SYNOPSIS
  One-time Garmin Connect sign-in for Bryk's demo Garmin connection.
.DESCRIPTION
  Creates the Python venv if missing, then runs the interactive login. You type your Garmin email,
  password and (if asked) verification code here; only Garmin's issued tokens are kept, in
  %USERPROFILE%\.bryk\garmin-tokens. Run with -Logout to remove them.
#>
param([switch]$Logout)
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$py = Join-Path $here '.venv\Scripts\python.exe'
if (-not (Test-Path $py)) {
    python -m venv (Join-Path $here '.venv')
    & $py -m pip install -q -r (Join-Path $here 'requirements.txt')
}
& $py (Join-Path $here 'bryk_garmin.py') ($(if ($Logout) { 'logout' } else { 'login' }))
