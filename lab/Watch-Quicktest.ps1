param(
    [switch]$NoPause,
    [switch]$LaunchFailed,
    [switch]$TestAll
)

function Invoke-QuicktestCommand([string]$Command) {
    switch ($Command.Trim()) {
        'exit' { return $true }
        'kill' {
            $allStopped = $true
            foreach ($game in (Get-Process -Name RimWorldWin64, RimWorldWin, RimWorld -ErrorAction SilentlyContinue)) {
                try {
                    Stop-Process -InputObject $game -Force -ErrorAction Stop
                } catch {
                    if (-not $game.HasExited) {
                        Write-Warning "Could not stop RimWorld process $($game.Id). $($_.Exception.Message)"
                        $allStopped = $false
                    }
                }
            }
            if ($allStopped) { Write-Host 'All RimWorld processes stopped.' }
            return $allStopped
        }
        '' { return $false }
        default {
            Write-Host 'Commands: kill to stop all RimWorld processes, exit to close this console.'
            return $false
        }
    }
}

function Update-QuicktestWindows([string]$Run, [string]$Token, [hashtable]$Layout) {
    try {
        if (-not ('HskLab.QuicktestWindows' -as [type])) {
            Add-Type -Path (Join-Path $PSScriptRoot 'QuicktestWindows.cs') -ErrorAction Stop
        }

        foreach ($role in 'Host', 'Client') {
            if ($Layout.Placed.ContainsKey($role)) { continue }
            if (-not $Layout.Processes.ContainsKey($role)) {
                $record = Get-Content -LiteralPath (Join-Path $Run "$role/Quicktest-Window.pid") -Raw -ErrorAction SilentlyContinue
                $identity = [HskLab.QuicktestWindows]::ReadIdentity($record, $Token)
                if (-not $identity) { continue }
                $Layout.Processes[$role] = $identity
            }

            $identity = $Layout.Processes[$role]
            $game = Get-Process -Id $identity.Id -ErrorAction SilentlyContinue
            if ($game -and $game.ProcessName -eq 'RimWorldWin64') {
                try { $started = $game.StartTime.ToUniversalTime().Ticks } catch { continue }
                if ($started -eq $identity.StartTicks -and [HskLab.QuicktestWindows]::Position($game.Id, ($role -eq 'Host'))) {
                    $Layout.Placed[$role] = $true
                }
            }
        }
    } catch {
        Write-Warning "Could not arrange the Quicktest windows. $($_.Exception.Message)"
        $Layout.Disabled = $true
    }
}

function Complete-FullQuicktest([string]$Run, [string]$Token, [string]$HostLog, [string]$ClientLog) {
    $prefix = [regex]::Escape("HSK_FULL $Token")
    $hostSummary = [regex]::Match($HostLog, "(?m)^$prefix summary (PASS|FAIL|INCOMPLETE) (\S+)\r?$")
    $clientSummary = [regex]::Match($ClientLog, "(?m)^$prefix summary (PASS|FAIL|INCOMPLETE) (\S+)\r?$")
    if (!$hostSummary.Success -or !$clientSummary.Success) { return $null }

    $report = Join-Path $Run "TestAll-$Token.txt"
    $offline = @(Get-Content -LiteralPath $report -ErrorAction SilentlyContinue)
    @($hostSummary.Value.Trim(), $clientSummary.Value.Trim()) | Add-Content -LiteralPath $report
    foreach ($peerLog in $HostLog, $ClientLog) {
        $desync = [regex]::Match($peerLog, '(?m)^.*Desynced after last valid tick.*$')
        if ($desync.Success) { $desync.Value.Trim() | Tee-Object -FilePath $report -Append | Out-Host }
    }
    $failed = $offline -ccontains 'Offline result: FAIL'
    $incomplete = !$failed -and $offline -cnotcontains 'Offline result: PASS'
    foreach ($phase in 'initial', 'rejoin') {
        $left = [regex]::Match($HostLog, "(?m)^$prefix $phase (\d+/-?\d+)\r?$")
        $right = [regex]::Match($ClientLog, "(?m)^$prefix $phase (\d+/-?\d+)\r?$")
        "=== $phase ===" | Add-Content -LiteralPath $report
        if (!$left.Success -or !$right.Success) {
            'BLOCKED Missing test phase on one or both peers.' | Tee-Object -FilePath $report -Append | Out-Host
            $incomplete = $true
            continue
        }
        if ($left.Groups[1].Value -cne $right.Groups[1].Value) {
            'FAIL The peers started this phase at different ticks or on different maps.' | Tee-Object -FilePath $report -Append | Out-Host
            $failed = $true
            continue
        }
        & pwsh.exe -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File (Join-Path $PSScriptRoot 'Compare-QuicktestSmoke.ps1') -RunPath $Run -RunId $left.Groups[1].Value -RequireAll |
            Tee-Object -FilePath $report -Append | Out-Host
        if ($LASTEXITCODE -eq 1) { $failed = $true }
        elseif ($LASTEXITCODE -ne 0) { $incomplete = $true }
    }
    foreach ($line in $hostSummary.Value.Trim(), $clientSummary.Value.Trim()) {
        $line | Tee-Object -FilePath $report -Append | Out-Host
    }
    Write-Host "Full Quicktest report: $report"
    if ($failed -or $hostSummary.Groups[1].Value -eq 'FAIL' -or $clientSummary.Groups[1].Value -eq 'FAIL') { return 1 }
    if ($incomplete -or $hostSummary.Groups[1].Value -ne 'PASS' -or $clientSummary.Groups[1].Value -ne 'PASS') { return 2 }
    return 0
}

function Watch-Quicktest {
    $run = $env:HSK_LAB_QUICKTEST_RUN
    $token = $env:HSK_LAB_TEST_TOKEN
    $readyPath = Join-Path $run 'Quicktest-Ready.txt'
    $logPath = Join-Path $run 'Host/Player.log'
    $clientLogPath = Join-Path $run 'Client/Player.log'
    $hostTokenPattern = [regex]::Escape("-hsk-lab-autohost=$token") + '(?:\s|$)'
    $clientTokenPattern = [regex]::Escape("-hsk-lab-autojoin=$token") + '(?:\s|$)'
    $interactive = -not $NoPause -and -not [Console]::IsInputRedirected
    if ($interactive) {
        Write-Host 'Type kill and press Enter to stop all RimWorld processes and close this console.'
        Write-Host 'Type exit and press Enter to close just the console.'
    }

    $command = ''
    $status = if ($LaunchFailed) { 'failed' } else { 'waiting' }
    $printedStatus = $null
    $reportedTimeout = $false
    $lastCheck = -1000
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $layout = @{ Processes = @{}; Placed = @{}; Disabled = [bool]$LaunchFailed }
    $lastWindowCheck = -1000
    $layoutDeadline = 240000
    $clientLoaded = $false
    $lastFullCheck = -1000

    while ($true) {
        if ($interactive) {
            while ([Console]::KeyAvailable) {
                $key = [Console]::ReadKey($true)
                if ($key.Key -eq [ConsoleKey]::Enter) {
                    Write-Host
                    if (Invoke-QuicktestCommand $command) {
                        if ($TestAll) {
                            'BLOCKED Full Quicktest ended from the console.' |
                                Add-Content -LiteralPath (Join-Path $run "TestAll-$token.txt")
                            return 2
                        }
                        return 0
                    }
                    $command = ''
                } elseif ($key.Key -eq [ConsoleKey]::Backspace -and $command.Length -gt 0) {
                    $command = $command.Substring(0, $command.Length - 1)
                    [Console]::Write("`b `b")
                } elseif (-not [char]::IsControl($key.KeyChar) -and $command.Length -lt 32) {
                    $command += $key.KeyChar
                    [Console]::Write($key.KeyChar)
                }
            }
        }

        if ($status -eq 'waiting' -and $clock.ElapsedMilliseconds - $lastCheck -ge 1000) {
            $lastCheck = $clock.ElapsedMilliseconds
            $ready = Get-Content -LiteralPath $readyPath -Raw -ErrorAction SilentlyContinue
            if ($ready -and $ready.Trim() -ceq $token) {
                $status = 'ready'
            } else {
                $hostLog = Get-Content -LiteralPath $logPath -Raw -ErrorAction SilentlyContinue
                if ($hostLog -and $hostLog -match $hostTokenPattern -and $hostLog.Contains('HSK Lab quicktest could not')) {
                    $status = 'failed'
                } elseif (-not $reportedTimeout -and $clock.Elapsed.TotalMinutes -ge 4) {
                    Write-Host "The host has not reported readiness. Host log: $logPath"
                    $reportedTimeout = $true
                    if (-not $interactive) { return 1 }
                }
            }
        }

        if ($status -ne 'waiting' -and $status -ne $printedStatus) {
            switch ($status) {
                'ready' {
                    Write-Host 'Host is ready. The client will join when its menu loads.'
                    $layout.Placed.Clear()
                    $readyLayoutDeadline = $clock.ElapsedMilliseconds + 30000
                    $layoutDeadline = if ($interactive) { [Math]::Max($layoutDeadline, $readyLayoutDeadline) } else { $readyLayoutDeadline }
                    $lastWindowCheck = -1000
                }
                'failed' { Write-Host "Quicktest startup failed. Host log: $logPath" }
            }
            $printedStatus = $status
        }

        if ($status -ne 'failed' -and -not $layout.Disabled -and -not ($clientLoaded -and $layout.Placed.Count -eq 2) -and
            $clock.ElapsedMilliseconds -lt $layoutDeadline -and $clock.ElapsedMilliseconds - $lastWindowCheck -ge 1000) {
            $lastWindowCheck = $clock.ElapsedMilliseconds
            if ($status -eq 'ready' -and -not $clientLoaded -and $layout.Processes.ContainsKey('Client')) {
                $clientLog = Get-Content -LiteralPath $clientLogPath -Raw -ErrorAction SilentlyContinue
                if ($clientLog -and $clientLog -match $clientTokenPattern -and $clientLog -match '(?m)^Game loaded\r?$') {
                    # RimWorld can reapply its display preferences when entering the colony.
                    $clientLoaded = $true
                    $layout.Placed.Remove('Client')
                }
            }
            Update-QuicktestWindows $run $token $layout
        }

        if (-not $interactive -and $status -eq 'failed') { return 1 }
        if ($TestAll -and $status -eq 'failed') { return 1 }
        if ($TestAll -and $clock.ElapsedMilliseconds - $lastFullCheck -ge 1000) {
            $lastFullCheck = $clock.ElapsedMilliseconds
            $hostProgress = Get-Content -LiteralPath $logPath -Raw -ErrorAction SilentlyContinue
            $clientProgress = Get-Content -LiteralPath $clientLogPath -Raw -ErrorAction SilentlyContinue
            $result = Complete-FullQuicktest $run $token $hostProgress $clientProgress
            if ($null -ne $result) { return $result }
            if ($clock.Elapsed.TotalMinutes -ge 12) {
                "BLOCKED Full Quicktest timed out. See both Player.log files for the last completed phase." |
                    Tee-Object -FilePath (Join-Path $run "TestAll-$token.txt") -Append | Out-Host
                return 2
            }
        }
        if (-not $TestAll -and -not $interactive -and $status -eq 'ready' -and
            ($layout.Disabled -or $layout.Processes.Count -eq 0 -or
             ($clientLoaded -and $layout.Placed.Count -eq 2) -or $clock.ElapsedMilliseconds -ge $layoutDeadline)) {
            return 0
        }

        Start-Sleep -Milliseconds 150
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    exit (Watch-Quicktest)
}
