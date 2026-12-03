param(
    [switch]$NoPause,
    [switch]$LaunchFailed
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

function Watch-Quicktest {
    $run = $env:HSK_LAB_QUICKTEST_RUN
    $token = $env:HSK_LAB_TEST_TOKEN
    $readyPath = Join-Path $run 'Quicktest-Ready.txt'
    $logPath = Join-Path $run 'Host/Player.log'
    $hostTokenPattern = [regex]::Escape("-hsk-lab-autohost=$token") + '(?:\s|$)'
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

    while ($true) {
        if ($interactive) {
            while ([Console]::KeyAvailable) {
                $key = [Console]::ReadKey($true)
                if ($key.Key -eq [ConsoleKey]::Enter) {
                    Write-Host
                    if (Invoke-QuicktestCommand $command) { return 0 }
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
                'ready' { Write-Host 'Host is ready. The client will join when its menu loads.' }
                'failed' { Write-Host "Quicktest startup failed. Host log: $logPath" }
            }
            $printedStatus = $status
            if (-not $interactive) {
                if ($status -eq 'ready') { return 0 }
                return 1
            }
        }

        Start-Sleep -Milliseconds 150
    }
}

if ($MyInvocation.InvocationName -ne '.') {
    exit (Watch-Quicktest)
}
