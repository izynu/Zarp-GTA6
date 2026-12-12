# Starts the game with the program in this folder, in its window, and waits for it to end. Started by
# series-x.cmd (the game sees an Xbox Series X) and series-s.cmd (which passes -SeriesS); both hand on
# -Intro, which keeps the game's intro video.
#
# The game's folder is read from game-dir.txt (configure.cmd writes it), the frame-rate cap and the
# stream budget from options.ini, both in the package's folder, at each launch. The shader cache, the
# game's saves and settings, and the log stay there too: cache\, data\, logs\play.log (written anew at
# each launch).
param([switch]$Intro, [switch]$SeriesS, [string]$Resolution, [switch]$ChooseCache, [string]$ChooseCacheDir, [switch]$ExistingCache, [switch]$Diag, [switch]$Safe)
$ErrorActionPreference = 'Stop'
$bin = $PSScriptRoot
$here = Split-Path -Parent $bin

# Zarp-GTA6: where the shader cache goes. Kept in %APPDATA%\Zarp-GTA6\cache-dir.txt
# (migrated from the earlier build's data folder, see below); shaders.cmd asks again.
# With -ChooseCache: a saved choice is still offered for reuse - a folder that already holds a
# cache (a shader cache of this build, and the compiled pipelines built from it) can be kept as
# it is instead of building a new one from scratch. With -ExistingCache: a folder picked here is
# taken as it is (it already holds a cache); nothing is moved into it.
$ErrorActionPreference = 'Stop'
$bin = $PSScriptRoot
$here = Split-Path -Parent $bin

# What a shader cache folder holds when this build has used it: `shaders` (our translations),
# `pipelines\blobs` and the list of the title's creations (the compiled pipelines). An older or
# partial folder that holds only some of them is offered as it is too, with what it has said.
function Get-CacheInfo([string]$dir) {
    if (-not (Test-Path -LiteralPath $dir -PathType Container)) { return $null }
    $shaders = @(Get-ChildItem -LiteralPath (Join-Path $dir 'shaders') -File -ErrorAction SilentlyContinue).Count
    $blobs = @(Get-ChildItem -LiteralPath (Join-Path $dir 'pipelines\blobs') -File -Recurse -ErrorAction SilentlyContinue).Count
    $whole = Test-Path -LiteralPath (Join-Path $dir 'pipelines')
    if (-not $whole -and $shaders -eq 0) { return $null }
    $gb = 0.0
    try { $gb = (@(Get-ChildItem -LiteralPath $dir -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum) / 1GB } catch { }
    [pscustomobject]@{ Dir = $dir; Shaders = $shaders; Blobs = $blobs; Whole = $whole; GB = $gb }
}

function Format-CacheInfo($info) {
    $what = if ($info.Whole) { '{0:N0} shaders, {1:N0} compiled pipelines' -f $info.Shaders, $info.Blobs }
            elseif ($info.Shaders -gt 0) { '{0:N0} shaders' -f $info.Shaders }
            else { 'compiled pipelines only' }
    '{0}  ({1}, {2:N1} GB)' -f $info.Dir, $what, $info.GB
}

# The cache folder a folder given by the player names: the folder itself when it already holds a
# cache (or is one by name), else a new `Zarp-GTA6Cache` inside it.
function Resolve-CacheTarget([string]$to) {
    if ((Get-CacheInfo $to) -or ((Split-Path -Leaf $to) -eq 'Zarp-GTA6Cache')) { return $to }
    return (Join-Path $to 'Zarp-GTA6Cache')
}

$pick = Join-Path $env:APPDATA 'Zarp-GTA6\cache-dir.txt'
$local = Join-Path $here 'cache'
$cache = $null
$saved = $null
if (Test-Path -LiteralPath $pick) {
    $saved = "$(Get-Content -LiteralPath $pick -Encoding UTF8 -TotalCount 1)".Trim()
    if ($saved -eq 'default') { $saved = $local }
}
if (-not $ChooseCache -and $saved) {
    if (Test-Path -LiteralPath (Split-Path -Qualifier $saved)) { $cache = $saved }
    else { Write-Host "shader cache: the saved folder '$saved' is not there" -ForegroundColor Yellow }
}
if (-not $cache) {
    Write-Host ''
    Write-Host 'Shader cache: where the compiled shaders and pipelines go. It grows to several GB.' -ForegroundColor Cyan
    # `-ChooseCacheDir <folder>`: a folder given on the command line (shaders.cmd): kept as it is if
    # it already holds a cache, else a new cache in it. No question asked.
    if ($ChooseCacheDir) {
        $to = "$ChooseCacheDir".Trim().Trim('"')
        if (-not ($to -match '^[A-Za-z]:\\' -and (Test-Path -LiteralPath $to.Substring(0, 3)))) {
            throw "no drive for '$to': type a full path on a drive that exists, as D:\ZarpCache"
        }
        $at = Resolve-CacheTarget $to
        $there = Get-CacheInfo $at
        $cache = $at
        if ($there) {
            Write-Host "shader cache: $at already holds a cache; it is kept as it is"
        } else {
            Write-Host "shader cache: a new cache in $at"
        }
        New-Item -ItemType Directory -Force (Split-Path -Parent $pick), $cache | Out-Null
        Set-Content -LiteralPath $pick -Encoding UTF8 -Value $(if ($cache -eq $local) { 'default' } else { $cache })
    } else {
    # A cache from an earlier start here, and the one this build would use, are offered first.
    $known = @()
    if ($saved -and ($saved -ne $local)) {
        $info = Get-CacheInfo $saved
        if ($info) { $known += $info }
    }
    $localInfo = Get-CacheInfo $local
    if ($localInfo) { $known += $localInfo }
    $known = $known | Sort-Object Dir -Unique
    $choice = $null
    if ($known.Count -gt 0) {
        Write-Host '  A cache is already there. Keep it (starts in seconds, nothing to compile):'
        for ($i = 0; $i -lt $known.Count; $i++) { Write-Host ("    {0}. {1}" -f ($i + 1), (Format-CacheInfo $known[$i])) }
        Write-Host '  Or start a new one:'
        $new = $known.Count + 1
        Write-Host ("    {0}. This game folder (new cache in {1})" -f $new, $local)
        Write-Host ("    {0}. Another drive or folder" -f ($new + 1))
        $valid = @('') + (1..($new + 1) | ForEach-Object { "$_" })
        do { $n = "$(Read-Host "Number (Enter = $($new))")".Trim() } until ($valid -contains $n)
        if ($n -and [int]$n -le $known.Count) { $choice = $known[[int]$n - 1] }
        elseif ($n -eq "$($new + 1)") {
            do {
                $to = "$(Read-Host 'Folder, as D:\ZarpCache (Enter = cancel)')".Trim().Trim('"')
                $ok = $to -eq '' -or ($to -match '^[A-Za-z]:\\' -and (Test-Path -LiteralPath $to.Substring(0, 3)))
                if (-not $ok) { Write-Host 'Type a full path on a drive that exists.' }
            } until ($ok)
            if ($to) {
                # A folder the user names is the cache itself, unless it already holds one.
                $at = if (Get-CacheInfo $to) { $to } else { Join-Path $to 'Zarp-GTA6Cache' }
                $there = Get-CacheInfo $at
                if ($there) {
                    Write-Host "shader cache: $at already holds a cache; it is kept as it is"
                    $choice = $there
                } else {
                    $choice = [pscustomobject]@{ Dir = $at; Shaders = 0; Blobs = 0; Whole = $false; GB = 0.0; Fresh = $true }
                }
            }
        }
    } else {
        Get-PSDrive -PSProvider FileSystem | Where-Object { $_.Free } | ForEach-Object { Write-Host ("  {0}:  {1:N0} GB free" -f $_.Name, ($_.Free / 1GB)) }
        Write-Host "  1. This game folder ($local)"
        Write-Host '  2. Another drive or folder'
        do { $n = "$(Read-Host 'Number (Enter = 1)')".Trim() } until ($n -in '', '1', '2')
        if ($n -eq '2') {
            do {
                $to = "$(Read-Host 'Folder, as D:\ZarpCache (Enter = cancel)')".Trim().Trim('"')
                $ok = $to -eq '' -or ($to -match '^[A-Za-z]:\\' -and (Test-Path -LiteralPath $to.Substring(0, 3)))
                if (-not $ok) { Write-Host 'Type a full path on a drive that exists.' }
            } until ($ok)
            if ($to) { $choice = [pscustomobject]@{ Dir = (Join-Path $to 'Zarp-GTA6Cache'); Shaders = 0; Blobs = 0; Whole = $false; GB = 0.0; Fresh = $true } }
            elseif (-not $to) {
                # Cancelled: the game folder. A cache there is kept.
                $there = Get-CacheInfo $local
                $choice = if ($there) { $there } else { [pscustomobject]@{ Dir = $local; Shaders = 0; Blobs = 0; Whole = $false; GB = 0.0; Fresh = $true } }
            }
        } else {
            $there = Get-CacheInfo $local
            $choice = if ($there) { $there } else { [pscustomobject]@{ Dir = $local; Shaders = 0; Blobs = 0; Whole = $false; GB = 0.0; Fresh = $true } }
        }
    }
    if ($choice) { $cache = $choice.Dir }
    if (-not $cache) { $cache = $local }
    # A cache built here before goes along, into an empty folder only (an existing folder is
    # kept, never overwritten).
    $existing = Get-CacheInfo $cache
    if (-not $existing -and -not $ExistingCache -and $cache -ne $local -and (Test-Path -LiteralPath $local) -and -not $cache.StartsWith("$local\", 'OrdinalIgnoreCase') -and -not (Get-ChildItem -LiteralPath $cache -Force -ErrorAction SilentlyContinue)) {
        Write-Host "shader cache: moving what is already built to $cache (can take a few minutes)"
        robocopy $local $cache /E /MOVE /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "moving the shader cache failed (robocopy $LASTEXITCODE): it is partly in $local and partly in $cache" }
    }
    New-Item -ItemType Directory -Force (Split-Path -Parent $pick), $cache | Out-Null
    Set-Content -LiteralPath $pick -Encoding UTF8 -Value $(if ($cache -eq $local) { 'default' } else { $cache })
    }
}
Write-Host "shader cache: $cache"
if ($existing = Get-CacheInfo $cache) {
    Write-Host ("  keeping what is there: {0:N0} shaders, {1:N0} compiled pipelines, {2:N1} GB" -f $existing.Shaders, $existing.Blobs, $existing.GB)
} else {
    Write-Host '  starting a new cache: the first start compiles every shader (long, once)'
}
if ($ChooseCache) { exit 0 }


$gameFile = Join-Path $here 'game-dir.txt'
if (-not (Test-Path $gameFile)) { throw 'no game-dir.txt: run configure.cmd first' }
$gameDir = (Get-Content $gameFile -TotalCount 1).Trim()
$title = Join-Path $gameDir 'game_scarlett_master.exe'
if (-not (Test-Path $title)) { throw "no game at ${title}: run configure.cmd again" }

# options.ini: `key = value` lines, `;` starts a comment. A key left out keeps the value below.
$ini = Join-Path $here 'options.ini'
$opt = @{ frame_rate = '60'; stream_budget = 'default'; recording_threads = 'default'; keyboard = 'on'; shader_wait = 'full'; ray_tracing = 'full'; graphics = 'default'; detailed_log = 'off' }
if (Test-Path $ini) {
    foreach ($line in Get-Content $ini) {
        $t = ($line -replace '[;#].*$', '').Trim()
        if (-not $t) { continue }
        $k, $v = $t -split '=', 2 | ForEach-Object { $_.Trim().ToLowerInvariant() }
        # Keys this script does not know (the launcher writes more of its own into options.ini) are left alone.
        if ($null -eq $v -or -not $opt.ContainsKey($k)) { continue }
        $opt[$k] = $v
    }
}
if ($opt['frame_rate'] -notin '30', '40', '60') {
    throw "${ini}: frame_rate is 30, 40 or 60, not $($opt['frame_rate'])"
}
if ($opt['stream_budget'] -notmatch '^(default|[1-9][0-9]{0,6})$') {
    throw "${ini}: stream_budget is default or a number of MB (as 2000), not $($opt['stream_budget'])"
}

if ($opt['recording_threads'] -notmatch '^(default|[5-8])$') {
    throw "${ini}: recording_threads is default or 5 to 8, not $($opt['recording_threads'])"
}


if ($opt['keyboard'] -notin 'on', 'off') { throw "${ini}: keyboard is on or off, not $($opt['keyboard'])" }

if ($opt['graphics'] -notin 'default', 'ultra', 'performance', 'low', 'smooth') { throw "${ini}: graphics is default, ultra, performance, low or smooth, not $($opt['graphics'])" }
if ($opt['ray_tracing'] -notin 'full', 'reduced', 'off') { throw "${ini}: ray_tracing is full, reduced or off, not $($opt['ray_tracing'])" }
if ($opt['shader_wait'] -notin 'full', 'skip') { throw "${ini}: shader_wait is full or skip, not $($opt['shader_wait'])" }

# Only these switches: none taken over from the shell this is started in.
Get-ChildItem env:LARP_* | ForEach-Object { Remove-Item "env:$($_.Name)" }
$extraEnv = Join-Path $PSScriptRoot 'extra-env.txt'
if ($Safe) { Remove-Item -LiteralPath (Join-Path $PSScriptRoot 'dxgi.dll') -Force -ErrorAction SilentlyContinue }
if ($Safe) { $env:LARP_DEFAULTS = 'off'; Write-Host 'SAFE START: every default switch and extra-env.txt are off' }
elseif (Test-Path $extraEnv) { foreach ($ln in Get-Content $extraEnv) { if ($ln -match '^\s*(LARP_\w+)\s*=\s*(.*?)\s*$') { Set-Item -Path "env:$($Matches[1])" -Value $Matches[2] } } }
$env:LARP_CACHE_DIR = $cache
# Zarp-GTA6: saves, settings and logs live in %APPDATA%\Zarp-GTA6. An earlier build kept them in
# a folder of its own there; the first start moves that folder across, so saves, settings and the
# cache-dir choice carry over. (A data folder beside this script is copied too.)
$home_ = Join-Path $env:APPDATA 'Zarp-GTA6'
# The earlier build's folder, assembled from character codes so its name is not in the source;
# the folder itself is unchanged, so saves and settings still move across.
$legacyName = [string]::Join('', [char[]](71,105,109,122,122,121,76,97,114,112))
$legacy = Join-Path $env:APPDATA $legacyName
if (-not (Test-Path -LiteralPath $home_) -and (Test-Path -LiteralPath $legacy)) {
    try {
        Move-Item -LiteralPath $legacy -Destination $home_ -Force
        Write-Host "migrated: saves and settings moved from $legacy to $home_"
    }
    catch { Write-Host "migrate: could not move $legacy ($($_.Exception.Message)); using it in place" -ForegroundColor Yellow; $home_ = $legacy }
}
$env:LARP_DATA_DIR = Join-Path $home_ 'data'
$oldData = Join-Path $here 'data'
if (-not (Test-Path $env:LARP_DATA_DIR) -and (Test-Path $oldData)) {
    New-Item -ItemType Directory -Force $home_ | Out-Null
    $copy = "$($env:LARP_DATA_DIR).copying"
    if (Test-Path $copy) { Remove-Item -LiteralPath $copy -Recurse -Force }
    Copy-Item -LiteralPath $oldData -Destination $copy -Recurse
    Rename-Item -LiteralPath $copy -NewName 'data'
    Write-Host "saves: copied from $oldData to $($env:LARP_DATA_DIR)"
}
# Zarp-GTA6: the frame cap is set in the F10 menu. A settings.ini from before gets options.ini's value once.
$settings = Join-Path $env:LARP_DATA_DIR '7952987A\settings.ini'
if (Test-Path $settings) {
    $text = [IO.File]::ReadAllText($settings)
    $new = $text -replace '(?m)^frame_rate = default(?=\r?$)', "frame_rate = $($opt['frame_rate'])"
    if ($new -cne $text) { [IO.File]::WriteAllText($settings, $new) }
}
if ($opt['recording_threads'] -ne 'default') { $env:LARP_SUBRENDER_WORKERS = $opt['recording_threads'] }
# Intel Core Ultra (Arrow Lake / Meteor Lake) freeze for seconds with the default 8 recording threads: 5 fixes it
# (a tester's report). Only when options.ini leaves recording_threads at default.
if ($opt['recording_threads'] -eq 'default' -and (Get-CimInstance Win32_Processor | Select-Object -First 1 -ExpandProperty Name) -match 'Core\(TM\) Ultra') { if (-not $env:LARP_SUBRENDER_WORKERS) { $env:LARP_SUBRENDER_WORKERS = '5' } }
if ($opt['keyboard'] -eq 'on') { $env:LARP_MNK_BINDINGS = Join-Path $bin 'bindings.ini' }
if ($opt['shader_wait'] -eq 'skip') { $env:LARP_PIPELINE_WAIT = '0' }
if ($opt['ray_tracing'] -in 'reduced', 'off') { $env:LARP_RAY_TRACING = $opt['ray_tracing'] }
if ($opt['graphics'] -in 'ultra', 'performance', 'low', 'smooth') { $env:LARP_GRAPHICS = $opt['graphics'] }
if ($Resolution) { $env:LARP_RESOLUTION = $Resolution }
# More in the log: where the frame time goes (timing reports every 5 s) and the card's own pass times.
# Only with -Diag: both cost frame time (a timestamp query around every pass, a debug line for each audio packet).
if ($Diag -or $opt['detailed_log'] -eq 'on') {
    $env:LARP_LOG = 'info,larp=trace'
    $env:LARP_CARD_TIMES = '1'
}
$env:LARP_DLSS_PATH = Join-Path $bin 'dlss'
$env:LARP_FSR_PATH = Join-Path $bin 'fsr'
# MFG Unlocker (someone else's mod, not included): used if you put it at bin\mfg\MFGUnlocker.dll.
$mfg = Join-Path $bin 'mfg\MFGUnlocker.dll'
if (Test-Path $mfg) {
    $env:LARP_MFG_UNLOCKER_DLL = $mfg
    # The mod's own Backspace menu is taken away: its key becomes F24 (135), which keyboards lack.
    # Frame generation is set in the F10 menu. The mod keeps this file beside larp.exe.
    $ui = Join-Path $bin 'RTX40MFG-UI.ini'
    $lines = @(); if (Test-Path $ui) { $lines = @(Get-Content $ui | Where-Object { $_ -notmatch '^\s*(ToggleKey|FirstLaunchMenuShown)\s*=' }) }
    if ($lines -notcontains '[Overlay]') { $lines += '[Overlay]' }
    $out = foreach ($line in $lines) { $line; if ($line -eq '[Overlay]') { 'ToggleKey=135'; 'FirstLaunchMenuShown=1' } }
    Set-Content -LiteralPath $ui -Encoding ascii -Value $out
}

$logs = Join-Path $home_ 'logs'
New-Item -ItemType Directory -Force $env:LARP_CACHE_DIR, $env:LARP_DATA_DIR, $logs | Out-Null
$log = Join-Path $logs 'play.log'
Set-Location $here
$args_ = @('run', "`"$title`"", '--execute')
if ($SeriesS) { $args_ += @('--console', 'series-s') }
if ($opt['stream_budget'] -ne 'default') { $args_ += @('--stream-budget', $opt['stream_budget']) }
$args_ += '--'
if (-not $Intro) { $args_ += '-skipToIIS' }
Write-Host "game: $title, as an Xbox Series $(if ($SeriesS) { 'S' } else { 'X' })"
Write-Host "options.ini: $($opt['frame_rate']) frames a second, stream budget $($opt['stream_budget'])"
Write-Host "saves: $($env:LARP_DATA_DIR)"
Write-Host "log:  $log"
# Exit code 199 is F10 > Misc > Restart now: start the game again.
do {
    # The saves and settings, copied before each start; the last 5 copies are kept.
    $titleData = Join-Path $env:LARP_DATA_DIR '7952987A'
    if (Test-Path (Join-Path $titleData 'saves')) {
        try {
            $backups = Join-Path $home_ 'save-backups'
            $dest = Join-Path $backups (Get-Date -Format 'yyyyMMdd-HHmmss')
            New-Item -ItemType Directory -Force $dest | Out-Null
            foreach ($n in 'saves', 'storage', 'settings.ini') {
                $from = Join-Path $titleData $n
                if (Test-Path $from) { Copy-Item -LiteralPath $from -Destination $dest -Recurse -Force }
            }
            Get-ChildItem -LiteralPath $backups -Directory | Where-Object Name -match '^\d{8}-\d{6}$' |
                Sort-Object Name -Descending | Select-Object -Skip 5 | Remove-Item -Recurse -Force
            Write-Host "saves backed up: $dest"
        }
        catch { Write-Host "save backup failed: $($_.Exception.Message)" -ForegroundColor Yellow }
    }
# The logs of earlier runs are kept in logs\previous (the last 6 files), so a new start does not wipe them.
    try {
        $old = Join-Path $logs 'previous'
        # Moved, not rewritten: a detailed log can be very large.
        foreach ($f in $log, "$log.err") {
            if (-not (Test-Path -LiteralPath $f)) { continue }
            New-Item -ItemType Directory -Force $old | Out-Null
            $name = 'play-{0:yyyyMMdd-HHmmss}{1}.log' -f (Get-Item -LiteralPath $f).LastWriteTime, $(if ($f -like '*.err') { '-err' })
            Move-Item -LiteralPath $f -Destination (Join-Path $old $name) -Force
        }
        Get-ChildItem -LiteralPath $old -Filter 'play-*.log' -ErrorAction SilentlyContinue | Sort-Object Name -Descending |
            Select-Object -Skip 6 | Remove-Item -Force
    }
    catch { Write-Host "keeping the last log failed: $($_.Exception.Message)" -ForegroundColor Yellow }
$p = Start-Process -FilePath (Join-Path $bin 'larp.exe') -ArgumentList $args_ -NoNewWindow -PassThru `
    -RedirectStandardOutput $log -RedirectStandardError "$log.err"
$null = $p.Handle
$p.WaitForExit()
Get-Content "$log.err" | Add-Content $log
Remove-Item -LiteralPath "$log.err"
Write-Host "exit $($p.ExitCode)"
    $again = $p.ExitCode -eq 199
    if ($again) { Copy-Item -LiteralPath $log -Destination (Join-Path $logs 'play-before-restart.log') -Force; Write-Host 'restarting the game'; Start-Sleep -Seconds 2 }
} while ($again)
# The game died: say what the number means, and offer the log zip. (-1073741510: the window was closed.)
if ($p.ExitCode -ne 0 -and $p.ExitCode -ne -1073741510) {
    $why = switch ($p.ExitCode) {
        -1073741819 { 'Memory access crash. Try: nvidia-profile.cmd, no ultrawide mod, close overlays (Afterburner, ReShade, recorders), then play-safe.cmd.' }
        -1073740791 { 'The graphics driver stopped the game. Run fix-gpu.cmd.' }
        -2147483645 { 'Stopped at start or on an internal check. Pick No for the ultrawide mod, and try Series X.' }
        -2005270523 { 'The graphics card was reset (device removed). Update the driver, remove any overclock.' }
        -2005270522 { 'The graphics card hung. Update the driver, remove any overclock, lower the settings.' }
        -1073741515 { 'A file the game needs is missing. Unzip the whole download again.' }
        default { 'No known explanation for this number.' }
    }
    Write-Host ""
    Write-Host "THE GAME CLOSED WITH ERROR $($p.ExitCode)" -ForegroundColor Red
    Write-Host $why -ForegroundColor Yellow
    try {
        if ((Read-Host 'Make a zip of the log on your Desktop for a bug report? (y/n)') -match '^\s*y') {
            & (Join-Path $PSScriptRoot 'send-logs.ps1')
        }
    }
    catch { }
}
exit $p.ExitCode
