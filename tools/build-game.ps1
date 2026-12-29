<#
.SYNOPSIS
    Makes a normal Windows build of the game (not a development build) in Builds\Step7\.

.DESCRIPTION
    Uses the Unity CLI with the Editor closed. The measuring code of tools\measure-breaks.ps1 is built in, but it sleeps unless the game
    is started with -measure, which measure-breaks.ps1 -Build does. Double-clicking Unascended.exe is the plain game.
    Replaces the build made before. Builds\ is ignored by git. Also writes build-info.txt there: when, and from which commit.
    Building makes Unity rewrite some settings files. The script puts Assets\Settings and ProjectSettings back as they were.
    The full log is Logs\build\build.log.
    Exit codes: 0 done, 6 Unity or the built game is open, anything else failed.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File tools\build-game.ps1
#>
param([int]$TimeoutSeconds = 1800)

$projectPath = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $projectPath "Builds\Step7"
$exe = Join-Path $outDir "Unascended.exe"
$logDir = Join-Path $projectPath "Logs\build"
$logFile = Join-Path $logDir "build.log"

if (Get-Process Unity -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "*\Editor\Unity.exe" }) {
    Write-Host "A Unity Editor is running. Close it, then run this again." -ForegroundColor Red
    exit 6
}
if (Get-Process Unascended -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) {
    Write-Host "The built game is running. Close it, then run this again." -ForegroundColor Red
    exit 6
}
# Only ever remove a folder that this script made.
if (Test-Path $outDir) {
    if ((Get-ChildItem $outDir -Force) -and -not (Test-Path (Join-Path $outDir "build-info.txt"))) {
        Write-Host "$outDir has files in it but no build-info.txt, so it was not made by this script. Look at it first." -ForegroundColor Red
        exit 1
    }
    Remove-Item $outDir -Recurse -Force
}
New-Item -ItemType Directory -Force $outDir, $logDir | Out-Null

$commit = git -C $projectPath rev-parse --short HEAD
$changed = if (git -C $projectPath status --porcelain) { "with uncommitted changes" } else { "nothing uncommitted" }
"Built $(Get-Date -Format 'yyyy-MM-dd HH:mm') from commit $commit, $changed" | Out-File (Join-Path $outDir "build-info.txt") -Encoding utf8

$settings = "Assets\Settings", "ProjectSettings"
$kept = Join-Path $logDir "settings-before"
if (Test-Path $kept) { Remove-Item $kept -Recurse -Force }
New-Item -ItemType Directory -Force (Join-Path $kept "Assets") | Out-Null
foreach ($folder in $settings) { Copy-Item (Join-Path $projectPath $folder) (Join-Path $kept $folder) -Recurse -Force -ErrorAction Stop }

Write-Host "Building (the first time takes several minutes)..."
& unity build $projectPath --target StandaloneWindows64 --execute-method Unascended.Tests.GameBuild.Build --output $exe `
    --log-file $logFile --timeout $TimeoutSeconds --no-tail --allow-dirty-build --no-provenance --no-banner --non-interactive
$code = $LASTEXITCODE

foreach ($folder in $settings) {
    $now = Join-Path $projectPath $folder; $before = Join-Path $kept $folder
    foreach ($file in Get-ChildItem $now -Recurse -File) {
        $old = $before + $file.FullName.Substring($now.Length)
        if (-not (Test-Path $old)) { Remove-Item $file.FullName; Write-Host "Removed again, made by the build: $($file.FullName)" }
        elseif ((Get-FileHash $old).Hash -ne (Get-FileHash $file.FullName).Hash) { Copy-Item $old $file.FullName -Force; Write-Host "Put back as it was: $folder\$($file.Name)" }
    }
}
if (Test-Path $logFile) {
    Select-String -Path $logFile -Pattern "error CS\d+|^GameBuild:|Error building Player" | Select-Object -First 10 -Unique | ForEach-Object { Write-Host $_.Line }
}
if ($code -eq 0 -and -not (Test-Path $exe)) { Write-Host "Unity reported no error, but there is no Unascended.exe." -ForegroundColor Red; $code = 1 }
if ($code -eq 0) {
    $size = (Get-ChildItem $outDir -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
    Write-Host ("Built {0} ({1:0} MB)" -f $exe, $size)
    Get-Content (Join-Path $outDir "build-info.txt")
}
Write-Host "Log: $logFile"
Write-Host "Exit code: $code"
exit $code
