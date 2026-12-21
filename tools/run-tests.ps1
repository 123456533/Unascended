<#
.SYNOPSIS
    Runs the project's Unity tests from the command line with the Unity CLI and prints a short summary.

.DESCRIPTION
    - Refuses to start if a Unity Editor is running (Unity cannot open the same project twice).
    - Runs `unity test` for the chosen mode (EditMode or PlayMode).
    - Writes the NUnit results file and the full Editor log to Logs/tests/ (Logs/ is ignored by git).
    - Prints passed/failed counts and the names and messages of failed tests.
    - Exits with the Unity CLI's exit code: 0 all passed, 8 some tests failed,
      6 no result (compile error, Editor open, crash), 14 timeout.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\run-tests.ps1
    powershell -ExecutionPolicy Bypass -File tools\run-tests.ps1 -Mode PlayMode
    powershell -ExecutionPolicy Bypass -File tools\run-tests.ps1 -Filter "Unascended.Tests.Smoke"
#>
param(
    [ValidateSet("EditMode", "PlayMode")]
    [string]$Mode = "EditMode",
    [string]$Filter = "",
    [int]$TimeoutSeconds = 1200
)

$projectPath = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $projectPath "Logs\tests"
$resultsFile = Join-Path $outDir "$Mode-results.xml"
$logFile = Join-Path $outDir "$Mode-editor.log"

# Only the Editor counts. The Unity CLI's own background helper is also named unity.exe,
# so match the Editor's install path (...\Editor\Unity.exe) instead of the process name.
$editorRunning = Get-Process Unity -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -like "*\Editor\Unity.exe" }
if ($editorRunning) {
    Write-Host "A Unity Editor is running. Close it, then run this again." -ForegroundColor Red
    exit 6
}

New-Item -ItemType Directory -Force $outDir | Out-Null
if (Test-Path $resultsFile) { Remove-Item $resultsFile -Force }

$cliArgs = @("test", $projectPath, "--mode", $Mode, "--output", $resultsFile,
    "--timeout", "$TimeoutSeconds", "--non-interactive", "--no-banner")
if ($Filter -ne "") { $cliArgs += @("--filter", $Filter) }
$cliArgs += @("--", "-logFile", $logFile)

Write-Host "Running $Mode tests (this can take a few minutes)..."
$start = Get-Date
& unity @cliArgs
$code = $LASTEXITCODE
$seconds = [int]((Get-Date) - $start).TotalSeconds

Write-Host ""
Write-Host "=== Summary ($Mode, $seconds s) ==="
if (Test-Path $resultsFile) {
    [xml]$xml = Get-Content $resultsFile
    $run = $xml.'test-run'
    Write-Host "Total: $($run.total)  Passed: $($run.passed)  Failed: $($run.failed)  Skipped: $($run.skipped)"
    foreach ($case in $xml.SelectNodes("//test-case[@result='Failed']")) {
        Write-Host "FAILED: $($case.fullname)" -ForegroundColor Red
        $msg = $case.failure.message.'#cdata-section'
        if ($msg) { Write-Host "  $($msg.Trim())" }
    }
} else {
    Write-Host "No results file was written."
}

$compileErrors = @()
if (Test-Path $logFile) {
    $compileErrors = Select-String -Path $logFile -Pattern "error CS\d+" | Select-Object -First 10
}
foreach ($e in $compileErrors) { Write-Host "COMPILE ERROR: $($e.Line.Trim())" -ForegroundColor Red }

Write-Host "Results: $resultsFile"
Write-Host "Log:     $logFile"
Write-Host "Exit code: $code"
exit $code
