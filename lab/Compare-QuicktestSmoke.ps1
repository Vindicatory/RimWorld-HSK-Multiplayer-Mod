#requires -Version 7.0
param(
    [string]$RunPath = (Join-Path (Split-Path -Parent $PSScriptRoot) '.lab/r/HSK-quicktest'),
    [string]$RunId,
    [switch]$RequireAll
)

$ErrorActionPreference = 'Stop'
$required = @('pawns', 'buildings', 'drug-policy', 'wreck-eligibility', 'turret-mode', 'after-ticks')

function Read-LatestSmoke($Role) {
    $path = Join-Path $RunPath "$Role/Player.log"
    if (!(Test-Path -LiteralPath $path)) { return $null }
    $last = $null
    $stream = [IO.File]::Open((Resolve-Path -LiteralPath $path).Path, 'Open', 'Read', 'ReadWrite')
    $reader = [IO.StreamReader]::new($stream)
    try {
        while ($null -ne ($line = $reader.ReadLine())) {
            if ($line -notmatch '^HSK_SMOKE (\d+/-?\d+) ([a-z-]+) (RUNNING|PASS|FAIL|SKIP|INCOMPLETE) (\S+)$') { continue }
            if ($RunId -and $Matches[1] -cne $RunId) { continue }
            if ($null -eq $last -or $last.Id -ne $Matches[1] -or $Matches[2] -eq 'begin') {
                $last = [pscustomobject]@{ Id = $Matches[1]; Plan = $null; Summary = $null; Checks = @{} }
            }
            switch ($Matches[2]) {
                'begin'   { $last.Plan = $Matches[4] }
                'summary' { $last.Summary = @($Matches[3], $Matches[4]) }
                default   { $last.Checks[$Matches[2]] = @($Matches[3], $Matches[4]) }
            }
        }
    } finally {
        $reader.Dispose()
    }
    return $last
}

$hostSmoke = Read-LatestSmoke 'Host'
$clientSmoke = Read-LatestSmoke 'Client'
if ($null -eq $hostSmoke -or $null -eq $clientSmoke -or $hostSmoke.Id -ne $clientSmoke.Id) {
    Write-Output 'Waiting for the same smoke run on both peers.'
    exit 2
}

$failed = $false
$pending = $false
if ($hostSmoke.Plan -cne $clientSmoke.Plan) {
    Write-Output "FAIL test plan host=$($hostSmoke.Plan) client=$($clientSmoke.Plan)"
    exit 1
}
if ($null -ne $hostSmoke.Plan) {
    $required = $hostSmoke.Plan.Split(',')
} elseif ($RequireAll) {
    Write-Output 'PENDING no declared full-suite test plan'
    exit 2
}
foreach ($name in $required) {
    $left = $hostSmoke.Checks[$name]
    $right = $clientSmoke.Checks[$name]
    if (($null -ne $left -and $left[0] -eq 'FAIL') -or ($null -ne $right -and $right[0] -eq 'FAIL')) {
        Write-Output "FAIL $name host=$($left -join ' ') client=$($right -join ' ')"
        $failed = $true
        continue
    }
    if ($null -eq $left -or $null -eq $right) {
        Write-Output "PENDING $name"
        $pending = $true
        continue
    }
    if ($left[0] -ne $right[0] -or $left[1] -cne $right[1]) {
        Write-Output "FAIL $name host=$($left -join ' ') client=$($right -join ' ')"
        $failed = $true
        continue
    }
    Write-Output "$($left[0]) $name $($left[1])"
    if (($RequireAll -and $left[0] -ne 'PASS') -or ($name -eq 'after-ticks' -and $left[0] -eq 'SKIP')) {
        $pending = $true
    }
}

if ($null -ne $hostSmoke.Plan) {
    foreach ($smoke in @($hostSmoke, $clientSmoke)) {
        if ($null -eq $smoke.Summary) {
            $pending = $true
        } elseif ($smoke.Summary[0] -eq 'FAIL') {
            $failed = $true
        } elseif ($smoke.Summary[0] -eq 'INCOMPLETE') {
            $pending = $true
        }
    }
    Write-Output "Run $($hostSmoke.Id) summary host=$($hostSmoke.Summary -join ' ') client=$($clientSmoke.Summary -join ' ')"
}

if ($failed) { exit 1 }
if ($pending) { exit 2 }
exit 0
