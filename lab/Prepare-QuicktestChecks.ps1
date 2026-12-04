#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$run = $env:HSK_LAB_QUICKTEST_RUN
$token = $env:HSK_LAB_TEST_TOKEN
if ($token -notmatch '^\d+-\d+-\d+$') { throw 'Invalid Quicktest token.' }
$game = Join-Path $run 'game/RimWorldWin64.exe'
if (Get-Process -Name RimWorldWin64 -ErrorAction SilentlyContinue | Where-Object Path -eq $game) {
    throw 'Close the previous Quicktest session before starting the full Quicktest.'
}

$manifest = Get-Content -LiteralPath (Join-Path $run 'manifest.json') -Raw | ConvertFrom-Json
if ('Source/Client/Debug/HskFullQuicktest.cs' -notin $manifest.multiplayerSourceFiles.path) {
    throw 'Build Multiplayer and update the prepared Quicktest profile to the test-all build.'
}

$report = Join-Path $run "TestAll-$token.txt"
Set-Content -LiteralPath $report -Value "Quicktest $token"
function Invoke-Check([string]$Name, [scriptblock]$RunCheck) {
    Write-Host "Running $Name"
    "=== $Name ===" | Add-Content -LiteralPath $report
    & $RunCheck 2>&1 | ForEach-Object { "$_" } | Tee-Object -LiteralPath $report -Append | Out-Host
    $code = $LASTEXITCODE
    if ($code -ne 0) {
        "FAIL $Name exited with code $code." | Tee-Object -LiteralPath $report -Append | Out-Host
    }
    return $code
}

$preflight = Invoke-Check 'profile preflight' { & "$PSScriptRoot/Audit-Rng.cmd" $run --preflight }
if ($preflight -ne 0) {
    "BLOCKED profile preflight. Report: $report" | Tee-Object -LiteralPath $report -Append | Out-Host
    exit 1
}
$audit = Invoke-Check 'mod audit' { & "$PSScriptRoot/Audit-Rng.cmd" $run --all }
$labTests = Invoke-Check 'lab tests' { & "$PSScriptRoot/Test-HSK.cmd" --no-pause }
$multiplayerTests = Invoke-Check 'Multiplayer tests' { & "$PSScriptRoot/Test-HSK.cmd" multiplayer }
$status = if ($audit -ne 0 -or $labTests -ne 0 -or $multiplayerTests -ne 0) { 'FAIL' } else { 'PASS' }
"Offline result: $status" | Tee-Object -LiteralPath $report -Append | Out-Host
exit 0
