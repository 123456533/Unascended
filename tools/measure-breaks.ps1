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
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Checks   (load and balance check: untouched tower, single shots, B, a cut from one side, K and L, with a table at the end)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Checks -Part b   (one part only: shots, b, side, keys or worn; under half a minute)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Draw   (draw calls, and the CPU and GPU time for drawing: untouched, after B, after 50 quick shots; also without shadows and ambient occlusion, with pictures; about a minute and a half)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Draw -Full   (the same three times, with the middle values; about 4 minutes)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Save   (only saving and loading: size and times after tier 4 hits all around, and after a base cut)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Save -Full   (the same with four patterns of up to 500 hits, everything twice; takes several minutes)
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Save -Pattern tier1   (one pattern once: tier4, tier4top, mixed or tier1; tier1 makes the biggest saves)
    Add -NoBurst to any of these to switch Burst off (Unity's tool that makes some code faster), for this run only.
    Add -Build to any of these to measure the built game (tools\build-game.ps1) instead of the Editor: full screen at 2560 x 1440, results in Logs/measure/build/. Times are of the whole frame. With -Small in a window of 1707 x 768, the size of the Editor's Game view.
    powershell -ExecutionPolicy Bypass -File tools\measure-breaks.ps1 -Build -Try   (measures nothing: a few seconds to check that the switches and the pretend mouse and keyboard work)
#>
param([switch]$Quick, [switch]$Rapid, [switch]$Collapse, [switch]$Checks, [switch]$Draw, [switch]$Save, [switch]$Full, [switch]$NoBurst, [switch]$Try, [switch]$Build, [switch]$Small, [string]$Pattern = "", [ValidateSet("", "shots", "b", "side", "keys", "worn")][string]$Part = "", [int]$TimeoutSeconds = 0)

if ($TimeoutSeconds -le 0) { if ($Save -and $Full) { $TimeoutSeconds = 1620 } elseif ($Draw) { $TimeoutSeconds = 720 } else { $TimeoutSeconds = 420 } }

$projectPath = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $projectPath "Logs\measure"
if ($Build) { $outDir = Join-Path $outDir "build" }
$summary = Join-Path $outDir "summary.txt"
$logFile = Join-Path $outDir $(if ($Build) { "player.log" } else { "editor.log" })
$version = (Get-Content (Join-Path $projectPath "ProjectSettings\ProjectVersion.txt") -TotalCount 1).Split(" ")[1]
$editor = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if ($Build) {
    $editor = Join-Path $projectPath "Builds\Step7\Unascended.exe"
    if (-not (Test-Path $editor)) { Write-Host "There is no built game. Run tools\build-game.ps1 first." -ForegroundColor Red; exit 1 }
    Get-Content (Join-Path $projectPath "Builds\Step7\build-info.txt")
}

if (Get-Process Unity -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*\Editor\Unity.exe" }) {
    Write-Host "A Unity Editor is running. Close it, then run this again." -ForegroundColor Red
    exit 6
}
New-Item -ItemType Directory -Force $outDir | Out-Null
if (Test-Path $summary) { Remove-Item $summary -Force }
if (Test-Path $logFile) { Remove-Item $logFile -Force }

# Windows must not go to sleep or switch the screen off meanwhile: that stops the game and spoils the numbers. This only asks
# for it while this script runs. No setting is changed.
Add-Type -Namespace Measure -Name Power -MemberDefinition '[DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);'
$null = [Measure.Power]::SetThreadExecutionState([uint32]2147483651)   # stay on, system and screen
Add-Type -AssemblyName System.Windows.Forms
if ([System.Windows.Forms.SystemInformation]::PowerStatus.PowerLineStatus -ne "Online") {
    Write-Host "NOTE: running on battery. The computer is slower then, so do not compare the times with runs on mains power."
}

$editorArgs = @("-projectPath", "`"$projectPath`"",
    "-executeMethod", "Unascended.Tests.BreakMeasurement.Run", "-logFile", "`"$logFile`"")
if ($Build) {
    $size = if ($Small) { @("-screen-fullscreen", "0", "-screen-width", "1707", "-screen-height", "768") } else { @("-screen-fullscreen", "1", "-screen-width", "2560", "-screen-height", "1440") }
    $editorArgs = @("-measure", "-measureOut", "`"$outDir`"", "-logFile", "`"$logFile`"") + $size
}
if ($Try) { $editorArgs += "-measureTry" }
if ($NoBurst) { $editorArgs += "--burst-disable-compilation" }
if ($Quick) { $editorArgs += "-measureQuick" }
if ($Rapid) { $editorArgs += "-measureRapid" }
if ($Collapse) { $editorArgs += "-measureCollapse" }
if ($Checks) { $editorArgs += "-measureChecks" }
if ($Checks -and $Part) { $editorArgs += @("-measurePart", $Part) }
if ($Draw) { $editorArgs += "-measureDraw" }
if ($Save) { $editorArgs += "-measureSave" }
if (($Save -or $Draw) -and $Full) { $editorArgs += "-measureFull" }
if ($Save -and $Pattern) { $editorArgs += @("-measurePattern", $Pattern) }
try { $process = Start-Process $editor -PassThru -ArgumentList $editorArgs -ErrorAction Stop }
catch {
    Write-Host "It could not be started: $($_.Exception.Message)" -ForegroundColor Red   # for example blocked by Windows
    exit 1
}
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
