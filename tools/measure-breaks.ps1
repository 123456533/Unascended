<#
.SYNOPSIS
    Measures tier 4 breaks and whole collapses in real Play mode and prints the numbers (frame times, break times, memory, draw calls).

.DESCRIPTION
    Opens the Unity Editor in a normal window (not batch mode, which draws nothing), plays the baseline scene
    with a pretend mouse and keyboard, and closes the Editor again. Takes about two and a half minutes after Unity has opened, with a switch a minute or less. Leave the window alone.
    Writes Logs/measure/summary.txt, a *-frames.csv per session, and editor.log (Logs/ is ignored by git).
    Refuses to start if a Unity Editor is running. Exit codes: 0 done, 1 failed, 6 Editor open, 14 timeout.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Quick   (only the 7 single shots, with the time per part)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Rapid   (only 50 shots in quick succession)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Collapse   (only base cuts: landing, evaporation, a burst of shots)
#>
param([switch]$Quick, [switch]$Rapid, [switch]$Collapse, [int]$TimeoutSeconds = 420)

$projectPath = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $projectPath "Logs\measure"
$summary = Join-Path $outDir "summary.txt"
$logFile = Join-Path $outDir "editor.log"
$version = (Get-Content (Join-Path $projectPath "ProjectSettings\ProjectVersion.txt") -TotalCount 1).Split(" ")[1]
$editor = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"

if (Get-Process Unity -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*\Editor\Unity.exe" }) {
    Write-Host "A Unity Editor is running. Close it, then run this again." -ForegroundColor Red
    exit 6
}
New-Item -ItemType Directory -Force $outDir | Out-Null
if (Test-Path $summary) { Remove-Item $summary -Force }
if (Test-Path $logFile) { Remove-Item $logFile -Force }

$editorArgs = @("-projectPath", "`"$projectPath`"",
    "-executeMethod", "Unascended.Tests.BreakMeasurement.Run", "-logFile", "`"$logFile`"")
if ($Quick) { $editorArgs += "-measureQuick" }
if ($Rapid) { $editorArgs += "-measureRapid" }
if ($Collapse) { $editorArgs += "-measureCollapse" }
$process = Start-Process $editor -PassThru -ArgumentList $editorArgs
$null = $process.Handle   # needed for ExitCode later
$deadline = (Get-Date).AddSeconds($TimeoutSeconds)
while (-not $process.WaitForExit(1000)) {
    # With a compile error the Editor would sit waiting for a click, so stop it (only the one started here).
    $broken = (Test-Path $logFile) -and (Select-String -Path $logFile -Pattern "error CS\d+" -Quiet)
    if ($broken -or (Get-Date) -gt $deadline) {
        Write-Host "Compile error or time out. Closing the Editor this script started." -ForegroundColor Red
        Stop-Process -Id $process.Id -Force
        Select-String -Path $logFile -Pattern "error CS\d+" | Select-Object -First 10 | ForEach-Object { Write-Host $_.Line }
        if ($broken) { exit 1 } else { exit 14 }
    }
}
if (Test-Path $summary) { Get-Content $summary } else { Write-Host "No summary was written." -ForegroundColor Red }
Write-Host "Exit code: $($process.ExitCode)"
exit $process.ExitCode
