$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $PSScriptRoot
$dll = Join-Path $PSScriptRoot 'LiveHuntSubnauticaBridge.dll'
$src = Join-Path $PSScriptRoot 'LiveHuntSubnauticaBridge.cs'

Write-Host ''
Write-Host ' ====================================================================' -ForegroundColor Cyan
Write-Host '  Live Hunt for Subnautica (v1.1.1) - 1-Click Telemetry Bridge Setup' -ForegroundColor Cyan
Write-Host '  Copyright (c) 2026 Crimson Gaming' -ForegroundColor Cyan
Write-Host ' ====================================================================' -ForegroundColor Cyan
Write-Host ''

if (-not (Test-Path -LiteralPath $dll) -and -not (Test-Path -LiteralPath $src)) {
    Write-Host " [ERROR] Neither LiveHuntSubnauticaBridge.cs nor the pre-compiled DLL was found in: $PSScriptRoot" -ForegroundColor Red
    Write-Host '         Please extract the full ZIP archive first.' -ForegroundColor Red
    exit 1
}

function Test-SubnauticaDir([string]$p) {
    if (-not $p) { return $false }
    try { return (Test-Path -LiteralPath (Join-Path $p 'Subnautica.exe')) } catch { return $false }
}

Write-Host ' [1/4] Locating Subnautica installation (Steam / Epic / Xbox / Microsoft Store)...' -ForegroundColor Yellow
$cands = New-Object System.Collections.Generic.List[string]

# --- Steam (registry + every library in libraryfolders.vdf) ---
foreach ($reg in @('HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam')) {
    try {
        $props = Get-ItemProperty -Path $reg -ErrorAction SilentlyContinue
        $sp = if ($props.SteamPath) { $props.SteamPath } elseif ($props.InstallPath) { $props.InstallPath } else { $null }
        if ($sp) {
            $sp = $sp -replace '/', '\'
            $cands.Add((Join-Path $sp 'steamapps\common\Subnautica'))
            $vdf = Join-Path $sp 'steamapps\libraryfolders.vdf'
            if (Test-Path -LiteralPath $vdf) {
                $raw = Get-Content -Raw -LiteralPath $vdf
                foreach ($m in [regex]::Matches($raw, '"path"\s+"([^"]+)"')) {
                    $lp = $m.Groups[1].Value -replace '\\\\', '\'
                    $cands.Add((Join-Path $lp 'steamapps\common\Subnautica'))
                }
            }
        }
    } catch {}
}

# --- Epic Games Launcher manifests ---
try {
    $epicManifests = Join-Path $env:ProgramData 'Epic\EpicGamesLauncher\Data\Manifests'
    if (Test-Path -LiteralPath $epicManifests) {
        foreach ($mf in (Get-ChildItem -LiteralPath $epicManifests -Filter '*.item' -ErrorAction SilentlyContinue)) {
            try {
                $j = Get-Content -Raw -LiteralPath $mf.FullName | ConvertFrom-Json
                if ($j.InstallLocation -and (($j.DisplayName -like '*Subnautica*') -or ($j.InstallLocation -like '*Subnautica*'))) {
                    $cands.Add([string]$j.InstallLocation)
                }
            } catch {}
        }
    }
} catch {}

# --- Xbox app / Microsoft Store (C:\XboxGames\Subnautica\Content) ---
try {
    foreach ($drv in (Get-PSDrive -PSProvider FileSystem -ErrorAction SilentlyContinue)) {
        $xg = Join-Path $drv.Root 'XboxGames'
        if (Test-Path -LiteralPath $xg) {
            $cands.Add((Join-Path $xg 'Subnautica\Content'))
            $cands.Add((Join-Path $xg 'Subnautica'))
            foreach ($d in (Get-ChildItem -LiteralPath $xg -Directory -Filter '*Subnautica*' -ErrorAction SilentlyContinue)) {
                $cands.Add((Join-Path $d.FullName 'Content'))
                $cands.Add($d.FullName)
            }
        }
    }
} catch {}
try {
    foreach ($pkg in (Get-AppxPackage -ErrorAction SilentlyContinue | Where-Object { $_.Name -like '*Subnautica*' })) {
        if ($pkg.InstallLocation) {
            $cands.Add([string]$pkg.InstallLocation)
            $cands.Add((Join-Path $pkg.InstallLocation 'Content'))
        }
    }
} catch {}

foreach ($p in @(
    'C:\Program Files (x86)\Steam\steamapps\common\Subnautica',
    'C:\Program Files\Steam\steamapps\common\Subnautica',
    'D:\SteamLibrary\steamapps\common\Subnautica',
    'E:\SteamLibrary\steamapps\common\Subnautica',
    'F:\SteamLibrary\steamapps\common\Subnautica',
    'G:\SteamLibrary\steamapps\common\Subnautica',
    'D:\Steam\steamapps\common\Subnautica',
    'E:\Steam\steamapps\common\Subnautica',
    'C:\Program Files\Epic Games\Subnautica',
    'D:\Epic Games\Subnautica',
    'E:\Epic Games\Subnautica',
    'C:\XboxGames\Subnautica\Content',
    'D:\XboxGames\Subnautica\Content',
    'E:\XboxGames\Subnautica\Content',
    'C:\Program Files\WindowsApps\Subnautica'
)) { $cands.Add($p) }

$snDir = $null
foreach ($c in $cands) {
    if (Test-SubnauticaDir $c) { $snDir = $c; break }
}

while (-not $snDir) {
    Write-Host ' Subnautica was not auto-detected on this PC.' -ForegroundColor Yellow
    $answer = (Read-Host ' Paste your Subnautica folder path (the folder containing Subnautica.exe), or press Enter to cancel').Trim('"').Trim()
    if (-not $answer) { Write-Host ' Cancelled.' -ForegroundColor Yellow; exit 0 }
    if (Test-Path -LiteralPath (Join-Path $answer 'Subnautica.exe') -PathType Leaf) {
        $snDir = $answer
    } elseif ((Split-Path -Leaf $answer) -ieq 'Subnautica.exe' -and (Test-Path -LiteralPath $answer -PathType Leaf)) {
        $snDir = Split-Path -Parent $answer
    } elseif (Test-SubnauticaDir (Join-Path $answer 'Content')) {
        $snDir = Join-Path $answer 'Content'
    } else {
        Write-Host " [ERROR] Subnautica.exe not found in: $answer" -ForegroundColor Red
    }
}
$snDir = (Resolve-Path -LiteralPath $snDir).Path.TrimEnd('\')
Write-Host " [OK] Found Subnautica: $snDir" -ForegroundColor Green
Write-Host ''

Write-Host ' [2/4] Checking BepInEx 5 (x64)...' -ForegroundColor Yellow
$bepDll = Join-Path $snDir 'BepInEx\core\BepInEx.dll'
$doorstop = Join-Path $snDir 'winhttp.dll'
if ((-not (Test-Path -LiteralPath $bepDll)) -or (-not (Test-Path -LiteralPath $doorstop))) {
    Write-Host ' BepInEx 5 not found (or incomplete). Downloading official BepInEx 5.4.23.2 (x64)...' -ForegroundColor Cyan
    try {
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        $url = 'https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.2/BepInEx_win_x64_5.4.23.2.zip'
        $zip = Join-Path $env:TEMP 'BepInEx_win_x64_5.4.23.2.zip'
        Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing
        Expand-Archive -Path $zip -DestinationPath $snDir -Force
        Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
    } catch {
        Write-Host " [ERROR] Could not download/extract BepInEx: $($_.Exception.Message)" -ForegroundColor Red
        Write-Host '         Download BepInEx_win_x64_5.4.23.2.zip from https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2' -ForegroundColor Red
        Write-Host "         and extract it into $snDir, then run this installer again." -ForegroundColor Red
        exit 1
    }
    if (-not (Test-Path -LiteralPath $bepDll)) {
        Write-Host " [ERROR] BepInEx.dll is still missing at: $bepDll" -ForegroundColor Red
        exit 1
    }
    Write-Host " [OK] Installed BepInEx 5.4.23.2 (x64) into $snDir" -ForegroundColor Green
} else {
    Write-Host ' [OK] BepInEx 5 already installed.' -ForegroundColor Green
}
if (Test-Path -LiteralPath $doorstop) {
    Write-Host ' [OK] Doorstop loader winhttp.dll present (BepInEx will load when Subnautica starts).' -ForegroundColor Green
} else {
    Write-Host ' [WARN] winhttp.dll (BepInEx doorstop loader) is missing - BepInEx cannot load without it.' -ForegroundColor Yellow
}
$bepCfg = Join-Path $snDir 'BepInEx\config\BepInEx.cfg'
if (Test-Path -LiteralPath $bepCfg) {
    Write-Host ' [OK] BepInEx has run before (BepInEx\config\BepInEx.cfg exists).' -ForegroundColor Green
} else {
    Write-Host ' [INFO] BepInEx\config\BepInEx.cfg not created yet - it appears the first time Subnautica starts with BepInEx.' -ForegroundColor Gray
}
Write-Host ''

Write-Host ' [3/4] Compiling LiveHuntSubnauticaBridge.dll on this PC against your own Subnautica + BepInEx DLLs...' -ForegroundColor Yellow
$dest = Join-Path $snDir 'BepInEx\plugins\LiveHuntSubnauticaBridge'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
$destDll = Join-Path $dest 'LiveHuntSubnauticaBridge.dll'
$managed = Join-Path $snDir 'Subnautica_Data\Managed'
$compiled = $false
$compileNote = ''

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }

if (-not (Test-Path -LiteralPath $src)) {
    $compileNote = "Bridge source not found at $src"
} elseif (-not (Test-Path -LiteralPath $csc)) {
    $compileNote = 'Windows built-in C# compiler (csc.exe) was not found under C:\Windows\Microsoft.NET\Framework64\v4.0.30319\'
} else {
    $unityCore = Join-Path $managed 'UnityEngine.CoreModule.dll'
    $unityMain = Join-Path $managed 'UnityEngine.dll'
    $gameMscorlib = Join-Path $managed 'mscorlib.dll'
    $missing = @()
    if (-not (Test-Path -LiteralPath $bepDll)) { $missing += $bepDll }
    if ((-not (Test-Path -LiteralPath $unityCore)) -and (-not (Test-Path -LiteralPath $unityMain))) { $missing += $unityCore }
    if ($missing.Count -gt 0) {
        $compileNote = 'Required reference DLLs missing: ' + ($missing -join '; ')
    } else {
        $tmpOut = Join-Path $env:TEMP ('LiveHuntSubnauticaBridge_' + [guid]::NewGuid().ToString('N') + '.dll')
        $cscArgs = New-Object System.Collections.Generic.List[string]
        $cscArgs.Add('/nologo')
        $cscArgs.Add('/target:library')
        $cscArgs.Add('/optimize+')
        $cscArgs.Add('/platform:anycpu')
        $cscArgs.Add('/warn:0')
        $cscArgs.Add('/out:' + $tmpOut)
        # Use the game's own Mono mscorlib when present so there is no clash with the .NET Framework mscorlib.
        if (Test-Path -LiteralPath $gameMscorlib) {
            $cscArgs.Add('/noconfig')
            $cscArgs.Add('/nostdlib+')
            $cscArgs.Add('/reference:' + $gameMscorlib)
            foreach ($extra in @('System.dll', 'System.Core.dll')) {
                $ep = Join-Path $managed $extra
                if (Test-Path -LiteralPath $ep) { $cscArgs.Add('/reference:' + $ep) }
            }
        }
        $cscArgs.Add('/reference:' + $bepDll)
        if (Test-Path -LiteralPath $unityMain) { $cscArgs.Add('/reference:' + $unityMain) }
        if (Test-Path -LiteralPath $unityCore) { $cscArgs.Add('/reference:' + $unityCore) }
        $cscArgs.Add($src)

        $out = & $csc $cscArgs.ToArray() 2>&1
        $code = $LASTEXITCODE
        if ($code -eq 0 -and (Test-Path -LiteralPath $tmpOut)) {
            Copy-Item -LiteralPath $tmpOut -Destination $destDll -Force
            Remove-Item -LiteralPath $tmpOut -Force -ErrorAction SilentlyContinue
            $compiled = $true
            Write-Host " [OK] Compiled with $csc (exit code 0)" -ForegroundColor Green
            Write-Host " [OK] Installed freshly compiled LiveHuntSubnauticaBridge.dll to: $destDll" -ForegroundColor Green
        } else {
            $compileNote = "csc.exe exited with code $code"
            Write-Host ' [WARN] On-PC compile failed. Exact compiler output:' -ForegroundColor Yellow
            foreach ($line in @($out)) { Write-Host "        $line" -ForegroundColor Yellow }
            Remove-Item -LiteralPath $tmpOut -Force -ErrorAction SilentlyContinue
        }
    }
}

if (-not $compiled) {
    if ($compileNote) { Write-Host " [INFO] $compileNote" -ForegroundColor Yellow }
    if (Test-Path -LiteralPath $dll) {
        Write-Host ' [INFO] Falling back to the pre-compiled LiveHuntSubnauticaBridge.dll included in this ZIP...' -ForegroundColor Yellow
        Copy-Item -LiteralPath $dll -Destination $destDll -Force
        Write-Host " [OK] Installed pre-compiled LiveHuntSubnauticaBridge.dll to: $destDll" -ForegroundColor Green
    } else {
        Write-Host ' [ERROR] Compile failed and no pre-compiled LiveHuntSubnauticaBridge.dll is available.' -ForegroundColor Red
        exit 1
    }
}
Write-Host ''

Write-Host ' [4/4] Verifying installation...' -ForegroundColor Yellow
$ok = $true
foreach ($chk in @((Join-Path $snDir 'Subnautica.exe'), $bepDll, $destDll)) {
    if (Test-Path -LiteralPath $chk) {
        Write-Host " [OK] $chk" -ForegroundColor Green
    } else {
        Write-Host " [MISSING] $chk" -ForegroundColor Red
        $ok = $false
    }
}
try {
    $fv = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($destDll)
    Write-Host (" [INFO] Bridge build: " + $(if ($compiled) { 'compiled on this PC' } else { 'pre-compiled fallback' }) + " | size " + (Get-Item -LiteralPath $destDll).Length + " bytes") -ForegroundColor Gray
} catch {}
$running = @(Get-Process -Name 'Subnautica' -ErrorAction SilentlyContinue)
Write-Host ''
Write-Host ' ====================================================================' -ForegroundColor Green
if ($ok) {
    Write-Host '  ALL DONE!' -ForegroundColor Green
} else {
    Write-Host '  FINISHED WITH MISSING FILES (see above).' -ForegroundColor Red
}
if ($running.Count -gt 0) {
    Write-Host '  Subnautica is currently running. CLOSE it completely, then start it' -ForegroundColor Green
    Write-Host '  again (Borderless Windowed) and load your save.' -ForegroundColor Green
} else {
    Write-Host '  Now RESTART Subnautica (Borderless Windowed) and load your save.' -ForegroundColor Green
}
Write-Host '  The overlay will flip to green BRIDGE: LIVE automatically!' -ForegroundColor Green
Write-Host '  If it still says BRIDGE: WAITING, send BepInEx\LogOutput.log from' -ForegroundColor Green
Write-Host "  $snDir" -ForegroundColor Green
Write-Host ' ====================================================================' -ForegroundColor Green
Write-Host ''
