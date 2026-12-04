param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$DataDirectory,
    [Parameter(Mandatory)][ValidateSet('Host', 'Client')][string]$Role
)

$ErrorActionPreference = 'Stop'
$token = $env:HSK_LAB_TEST_TOKEN
if ($token -notmatch '^[0-9]+-[0-9]+-[0-9]+$') {
    throw 'The Quicktest launch token is missing or invalid.'
}

$launchArgs = @(
    ('"-savedatafolder={0}"' -f $DataDirectory.Replace('\', '/'))
    "-username=Lab$Role"
    '-logFile'
    ('"{0}"' -f (Join-Path $DataDirectory 'Player.log'))
    '-screen-fullscreen', '0', '-screen-width', '1120', '-screen-height', '720'
)
if ($Role -eq 'Host') {
    $launchArgs += '-quicktest', "-hsk-lab-autohost=$token"
} else {
    $launchArgs += "-hsk-lab-autojoin=$token"
}
if ($env:HSK_LAB_FULL_TEST -eq '1') {
    $launchArgs += "-hsk-lab-test-all=$token"
}

$game = Start-Process -FilePath (Join-Path $GameDirectory 'RimWorldWin64.exe') -WorkingDirectory $GameDirectory -ArgumentList $launchArgs -PassThru
try {
    $started = $game.StartTime.ToUniversalTime().Ticks
    Set-Content -LiteralPath (Join-Path $DataDirectory 'Quicktest-Window.pid') -Value "$token $($game.Id) $started" -Encoding ASCII
} catch {
    Write-Warning "Could not record the $Role window. $($_.Exception.Message)"
}
