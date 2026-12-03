#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateSet('Fetch', 'Review', 'Edit', 'ExportPatch', 'Build', 'Test', 'Prepare', 'Start', 'Collect')]
    [string]$Action,

    [ValidateSet('Control', 'HSK')]
    [string]$Profile = 'HSK',

    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,31}$')]
    [string]$Run = 'first',

    [ValidateSet('Host', 'Client', 'Solo')]
    [string]$Role = 'Host',

    [string]$GameRoot = "${env:ProgramFiles(x86)}\Steam\steamapps\common\RimWorld",
    [string]$HskRoot,
    [ValidatePattern('^[a-zA-Z0-9][a-zA-Z0-9_-]{0,31}$')]
    [string]$SavesFromRun,
    [switch]$UseBuiltMultiplayer,
    [switch]$Connect,
    [ValidatePattern('^[a-fA-F0-9]{32}$')]
    [string]$EditId,
    [ValidatePattern('^[0-9]{4}-[a-z0-9]+(?:-[a-z0-9]+)*\.patch$')]
    [string]$PatchName
)

$ErrorActionPreference = 'Stop'
$lab = Join-Path (Split-Path -Parent $PSScriptRoot) '.lab'
$downloads = Join-Path $lab 'downloads'
$hskCommit = '501201033c53e758396c10df6e4ec354de327aa5'
$mpCommit = '27c0912007e3ce545174cf972919922a671d2191'
$mpVersion = '0.10.7'
$gameVersion = '1.5.4409'
$mpId = 'rwmt.multiplayer'
$mpRelease = Join-Path $lab 'mp-release/Multiplayer'
$mpSource = Join-Path $lab "mp-source/Multiplayer-$mpCommit"
$pinnedHsk = Join-Path $lab "hsk-source/Hardcore-SK-$hskCommit"
$overrides = Join-Path $PSScriptRoot 'overrides'
$patchDir = Join-Path $overrides 'multiplayer'
$sourceOverlay = Join-Path $patchDir 'files'
$sourceArchive = Join-Path $downloads 'Multiplayer-27c0912-source.zip'
$buildInfoPath = Join-Path $lab 'mp-build.json'
$runRoot = Join-Path $lab "r/$Profile-$Run"
$game = Join-Path $runRoot 'game'
$instance = Join-Path $runRoot $Role
$manifestPath = Join-Path $runRoot 'manifest.json'
$includeDlc = @('Royalty', 'Ideology', 'Biotech', 'Anomaly')

function Get-Archive($Name, $Url, $Destination, $Content, $ExpectedHash) {
    $complete = Join-Path $Destination '.complete'
    if ((Test-Path -LiteralPath $complete) -and (Test-Path -LiteralPath $Content)) { return }

    $zip = Join-Path $downloads $Name
    if (-not (Test-Path -LiteralPath $zip) -or (Get-Item -LiteralPath $zip).Length -eq 0) {
        $partial = "$zip.partial"
        & curl.exe --fail --location --silent --show-error --retry 2 --output $partial $Url
        if ($LASTEXITCODE -ne 0) { throw "Download failed for $Url." }
        Move-Item -LiteralPath $partial -Destination $zip -Force
    }
    if ($ExpectedHash -and (Get-FileHash -LiteralPath $zip).Hash -ne $ExpectedHash) {
        throw "Unexpected SHA-256 for $zip. Check the archive and fetch it again."
    }
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $Destination, $true)
    if (-not (Test-Path -LiteralPath $Content)) {
        throw "Extraction failed for $zip. Check the archive and fetch it again."
    }
    New-Item -ItemType File -Path $complete -Force | Out-Null
}

function Copy-Tree($Source, $Destination, [string[]]$ExtraArgs = @()) {
    $copyLog = & robocopy.exe $Source $Destination /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP @ExtraArgs
    if ($LASTEXITCODE -ge 8) {
        throw "Could not copy $Source to $Destination (robocopy $LASTEXITCODE).`n$($copyLog -join "`n")"
    }
}

function Read-Xml($Path) {
    return [xml](Get-Content -LiteralPath $Path -Raw)
}

function Get-PackageId($Folder) {
    $about = Join-Path $Folder 'About/About.xml'
    if (Test-Path -LiteralPath $about) {
        return (Read-Xml $about).ModMetaData.packageId
    }
}

function Write-ModsConfig($Template, [string[]]$Ids, [string]$Version, $Destination) {
    [xml]$config = if ($Template) { Read-Xml $Template } else { '<ModsConfigData><version/><activeMods/><knownExpansions/></ModsConfigData>' }
    $config.ModsConfigData.version = $Version
    $mods = $config.ModsConfigData.SelectSingleNode('activeMods')
    $mods.RemoveAll()
    foreach ($id in $Ids) {
        $item = $config.CreateElement('li')
        $item.InnerText = $id.ToLowerInvariant()
        [void]$mods.AppendChild($item)
    }
    $config.Save($Destination)
}

function Enable-DevelopmentMode($ConfigRoot) {
    $path = Join-Path $ConfigRoot 'Prefs.xml'
    [xml]$prefs = if (Test-Path -LiteralPath $path) { Read-Xml $path } else { '<PrefsData/>' }
    $setting = $prefs.SelectSingleNode('/PrefsData/devMode')
    if (-not $setting) {
        $setting = $prefs.CreateElement('devMode')
        [void]$prefs.DocumentElement.AppendChild($setting)
    }
    if ($setting.InnerText -ne 'True') {
        $setting.InnerText = 'True'
        $prefs.Save($path)
    }
}

function Write-LocalServerSettings($ConfigRoot) {
    @'
<?xml version="1.0" encoding="utf-8"?>
<SettingsBlock>
  <ModSettings Class="Multiplayer.Client.MpSettings">
    <serverSettings>
      <directAddress>127.0.0.1:30502</directAddress>
      <direct>True</direct>
      <lan>False</lan>
      <debugMode>True</debugMode>
    </serverSettings>
  </ModSettings>
</SettingsBlock>
'@ | Set-Content -LiteralPath (Join-Path $ConfigRoot 'Mod_Multiplayer_Multiplayer.xml') -Encoding utf8
}

$patchFiles = if (Test-Path -LiteralPath $patchDir) {
    Get-ChildItem -LiteralPath $patchDir -File -Filter '*.patch' | Sort-Object Name
}
$patchInfo = @($patchFiles | ForEach-Object {
    [ordered]@{ name = $_.Name; sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
})
$sourceInfo = @(if (Test-Path -LiteralPath $sourceOverlay) {
    Get-ChildItem -LiteralPath $sourceOverlay -File -Recurse | Sort-Object FullName | ForEach-Object {
        [ordered]@{
            path = [IO.Path]::GetRelativePath($sourceOverlay, $_.FullName).Replace('\', '/')
            sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash
        }
    }
})
$hasMpOverrides = $patchInfo.Count -gt 0 -or $sourceInfo.Count -gt 0
$overrideJson = ConvertTo-Json -InputObject ([ordered]@{ patches = $patchInfo; files = $sourceInfo }) -Depth 4 -Compress
$overrideHash = [Convert]::ToHexString([System.Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($overrideJson)))

function Get-StagedMultiplayer {
    if (-not (Test-Path -LiteralPath $buildInfoPath)) { throw 'Multiplayer has no local build. Run Build first.' }
    $build = Get-Content -LiteralPath $buildInfoPath -Raw | ConvertFrom-Json
    if ($build.commit -ne $mpCommit -or $build.overrideHash -ne $overrideHash) {
        throw 'Multiplayer source revision or overrides changed. Run Build again.'
    }
    $source = Join-Path $lab "builds/$($build.id)/Multiplayer-$mpCommit"
    if (-not (Test-Path -LiteralPath "$source/AssembliesCustom/Multiplayer.dll")) {
        throw "Local Multiplayer build is incomplete at $source. Run Build again."
    }
    return $source
}

function New-MultiplayerSource([switch]$ForReview, [switch]$ForEdit) {
    if (-not (Test-Path -LiteralPath $sourceArchive)) {
        throw 'Multiplayer source archive is missing. Run Fetch first.'
    }
    $id = [guid]::NewGuid().ToString('N')
    $stage = Join-Path $lab "builds/$id"
    $source = Join-Path $stage "Multiplayer-$mpCommit"
    New-Item -ItemType Directory -Path $stage | Out-Null
    [System.IO.Compression.ZipFile]::ExtractToDirectory($sourceArchive, $stage)
    if ($patchFiles -or $ForReview -or $ForEdit) {
        & git -C $source init --quiet
        if ($LASTEXITCODE -ne 0) { throw 'Could not initialize the temporary Multiplayer directory.' }
        & git -C $source config --local core.longpaths true
        if ($LASTEXITCODE -ne 0) { throw 'Could not configure long paths for the temporary Multiplayer directory.' }
        if ($ForReview -or $ForEdit) {
            & git -C $source config --local core.autocrlf false
            if ($LASTEXITCODE -ne 0) { throw 'Could not configure line endings in the temporary review directory.' }
            & git -C $source config --local core.eol lf
            if ($LASTEXITCODE -ne 0) { throw 'Could not configure the original line endings for review.' }
            if ($ForReview) {
                & git -C $source -c core.safecrlf=false add --all
                if ($LASTEXITCODE -ne 0) { throw 'Could not index the original Multiplayer files for review.' }
            }
        }
        foreach ($patch in $patchFiles) {
            & git -C $source apply -- $patch.FullName
            if ($LASTEXITCODE -ne 0) { throw "Could not apply $($patch.Name) to Multiplayer $mpCommit." }
        }
    }
    foreach ($file in $sourceInfo) {
        $destination = Join-Path $source $file.path
        if (Test-Path -LiteralPath $destination) {
            throw "Multiplayer source overlay already exists upstream or in a patch: $($file.path). Move the edit to a patch."
        }
        New-Item -ItemType Directory -Path (Split-Path -Parent $destination) -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $sourceOverlay $file.path) -Destination $destination
    }
    if ($ForEdit) {
        & git -C $source -c core.safecrlf=false add --all
        if ($LASTEXITCODE -ne 0) { throw 'Could not index the current Multiplayer overrides for editing.' }
        Set-Content -LiteralPath (Join-Path $stage 'edit.txt') -Value "$mpCommit/$overrideHash" -Encoding utf8
    }
    return @{ Id = $id; Stage = $stage; Source = $source }
}

switch ($Action) {
    'Fetch' {
        foreach ($folder in @($downloads, "$lab/mp-release", "$lab/mp-source", "$lab/hsk-source")) {
            New-Item -ItemType Directory -Path $folder -Force | Out-Null
        }
        Get-Archive "Multiplayer-v$mpVersion.zip" "https://github.com/rwmt/Multiplayer/releases/download/v$mpVersion/Multiplayer-v$mpVersion.zip" "$lab/mp-release" "$mpRelease/About/About.xml" '69F107250E2D3C40940667F851A35A825337CB4A8260996B4B86ABB993E14CF6'
        Get-Archive 'Multiplayer-27c0912-source.zip' "https://codeload.github.com/rwmt/Multiplayer/zip/$mpCommit" "$lab/mp-source" "$mpSource/Source/Client/Multiplayer.csproj" 'A4574A29118288FDE59D3988D3BF7BB6302D5D2149CDC26902969DFF901F8987'
        Get-Archive 'Hardcore-SK-5012010.zip' "https://codeload.github.com/HardcoreSK/Hardcore-SK/zip/$hskCommit" "$lab/hsk-source" "$pinnedHsk/ModsConfig.xml"
        break
    }
    'Review' {
        if (-not $hasMpOverrides) {
            Write-Output 'No Multiplayer overrides to review.'
            break
        }
        $review = New-MultiplayerSource -ForReview
        & git -C $review.Source -c core.safecrlf=false add --intent-to-add --all
        if ($LASTEXITCODE -ne 0) { throw 'Could not index new Multiplayer files for review.' }
        & git -C $review.Source diff --check
        if ($LASTEXITCODE -ne 0) { throw 'The Multiplayer overrides failed git diff --check.' }
        Write-Output "Multiplayer changes against $mpCommit"
        & git --no-pager -C $review.Source diff --color=auto
        if ($LASTEXITCODE -ne 0) { throw 'Could not show the Multiplayer changes.' }
        Write-Output "Multiplayer source: $($review.Source)"
        break
    }
    'Edit' {
        $edit = New-MultiplayerSource -ForEdit
        Write-Output "Edit ID: $($edit.Id)"
        Write-Output "Multiplayer source: $($edit.Source)"
        break
    }
    'ExportPatch' {
        if (-not $EditId -or -not $PatchName) { throw 'Pass -EditId from Edit and a -PatchName such as 0004-my-fix.patch.' }
        if ($patchFiles -and $PatchName -le @($patchFiles)[-1].Name) {
            throw 'Use a patch name that sorts after the current patches.'
        }
        $stage = Join-Path $lab "builds/$EditId"
        $marker = Join-Path $stage 'edit.txt'
        if (-not (Test-Path -LiteralPath $marker) -or (Get-Content -LiteralPath $marker) -ne "$mpCommit/$overrideHash") {
            throw 'The Edit ID is invalid or the Multiplayer overrides changed. Run Edit again.'
        }
        $source = Join-Path $stage "Multiplayer-$mpCommit"
        if ($sourceInfo.Count -gt 0) {
            & git --literal-pathspecs -C $source diff --quiet -- $sourceInfo.path
            if ($LASTEXITCODE -ne 0) { throw 'Edit source overlay files in overrides/multiplayer/files directly.' }
        }
        & git -C $source diff --check
        if ($LASTEXITCODE -ne 0) { throw 'The Multiplayer edits failed git diff --check.' }
        $generated = Join-Path $stage 'export.patch'
        & git -C $source diff --no-ext-diff --no-textconv --no-renames --no-color --binary --src-prefix=a/ --dst-prefix=b/ "--output=$generated" --
        if ($LASTEXITCODE -ne 0) { throw 'Could not export the Multiplayer patch.' }
        if ((Get-Item -LiteralPath $generated).Length -eq 0) { throw 'No changes to tracked files to export.' }
        New-Item -ItemType Directory -Path $patchDir -Force | Out-Null
        $destination = Join-Path $patchDir $PatchName
        Move-Item -LiteralPath $generated -Destination $destination
        Write-Output "Generated patch: $destination"
        break
    }
    'Build' {
        $build = New-MultiplayerSource
        $buildSource = $build.Source
        & dotnet build "$buildSource/Source/Client/Multiplayer.csproj" -c Release --packages "$lab/nuget" --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Multiplayer build failed.' }
        $buildInfo = Join-Path $build.Stage 'build.json'
        [ordered]@{ id = $build.Id; commit = $mpCommit; overrideHash = $overrideHash } |
            ConvertTo-Json | Set-Content -LiteralPath $buildInfo -Encoding utf8
        Move-Item -LiteralPath $buildInfo -Destination $buildInfoPath -Force
        break
    }
    'Test' {
        $testSource = if ($hasMpOverrides) { Get-StagedMultiplayer } else { $mpSource }
        & dotnet test "$testSource/Source/Tests/Tests.csproj" -c Release "-p:RestorePackagesPath=$lab/nuget" --nologo
        if ($LASTEXITCODE -ne 0) { throw 'Multiplayer unit tests failed.' }
        break
    }
    'Prepare' {
        if (Test-Path -LiteralPath $runRoot) {
            throw "Run already exists at $runRoot. Pick a new -Run to keep the existing saves and logs."
        }
        $saveSource = if ($SavesFromRun) {
            $source = Join-Path $lab "r/$Profile-$SavesFromRun"
            if (-not (Test-Path -LiteralPath "$source/manifest.json" -PathType Leaf)) {
                throw "Save source run is not prepared at $source."
            }
            $source
        }
        $GameRoot = (Resolve-Path -LiteralPath $GameRoot).Path
        $installedVersion = (Get-Content -LiteralPath (Join-Path $GameRoot 'Version.txt') -Raw).Trim()
        if ($installedVersion -notmatch "^$([regex]::Escape($gameVersion))(\s|$)") {
            throw "Expected RimWorld $gameVersion. Found $installedVersion at $GameRoot."
        }
        $mpAssembly = '1.5/AssembliesCustom/Multiplayer.dll'
        if (-not (Test-Path -LiteralPath "$mpRelease/$mpAssembly")) {
            throw "Multiplayer release is missing. Run Fetch first."
        }
        $buildSource = if ($UseBuiltMultiplayer -or ($Profile -eq 'HSK' -and $hasMpOverrides)) { Get-StagedMultiplayer }
        $HskRoot = if ($HskRoot) { (Resolve-Path -LiteralPath $HskRoot).Path } else { $pinnedHsk }
        $template = if ($Profile -eq 'HSK') { Join-Path $HskRoot 'ModsConfig.xml' }
        if ($template -and -not (Test-Path -LiteralPath $template)) {
            throw "HSK profile is missing at $template. Run Fetch or pass the root of an HSK checkout with -HskRoot."
        }
        $modSource = if (Test-Path -LiteralPath "$HskRoot/Mods/Harmony/About/About.xml") { "$HskRoot/Mods" } else { "$GameRoot/Mods" }

        $officialIds = @('ludeon.rimworld')
        foreach ($dlc in $includeDlc) {
            $id = Get-PackageId (Join-Path $GameRoot "Data/$dlc")
            if ($id) { $officialIds += $id.ToLowerInvariant() }
        }
        $ids = if ($template) {
            @((Read-Xml $template).ModsConfigData.activeMods.li | Where-Object { $_ -ne $mpId })
        } else {
            @('zetrith.prepatcher', 'brrainz.harmony') + $officialIds
        }
        $modsById = @{}
        foreach ($folder in Get-ChildItem -LiteralPath $modSource -Directory) {
            $id = Get-PackageId $folder.FullName
            if (-not $id -or $id -eq $mpId -or $id -notin $ids) { continue }
            if ($modsById.ContainsKey($id)) { throw "Duplicate active package ID: $id in $modSource." }
            $modsById[$id] = $folder
        }
        $missing = @($ids | Where-Object { $_ -notin $officialIds -and -not $modsById.ContainsKey($_) })
        if ($missing) { throw "Profile references packages missing from the game or mod source: $($missing -join ', ')." }
        $lastDlc = [array]::FindLastIndex([string[]]$ids, [Predicate[string]]{ param($id) $id -in $officialIds })
        if ($lastDlc -lt 0) { throw 'The profile must include RimWorld Core.' }
        $ordered = [System.Collections.Generic.List[string]]::new([string[]]$ids)
        $ordered.Insert($lastDlc + 1, $mpId)
        # RocketMan's Soyuz plugin changes pawn tick frequency based on the local camera.
        $multiplayerExcludedMods = @($ordered | Where-Object { $_ -eq 'krkr.rocketman' })
        foreach ($id in $multiplayerExcludedMods) { [void]$ordered.Remove($id) }

        Copy-Tree $GameRoot $game @('/XD', 'Mods', 'Source', '/XF', 'steam_appid.txt')
        $gameMods = Join-Path $game 'Mods'
        New-Item -ItemType Directory -Path $gameMods -Force | Out-Null
        foreach ($folder in $modsById.Values) {
            Copy-Tree $folder.FullName (Join-Path $gameMods $folder.Name)
        }
        $mpDest = Join-Path $gameMods 'Multiplayer'
        Copy-Tree $mpRelease $mpDest
        if ($buildSource) {
            Copy-Tree "$buildSource/Assemblies" "$mpDest/1.5/Assemblies"
            Copy-Tree "$buildSource/AssembliesCustom" "$mpDest/1.5/AssembliesCustom"
        }
        if ($template -and (Test-Path -LiteralPath "$overrides/hsk/Mods")) {
            Copy-Tree "$overrides/hsk/Mods" $gameMods @('/IS', '/IT')
        }

        $playerRoles = @('Host', 'Client')
        if ($template) { $playerRoles += 'Solo' }
        foreach ($playerRole in $playerRoles) {
            $dataRoot = Join-Path $runRoot $playerRole
            $configRoot = Join-Path $dataRoot 'Config'
            New-Item -ItemType Directory -Path $configRoot -Force | Out-Null
            if ($template) {
                Copy-Tree "$HskRoot/Config" $configRoot
                if (Test-Path -LiteralPath "$HskRoot/CharacterEditor") {
                    Copy-Tree "$HskRoot/CharacterEditor" "$dataRoot/CharacterEditor"
                }
            }
            $playerMods = if ($playerRole -eq 'Solo') { $ids } else { $ordered }
            if ($template -and (Test-Path -LiteralPath "$overrides/hsk/Config")) {
                Copy-Tree "$overrides/hsk/Config" $configRoot @('/IS', '/IT')
            }
            Write-ModsConfig $template $playerMods $installedVersion (Join-Path $configRoot 'ModsConfig.xml')
            Enable-DevelopmentMode $configRoot
            if ($playerRole -ne 'Solo') { Write-LocalServerSettings $configRoot }
            if ($saveSource) {
                foreach ($folder in @('Saves', 'MpReplays')) {
                    $previous = Join-Path $saveSource "$playerRole/$folder"
                    if (Test-Path -LiteralPath $previous -PathType Container) {
                        Copy-Tree $previous (Join-Path $dataRoot $folder)
                    }
                }
            }
        }
        [ordered]@{
            profile = $Profile
            gameVersionFile = $installedVersion
            gameAssemblySha256 = (Get-FileHash -LiteralPath "$game/RimWorldWin64_Data/Managed/Assembly-CSharp.dll").Hash
            hskCommit = if ($template -and $HskRoot -eq $pinnedHsk) { $hskCommit }
            hskRoot = if ($template) { $HskRoot }
            multiplayerVersion = $mpVersion
            multiplayerCommit = $mpCommit
            multiplayerBuild = if ($buildSource) { 'local' } else { 'release' }
            multiplayerExcludedMods = $multiplayerExcludedMods
            multiplayerPatches = if ($buildSource) { ,$patchInfo } else { ,@() }
            multiplayerSourceFiles = if ($buildSource) { ,$sourceInfo } else { ,@() }
            multiplayerSha256 = (Get-FileHash -LiteralPath "$mpDest/$mpAssembly").Hash
            modsConfigSha256 = (Get-FileHash -LiteralPath "$runRoot/Host/Config/ModsConfig.xml").Hash
            activeMods = @($ordered)
        } | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $manifestPath -Encoding utf8
        Write-Output "Prepared $Profile ($($ordered.Count) packages): $runRoot"
        break
    }
    'Start' {
        if (-not (Test-Path -LiteralPath $manifestPath) -or -not (Test-Path -LiteralPath "$instance/Config/ModsConfig.xml")) {
            throw "Run or role is not prepared at $instance."
        }
        if ($Connect -and $Role -ne 'Client') { throw '-Connect requires -Role Client.' }
        $playerLog = Join-Path $instance 'Player.log'
        if (Test-Path -LiteralPath $playerLog) {
            Copy-Item -LiteralPath $playerLog -Destination (Join-Path $instance 'Player-prev.log') -Force
        }
        $savePath = $instance.Replace('\', '/')
        $launchArgs = @(
            "`"-savedatafolder=$savePath`"",
            "`"-username=Lab$Role`"",
            '-logFile', "`"$playerLog`"",
            '-screen-fullscreen', '0', '-screen-width', '1120', '-screen-height', '720'
        )
        if ($Connect) { $launchArgs += '-connect=127.0.0.1:30502' }
        $process = Start-Process -FilePath "$game/RimWorldWin64.exe" -WorkingDirectory $game -ArgumentList $launchArgs -PassThru
        Write-Output "Started $Profile $Role (PID $($process.Id)). Log: $playerLog"
        break
    }
    'Collect' {
        if (-not (Test-Path -LiteralPath $manifestPath)) { throw "Run is not prepared at $runRoot." }
        $report = Join-Path $runRoot "report-$(Get-Date -Format 'yyyyMMdd-HHmmss-fff')"
        New-Item -ItemType Directory -Path $report | Out-Null
        Copy-Item -LiteralPath $manifestPath -Destination $report
        foreach ($playerRole in @('Host', 'Client', 'Solo')) {
            $dataRoot = Join-Path $runRoot $playerRole
            if (-not (Test-Path -LiteralPath $dataRoot)) { continue }
            $roleReport = Join-Path $report $playerRole
            New-Item -ItemType Directory -Path $roleReport | Out-Null
            foreach ($file in @('Player.log', 'Player-prev.log', 'Quicktest-Hang.log', 'Config/ModsConfig.xml')) {
                $path = Join-Path $dataRoot $file
                if (Test-Path -LiteralPath $path) { Copy-Item -LiteralPath $path -Destination $roleReport }
            }
            foreach ($folder in @('MpDesyncs', 'MpReplays', 'Saves')) {
                $path = Join-Path $dataRoot $folder
                if (-not (Test-Path -LiteralPath $path)) { continue }
                $latest = Get-ChildItem -LiteralPath $path -File | Sort-Object LastWriteTime -Descending | Select-Object -First 1
                if ($latest) {
                    $destination = New-Item -ItemType Directory -Path (Join-Path $roleReport $folder)
                    Copy-Item -LiteralPath $latest.FullName -Destination $destination.FullName
                }
            }
        }
        Write-Output "Collected: $report"
        break
    }
}
exit 0
