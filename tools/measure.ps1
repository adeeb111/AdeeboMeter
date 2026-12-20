# AdeeboMeter - resource measurement (IDEA-003, 5 Dec 2026). Windows PowerShell 5.1, no admin.
#
# What it does, in order:
#   1. Widget alone: measures the AdeeboMeter that is running now (keep the full window closed), for -IdleMinutes.
#   2. Each page: closes AdeeboMeter, starts it with --view <page>, waits -WarmSeconds, measures for -PageSeconds, closes it.
#   3. Starts AdeeboMeter again the normal way, so you're back where you were.
# Every 2 s it reads: private memory, working set, CPU (as a share of the whole PC, all cores), handles, GDI and USER objects.
# Writes a report and a CSV next to each other in %TEMP% and prints where. Nothing is sent anywhere.
#
# Run (from the folder with AdeeboMeter.exe, or pass -Exe):
#   powershell -ExecutionPolicy Bypass -File tools\measure.ps1
#   powershell -ExecutionPolicy Bypass -File tools\measure.ps1 -Quick          (2 min idle, 20 s per page - a first look)
#   powershell -ExecutionPolicy Bypass -File tools\measure.ps1 -Pages overview,mynet,break
#   powershell -ExecutionPolicy Bypass -File tools\measure.ps1 -WidgetOnly -IdleMinutes 480   (8 h soak - is memory growing?)
param(
    [string]$Exe = "",
    [int]$IdleMinutes = 10,
    [int]$WidgetWarmSeconds = 60,
    [int]$WarmSeconds = 15,
    [int]$PageSeconds = 60,
    [string[]]$Pages = @("overview", "mynet", "break", "outages", "dest", "toolbox", "guide", "doctor", "care", "lab", "shell", "health", "storage", "apps"),
    [switch]$Quick,
    [switch]$WidgetOnly,   # the long run (soak): only the widget, e.g. -WidgetOnly -IdleMinutes 480
    [switch]$SkipIdle
)
$ErrorActionPreference = "Stop"
if ($Quick) { if (-not $PSBoundParameters.ContainsKey('IdleMinutes')) { $IdleMinutes = 2 }; if (-not $PSBoundParameters.ContainsKey('PageSeconds')) { $PageSeconds = 20 }; if (-not $PSBoundParameters.ContainsKey('WarmSeconds')) { $WarmSeconds = 10 } }   # what you typed wins

Add-Type @"
using System; using System.Runtime.InteropServices;
public static class Gui { [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr h, uint flags); }
"@

$cores = [Environment]::ProcessorCount
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$csv = Join-Path $env:TEMP "AdeeboMeter-measure-$stamp.csv"
$txt = Join-Path $env:TEMP "AdeeboMeter-measure-$stamp.txt"
"phase,seconds,private_mb,workingset_mb,cpu_pct_system,handles,gdi,user" | Set-Content -Encoding UTF8 $csv

# 19 Dec (T1-8): the app itself - never its AI-assistant helper (AdeeboMeter.exe --mcp), which has the same name
function Find-App {
    $main = Get-CimInstance Win32_Process -Filter "Name = 'AdeeboMeter.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -notmatch '--mcp' } | Select-Object -First 1
    if ($main) { Get-Process -Id $main.ProcessId -ErrorAction SilentlyContinue } }

# measure one process for $seconds; returns a summary object
function Measure-App($p, [string]$phase, [int]$seconds) {
    $rows = @(); $t0 = Get-Date; $p.Refresh(); $lastCpu = $p.TotalProcessorTime; $lastT = Get-Date
    while (((Get-Date) - $t0).TotalSeconds -lt $seconds) {
        Start-Sleep -Seconds 2
        if ($p.HasExited) { Write-Host "  AdeeboMeter closed during '$phase'" -ForegroundColor Yellow; break }
        $p.Refresh(); $now = Get-Date
        $cpu = ($p.TotalProcessorTime - $lastCpu).TotalMilliseconds / (($now - $lastT).TotalMilliseconds * $cores) * 100
        $lastCpu = $p.TotalProcessorTime; $lastT = $now
        $r = [pscustomobject]@{
            Sec = [math]::Round(($now - $t0).TotalSeconds); Priv = $p.PrivateMemorySize64 / 1MB; Ws = $p.WorkingSet64 / 1MB; Cpu = $cpu
            Handles = $p.HandleCount; Gdi = [Gui]::GetGuiResources($p.Handle, 0); User = [Gui]::GetGuiResources($p.Handle, 1)
        }
        $rows += $r
        [string]::Format([Globalization.CultureInfo]::InvariantCulture, "{0},{1},{2:F1},{3:F1},{4:F3},{5},{6},{7}", $phase, $r.Sec, $r.Priv, $r.Ws, $r.Cpu, $r.Handles, $r.Gdi, $r.User) | Add-Content -Encoding UTF8 $csv
        Write-Host ("`r  {0,-10} {1,4}s  private {2,6:N1} MB  cpu {3,6:N3}%  gdi {4,4}  user {5,4}" -f $phase, $r.Sec, $r.Priv, $r.Cpu, $r.Gdi, $r.User) -NoNewline
    }
    Write-Host ""
    if ($rows.Count -lt 2) { return $null }
    $half = [math]::Floor($rows.Count / 2)
    [pscustomobject]@{
        Phase = $phase; Samples = $rows.Count
        PrivAvg = ($rows | Measure-Object Priv -Average).Average; PrivMax = ($rows | Measure-Object Priv -Maximum).Maximum
        WsAvg = ($rows | Measure-Object Ws -Average).Average
        CpuAvg = ($rows | Measure-Object Cpu -Average).Average; CpuMax = ($rows | Measure-Object Cpu -Maximum).Maximum
        GdiStart = $rows[0].Gdi; GdiEnd = $rows[-1].Gdi; UserStart = $rows[0].User; UserEnd = $rows[-1].User
        # growth: the second half's average against the first half's, so one spike isn't "growth"
        GdiGrowth = (($rows[$half..($rows.Count - 1)] | Measure-Object Gdi -Average).Average) - (($rows[0..($half - 1)] | Measure-Object Gdi -Average).Average)
        PrivGrowth = (($rows[$half..($rows.Count - 1)] | Measure-Object Priv -Average).Average) - (($rows[0..($half - 1)] | Measure-Object Priv -Average).Average)
    }
}

function Stop-App { $p = Find-App; if ($p) { Stop-Process -Id $p.Id -Force; Start-Sleep -Seconds 3 } }

# ---- the app and the PC
# Which build: -Exe, else the one built in this repo (tools\..\AdeeboMeter.exe), else the current folder's. Never "whatever is
# running": only one AdeeboMeter runs at a time, so starting a fresh build while the installed one runs just wakes the
# installed one (5 Dec: the first run measured the installed 1.1.7 that way).
$running = Find-App
if ($Exe -eq "") {
    $repoExe = Join-Path (Split-Path $PSScriptRoot -Parent) "AdeeboMeter.exe"
    if (Test-Path $repoExe) { $Exe = (Resolve-Path $repoExe).Path } elseif (Test-Path ".\AdeeboMeter.exe") { $Exe = (Resolve-Path ".\AdeeboMeter.exe").Path } elseif ($running) { $Exe = $running.Path }
}
if ($Exe -eq "" -or -not (Test-Path $Exe)) { Write-Host "Can't find AdeeboMeter.exe - run this from the repo after build_exe.cmd, or pass -Exe <path>." -ForegroundColor Red; exit 1 }
$ver = (Get-Item $Exe).VersionInfo.FileVersion + " - built " + (Get-Item $Exe).LastWriteTime.ToString("yyyy-MM-dd HH:mm")
$other = $running -and ($running.Path -ne $Exe)
$os = (Get-CimInstance Win32_OperatingSystem)
$dpi = "?"; try { $dpi = (Get-ItemProperty "HKCU:\Control Panel\Desktop\WindowMetrics" -Name AppliedDPI -ErrorAction Stop).AppliedDPI } catch { }
$head = @(
    "AdeeboMeter resource measurement - $(Get-Date -Format 'yyyy-MM-dd HH:mm')",
    "App:      $Exe (version $ver)",
    "Windows:  $($os.Caption) build $($os.BuildNumber) - $cores logical cores - $([math]::Round($os.TotalVisibleMemorySize / 1MB, 1)) GB RAM - DPI $dpi",
    "Targets:  widget alone private memory <= 64 MB - idle CPU <= 0.1% of the whole PC - no steady GDI growth",
    ""
)
$head | ForEach-Object { Write-Host $_ }
Write-Host "This closes and restarts AdeeboMeter a few times. Keep the full window closed during the first part, and don't use the PC heavily." -ForegroundColor Cyan
if ($other) { Write-Host "Another AdeeboMeter is running ($($running.Path)). It will be closed so this build can be measured, and started again at the end." -ForegroundColor Yellow }
$go = Read-Host "Start? (y/n)"; if ($go -ne "y") { exit 0 }
$backTo = if ($running) { $running.Path } else { $Exe }

$results = @()
# ---- 1. the widget alone, as it runs now
if (-not $SkipIdle) {
    # always this build, freshly started, so every run is comparable (a copy running since morning carries the day's history)
    Stop-App; Start-Process $Exe; Write-Host "1. Widget alone: started, $WidgetWarmSeconds s to settle..."; Start-Sleep -Seconds $WidgetWarmSeconds; $running = Find-App
    if (-not $running) { Write-Host "  didn't start" -ForegroundColor Red; if ($backTo) { Start-Process $backTo }; exit 1 }
    if ($running.Path -ne $Exe) { Write-Host "  a different AdeeboMeter answered: $($running.Path)" -ForegroundColor Red; Stop-App; if ($backTo) { Start-Process $backTo }; exit 1 }   # your copy is started again
    Write-Host "   measuring for $IdleMinutes min (full window closed)..."
    $r = Measure-App $running "widget" ($IdleMinutes * 60); if ($r) { $results += $r }
}
# ---- 2. each page, from a fresh start
$i = 0
if ($WidgetOnly) { $Pages = @() }
foreach ($pg in $Pages) {
    $i++; Write-Host "2.$i Page '$pg': restart with --view $pg, $WarmSeconds s to settle, $PageSeconds s measured..."
    Stop-App
    Start-Process $Exe -ArgumentList "--view", $pg
    Start-Sleep -Seconds $WarmSeconds
    $p = Find-App; if (-not $p) { Write-Host "  didn't start" -ForegroundColor Yellow; continue }
    if ($p.Path -ne $Exe) { Write-Host "  a different AdeeboMeter answered: $($p.Path) - skipped" -ForegroundColor Yellow; continue }
    $r = Measure-App $p $pg $PageSeconds; if ($r) { $results += $r }
}
# ---- 3. back to normal: the copy that was running before (or this build)
Stop-App; Start-Process $backTo

# ---- the report
$lines = $head + @(
    ("{0,-10} {1,9} {2,9} {3,9} {4,10} {5,9} {6,13} {7,12} {8,12}" -f "phase", "priv avg", "priv max", "ws avg", "cpu avg %", "cpu max %", "gdi start>end", "gdi growth", "priv growth"),
    ("-" * 104)
)
foreach ($r in $results) {
    $lines += ("{0,-10} {1,7:N1}MB {2,7:N1}MB {3,7:N1}MB {4,10:N3} {5,9:N2} {6,6}>{7,-6} {8,12:N1} {9,10:N1}MB" -f $r.Phase, $r.PrivAvg, $r.PrivMax, $r.WsAvg, $r.CpuAvg, $r.CpuMax, $r.GdiStart, $r.GdiEnd, $r.GdiGrowth, $r.PrivGrowth)
}
$w = $results | Where-Object { $_.Phase -eq "widget" } | Select-Object -First 1
$lines += ""
if ($w) {
    $lines += ("Widget alone: private {0:N1} MB (target 64) - {1}" -f $w.PrivMax, $(if ($w.PrivMax -le 64) { "OK" } else { "OVER" }))
    $lines += ("Widget alone: CPU {0:N3}% of the PC (target 0.1) - {1}" -f $w.CpuAvg, $(if ($w.CpuAvg -le 0.1) { "OK" } else { "OVER" }))
    $lines += ("Widget alone: GDI {0} > {1}, growth {2:N1} - {3}" -f $w.GdiStart, $w.GdiEnd, $w.GdiGrowth, $(if ($w.GdiGrowth -le 2) { "steady" } else { "GROWING" }))
}
foreach ($r in $results | Where-Object { $_.Phase -ne "widget" -and $_.GdiGrowth -gt 5 }) { $lines += ("Page {0}: GDI grew by {1:N0} while it sat open - look for a leak" -f $r.Phase, $r.GdiGrowth) }
$lines += ""; $lines += "Samples: $csv"
$lines | Set-Content -Encoding UTF8 $txt
Write-Host ""; $lines | ForEach-Object { Write-Host $_ }
Write-Host ""; Write-Host "Report: $txt" -ForegroundColor Green
