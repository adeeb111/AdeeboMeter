# AdeeboMeter on a real PC for days: starts a portable copy with its own data, writes down what Windows says about it, stops cleanly.
# Windows PowerShell 5.1, no admin. Nothing is sent anywhere. The installed AdeeboMeter and its data are never touched.
#
#   powershell -ExecutionPolicy Bypass -File physical.ps1 -Exe C:\path\AdeeboMeter.exe               72 hours
#   powershell -ExecutionPolicy Bypass -File physical.ps1 -Exe C:\path\AdeeboMeter.exe -Hours 168    7 days
#
# Close your own AdeeboMeter first (tray icon > Quit): only one can run at a time, and this script never closes it for you.
# To stop early: Ctrl+C in this window, or put an empty file named STOP in the results folder. Both stop cleanly and write the report.
# Results: a folder "AdeeboMeter-endurance-<date>" beside this script: readings.csv, events.csv, report.txt, report.json.
# The PC may sleep; that time is marked, not judged. With -KeepAwake it stays awake while this runs.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [double]$Hours = 72,
    [int]$EverySeconds = 30,
    [string]$Folder = "",
    [switch]$KeepAwake,
    [switch]$OpenWindow,      # opens and closes the full window once an hour, as a person would
    [int]$WarmMinutes = 30    # left out of the judgement
)
$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture
if (-not (Test-Path -LiteralPath $Exe)) { Write-Host "Not found: $Exe" -ForegroundColor Red; exit 2 }
if (Get-Process AdeeboMeter -ErrorAction Ignore) { Write-Host "AdeeboMeter is running. Quit it from its tray icon first, then start this again. Nothing was changed." -ForegroundColor Yellow; exit 3 }
Add-Type @"
using System; using System.Text; using System.Runtime.InteropServices;
public static class Q {
  [DllImport("user32.dll")] public static extern uint GetGuiResources(IntPtr h, uint f);
  [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint f);
  [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
  delegate bool CB(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumWindows(CB c, IntPtr l);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [StructLayout(LayoutKind.Sequential)] struct R { public int l, t, r, b; } [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
  public static IntPtr Big(int pid) { IntPtr f = IntPtr.Zero; EnumWindows(delegate(IntPtr h, IntPtr l) { uint p; GetWindowThreadProcessId(h, out p); R r; if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out r) && r.r - r.l >= 700 && r.b - r.t >= 450) { f = h; return false; } return true; }, IntPtr.Zero); return f; }
  public static void Close(IntPtr h) { PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); }
}
"@
if ($Folder -eq "") { $Folder = Join-Path $PSScriptRoot ("AdeeboMeter-endurance-" + (Get-Date -Format "yyyyMMdd-HHmm")) }
$copy = Join-Path $Folder "portable"; New-Item -ItemType Directory -Force $copy | Out-Null
$Folder = (Resolve-Path $Folder).Path; $copy = Join-Path $Folder "portable"; $app = Join-Path $copy "AdeeboMeter.exe"; $stopFile = Join-Path $Folder "STOP"
Copy-Item -LiteralPath $Exe $app -Force
New-Item -ItemType File -Force (Join-Path $copy "AdeeboMeter.portable") | Out-Null      # its own data folder, never the installed one's
if (-not (Test-Path (Join-Path $copy "AdeeboMeter.settings"))) { Set-Content -Encoding ASCII (Join-Path $copy "AdeeboMeter.settings") "setupdone=1" }
if (Test-Path $stopFile) { Remove-Item $stopFile }
$csv = Join-Path $Folder "readings.csv"; $evf = Join-Path $Folder "events.csv"
"time,elapsed_s,private_mb,workingset_mb,cpu_pct_of_pc,handles,threads,gdi,user,pc_cpu_pct,pc_memory_pct,free_disk_gb,gap_s" | Set-Content -Encoding ASCII $csv
"time,what" | Set-Content -Encoding ASCII $evf
function Note($t) { $l = (Get-Date -Format "yyyy-MM-dd HH:mm:ss") + "," + $t; Add-Content -Encoding ASCII $evf $l; Write-Host $l }
$cores = [Environment]::ProcessorCount; $os = Get-CimInstance Win32_OperatingSystem; $sha = [Security.Cryptography.SHA256]::Create(); $fs = [IO.File]::OpenRead($app); $hash = ([BitConverter]::ToString($sha.ComputeHash($fs)) -replace "-", "").ToLower(); $fs.Dispose(); $ver = (Get-Item $app).VersionInfo.FileVersion
$rows = New-Object Collections.Generic.List[object]; $crashes = 0; $starts = 0; $script:p = $null
function Start-Copy { $script:p = Start-Process $app -WorkingDirectory $copy -PassThru; $null = $script:p.Handle; $script:starts++; Note "started, process $($script:p.Id)" }
function Stop-Copy {
    if (-not $script:p -or $script:p.HasExited) { return "it had already ended" }
    # the same polite request an update sends: the program saves and leaves by itself
    try { $e = [Threading.EventWaitHandle]::OpenExisting("Local\AdeeboMeter.quit"); [void]$e.Set(); $e.Dispose() } catch { }
    if ($script:p.WaitForExit(30000)) { return "it left by itself" }
    Stop-Process -Id $script:p.Id -Force; return "ended hard after 30 s"
}
$t0 = Get-Date; $end = $t0.AddHours($Hours); $why = "time is up"; $howStopped = ""
Write-Host "Runs until $($end.ToString('yyyy-MM-dd HH:mm')). Results: $Folder" -ForegroundColor Cyan
if ($KeepAwake) { [void][Q]::SetThreadExecutionState(2147483649) }
$finished = $false; $Error.Clear()
try {
    Start-Copy; Start-Sleep -Seconds 15; $script:p.Refresh(); $h = [Q]::Big($script:p.Id); if ($h -ne [IntPtr]::Zero) { [Q]::Close($h) }
    $lastCpu = $script:p.TotalProcessorTime; $last = Get-Date; $lastHour = 0; $pcCpu = New-Object Diagnostics.PerformanceCounter("Processor", "% Processor Time", "_Total"); [void]$pcCpu.NextValue()
    while ((Get-Date) -lt $end) {
        $until = $last.AddSeconds($EverySeconds); while ((Get-Date) -lt $until) { if (Test-Path $stopFile) { break }; Start-Sleep -Milliseconds 500 }
        if (Test-Path $stopFile) { $why = "the STOP file"; break }
        $now = Get-Date; $span = ($now - $last).TotalSeconds; $gap = if ($span -gt 3 * $EverySeconds) { [math]::Round($span) } else { 0 }
        if ($gap) { Note "no readings for $gap s (sleep, or the PC was very busy)" }
        if ($script:p.HasExited) { $crashes++; Note "AdeeboMeter ended by itself, exit code $($script:p.ExitCode)"; if ($crashes -ge 5) { $why = "it ended by itself 5 times"; break }; Start-Copy; Start-Sleep -Seconds 15; $lastCpu = $script:p.TotalProcessorTime; $last = Get-Date; continue }
        $script:p.Refresh(); $cpu = ($script:p.TotalProcessorTime - $lastCpu).TotalSeconds / $span / $cores * 100; $lastCpu = $script:p.TotalProcessorTime; $last = $now
        $o = Get-CimInstance Win32_OperatingSystem -Property FreePhysicalMemory, TotalVisibleMemorySize; $free = (New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($Folder))).AvailableFreeSpace / 1GB
        $r = [pscustomobject]@{ T = ($now - $t0).TotalSeconds; Priv = $script:p.PrivateMemorySize64 / 1MB; Ws = $script:p.WorkingSet64 / 1MB; Cpu = $cpu; Handles = $script:p.HandleCount; Threads = $script:p.Threads.Count; Gdi = [Q]::GetGuiResources($script:p.Handle, 0); User = [Q]::GetGuiResources($script:p.Handle, 1); Start = $starts }
        $rows.Add($r)
        Add-Content -Encoding ASCII $csv ([string]::Format($inv, "{0},{1:F0},{2:F1},{3:F1},{4:F3},{5},{6},{7},{8},{9:F1},{10:F1},{11:F1},{12}", $now.ToString("yyyy-MM-dd HH:mm:ss"), $r.T, $r.Priv, $r.Ws, $r.Cpu, $r.Handles, $r.Threads, $r.Gdi, $r.User, $pcCpu.NextValue(), (100 - 100 * $o.FreePhysicalMemory / $o.TotalVisibleMemorySize), $free, $gap))
        $hr = [math]::Floor($r.T / 3600); if ($OpenWindow -and $hr -gt $lastHour) { $lastHour = $hr; Start-Process $app -WorkingDirectory $copy; Start-Sleep -Seconds 20; $h = [Q]::Big($script:p.Id); if ($h -ne [IntPtr]::Zero) { [Q]::Close($h); Note "full window opened and closed" } else { Note "the full window didn't open in 20 s" } }
    }
    $finished = $true
}
finally {
    if (-not $finished) { $why = "stopped by hand or by an error: " + $(if ($Error.Count) { $Error[0].ToString() } else { "Ctrl+C" }) }
    $howStopped = Stop-Copy; if ($KeepAwake) { [void][Q]::SetThreadExecutionState(2147483648) }
    # the judgement: readings after the warm-up, the last fifth against the first; a straight line through all of them
    $limit = @{ Priv = 10; Handles = 100; Gdi = 50; User = 50; Threads = 10 }; $use = @($rows | Where-Object { $_.T -ge $WarmMinutes * 60 -and $_.Start -eq $starts }); $checks = @(); $trend = @{}
    if ($use.Count -ge 10) {
        $f = [math]::Max(1, [math]::Floor($use.Count / 5))
        foreach ($k in $limit.Keys) {
            $a = ($use[0..($f - 1)] | Measure-Object $k -Average).Average; $b = ($use[($use.Count - $f)..($use.Count - 1)] | Measure-Object $k -Average).Average; $mt = ($use | Measure-Object T -Average).Average; $mv = ($use | Measure-Object $k -Average).Average; $xy = 0; $xx = 0; $yy = 0
            foreach ($u in $use) { $dx = $u.T - $mt; $dy = $u.$k - $mv; $xy += $dx * $dy; $xx += $dx * $dx; $yy += $dy * $dy }
            $rr = if ($xx * $yy -gt 0) { $xy / [math]::Sqrt($xx * $yy) } else { 0 }; $grow = ($b - $a) -gt $limit[$k] -and $rr -gt 0.5
            $trend[$k] = @{ first = [math]::Round($a, 1); last = [math]::Round($b, 1); per_day = [math]::Round($(if ($xx) { $xy / $xx * 86400 } else { 0 }), 1); r = [math]::Round($rr, 2); limit = $limit[$k]; growing = $grow }
            $checks += [pscustomobject]@{ name = "$k doesn't grow"; expected = "at most $($limit[$k]) more at the end"; got = "$([math]::Round($a, 1)) > $([math]::Round($b, 1)) (r $([math]::Round($rr, 2)))"; result = $(if ($grow) { "fail" } else { "pass" }) }
        }
        $mx = ($use | Measure-Object Priv -Maximum).Maximum; $ca = ($use | Measure-Object Cpu -Average).Average; $av = ($use | Measure-Object Priv -Average).Average
        $checks += [pscustomobject]@{ name = "private memory, hard limit"; expected = "at most 99 MB"; got = "$([math]::Round($mx, 1)) MB at most"; result = $(if ($mx -le 99) { "pass" } else { "fail" }) }
        $checks += [pscustomobject]@{ name = "private memory, target"; expected = "about 64 MB"; got = "$([math]::Round($av, 1)) MB on average"; result = $(if ($av -le 64) { "pass" } else { "fail" }) }
        $checks += [pscustomobject]@{ name = "processor"; expected = "about 0 %, at most 0.5 %"; got = "$([math]::Round($ca, 3)) % of the PC on average"; result = $(if ($ca -le 0.5) { "pass" } else { "fail" }) }
    } else { $checks += [pscustomobject]@{ name = "enough readings"; expected = "10 after the warm-up"; got = "$($use.Count)"; result = "not tested" } }
    $checks += [pscustomobject]@{ name = "never ended by itself"; expected = "0"; got = "$crashes"; result = $(if ($crashes) { "fail" } else { "pass" }) }
    $checks += [pscustomobject]@{ name = "leaves when asked"; expected = "by itself, within 30 s"; got = $howStopped; result = $(if ($howStopped -eq "it left by itself") { "pass" } else { "fail" }) }
    $hoursRun = [math]::Round(((Get-Date) - $t0).TotalHours, 2)
    [pscustomobject]@{ version = $ver; sha256 = $hash; windows = $os.Version; cores = $cores; memory_gb = [math]::Round($os.TotalVisibleMemorySize / 1MB, 1); hours_planned = $Hours; hours_run = $hoursRun; stopped_by = $why; readings = $rows.Count; starts = $starts; trend = $trend; checks = $checks } | ConvertTo-Json -Depth 5 | Set-Content -Encoding UTF8 (Join-Path $Folder "report.json")
    $txt = @("AdeeboMeter $ver, $hoursRun of $Hours hours, stopped by: $why", "SHA256 $hash", "Windows $($os.Version), $cores threads", "") + ($checks | ForEach-Object { "{0,-11} {1,-28} expected {2}; got {3}" -f $_.result, $_.name, $_.expected, $_.got })
    $txt | Set-Content -Encoding UTF8 (Join-Path $Folder "report.txt"); $txt | ForEach-Object { Write-Host $_ }; Write-Host "Report: $(Join-Path $Folder 'report.txt')" -ForegroundColor Green
}
