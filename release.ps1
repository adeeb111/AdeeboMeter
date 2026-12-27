# Packages a release of AdeeboMeter into dist\ (run on Windows; GitHub Actions runs it for every published release).
#
#   dist\AdeeboMeter-<version>-win64.zip   AdeeboMeter\  AdeeboMeter.exe (installs itself), READ ME.txt,
#                                          AdeeboMeter - Theory of Everything.pdf, SHA256SUMS
#   dist\AdeeboMeter-<version>.zip         the source (the files git tracks)
#   dist\SHA256SUMS                        fingerprints of the exe and both zips
#   dist\RELEASE-NOTES-<version>.md        this version's CHANGELOG section
#
# The version comes from src\Program.cs (Program.Version) - change it there and add a CHANGELOG section, nothing else.
# The GitHub release is tagged v<version> (v1.0, v1.1 ...).
# -TestOnly (GitHub, pushes to dev-*): the exe is built for the self-test, but nothing is packaged - dist\ stays empty, so the
# workflow has nothing to upload (the repository is public: anyone signed in could download it).
# -StoreOnly: only the Store's x64 exe (obj\store\AdeeboMeter.exe, for store\pack.ps1), also for a version that's already released -
# as long as the program's source is still exactly what the tag holds.
param([switch]$NoBuild, [switch]$TestOnly, [switch]$StoreOnly)
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $here

$src = Get-Content -Raw "src\Program.cs"
$m = [regex]::Match($src, 'public const string Version = "([^"]+)"')
if (-not $m.Success) { throw "Version not found in src\Program.cs" }
$ver = $m.Groups[1].Value
Write-Host "AdeeboMeter $ver"

$log = Get-Content -Raw "CHANGELOG.md"
$i = $log.IndexOf("## $ver ")
if ($i -lt 0) { throw "CHANGELOG.md has no section '## $ver (date)' - add it first" }
# hunters17: a version that's already released can't be built again from other code - 1.1.8 must never ship as v1.1.7.
# On GitHub's build the tag is the commit being built (fine); anywhere else an older tag with this number stops it.
$tagged = git rev-parse -q --verify "refs/tags/v$ver^{commit}" 2>$null
$reused = $tagged -and ($tagged -ne (git rev-parse HEAD))
if ($TestOnly) { Write-Host "building for the self-test only, nothing is packaged" }
elseif ($StoreOnly -and $reused) {
    git diff --quiet "v$ver" HEAD -- src knowledge assets docs/lab.html ask ":(exclude)src/SelfTest*.cs"   # the self-test may differ: it does nothing in the app
    if ($LASTEXITCODE -ne 0) { throw "the program changed since v$ver - the Store must get the released code: build it from the tag, or as a new version" }
    Write-Host "the Store's x64 exe, from the same source as v$ver" }
elseif ($reused) { throw "v$ver is already released (tag at $($tagged.Substring(0, 8))) - change Program.Version in src\Program.cs and add a '## <new version>' section to CHANGELOG.md first" }
$j = $log.IndexOf("`n## ", $i + 3)
$section = if ($j -gt 0) { $log.Substring($i, $j - $i) } else { $log.Substring($i) }

# bug-hunt ML-23: the exe is built from the files on disk and the source zip from HEAD - they must be the same files
$dirty = git status --porcelain -- src knowledge assets docs/lab.html ask tools/ask/pack.ps1 build_exe.cmd release.ps1   # docs: lab.html and ask\ ride inside the exe (hunters17); 19 Dec (H8-8): a new file not committed yet counts too
if ($dirty) { throw "Uncommitted changes in the source - commit or stash them first, so the exe and the source zip match:`n$dirty" }

if (-not $NoBuild) {
    $csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    # the knowledge (knowledge\*.txt) rides compressed inside the exe and is unpacked only when needed
    New-Item -ItemType Directory -Force obj | Out-Null
    $res = @()
    foreach ($k in Get-ChildItem knowledge\*.txt) {
        $b = [IO.File]::ReadAllBytes($k.FullName); $gz = "obj\$($k.BaseName).gz"
        $o = [IO.File]::Create($gz); $z = New-Object IO.Compression.GZipStream($o, [IO.Compression.CompressionLevel]::Optimal)
        $z.Write($b, 0, $b.Length); $z.Close(); $o.Close()
        $res += "/resource:$gz,AdeeboMeter.knowledge.$($k.BaseName).gz"
    }
    # the fonts (assets\fonts, SIL Open Font License - OFL-Barlow.txt, OFL-AtkinsonHyperlegible.txt) ride compressed the same way
    foreach ($k in Get-ChildItem assets\fonts\*.ttf) {
        $b = [IO.File]::ReadAllBytes($k.FullName); $gz = "obj\$($k.BaseName).ttf.gz"
        $o = [IO.File]::Create($gz); $z = New-Object IO.Compression.GZipStream($o, [IO.Compression.CompressionLevel]::Optimal)
        $z.Write($b, 0, $b.Length); $z.Close(); $o.Close()
        $res += "/resource:$gz,AdeeboMeter.font.$($k.BaseName).gz"
    }
    $b = [IO.File]::ReadAllBytes((Resolve-Path docs\lab.html).Path); $gz = "obj\lab.html.gz"   # the Network Lab page (LabLink.cs), gzipped
    $o = [IO.File]::Create($gz); $z = New-Object IO.Compression.GZipStream($o, [IO.Compression.CompressionLevel]::Optimal)
    $z.Write($b, 0, $b.Length); $z.Close(); $o.Close()
    $res += "/resource:$gz,AdeeboMeter.lab.html.gz"
    # the Ask page (ask\) is a folder beside the exe; the exe holds the list of its files and their SHA-256 (AskFiles.cs)
    if (Test-Path ask\index.html) { & "$here\tools\ask\pack.ps1"; $res += "/resource:obj\ask.sum,AdeeboMeter.ask.sum" }
    # the emoji faces (assets\emoji, Twemoji, CC-BY 4.0 - assets\emoji\CREDIT.txt): small PNGs, already compressed
    foreach ($k in Get-ChildItem assets\emoji\*.png) { $res += "/resource:assets\emoji\$($k.Name),AdeeboMeter.emoji.$($k.BaseName).png" }
    # the Hall of Fame key (the Adeebo Award's claim code): from the HOF_KEY secret on GitHub's build, or secrets\hof.key
    # on Adeeb's PC - never in the source. One generated file, removed again right after the build.
    $hk = $env:HOF_KEY; if (-not $hk -and (Test-Path secrets\hof.key)) { $hk = (Get-Content -Raw secrets\hof.key).Trim() }
    $extra = @()
    if ($hk) {
        $kb = [Text.Encoding]::UTF8.GetBytes($hk); $m = for ($i = 0; $i -lt $kb.Length; $i++) { $kb[$i] -bxor (($i * 73 + 41) -band 255) }
        "namespace AdeeboMeter { static partial class HallOfFame { static partial void BuildKey(ref string key) { key = Unmask(new byte[] { $($m -join ',') }); } } }" | Set-Content -Encoding ASCII obj\HofKey.cs
        $extra += "obj\HofKey.cs"
    } else { Write-Host "No Hall of Fame key: award cards from this build say 'unofficial build'" }
    # the same switches as build_exe.cmd, in a response file too: ~200 resources on one command line get close to Windows' limit
    $opts = "/nologo", "/target:winexe", "/platform:anycpu", "/optimize+", "/win32icon:assets\AdeeboMeter.ico", "/out:AdeeboMeter.exe", "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.Core.dll", "/r:System.Management.dll", "/r:System.Security.dll", "/r:System.Numerics.dll", "/r:System.IO.Compression.dll", "/recurse:src\*.cs"
    [IO.File]::WriteAllLines((Join-Path $here "obj\release.rsp"), [string[]]($opts + $extra + $res))
    $rc = 0
    if (-not $StoreOnly) { & $csc "@obj\release.rsp"; $rc = $LASTEXITCODE }
    # the Store's own exe, x64 instead of AnyCPU: the Store refused the AnyCPU package from 1.1.9 on (error 5001) and took an x64 one
    if ($rc -eq 0 -and -not $TestOnly) {
        New-Item -ItemType Directory -Force obj\store | Out-Null
        $sopts = $opts | ForEach-Object { if ($_ -eq "/platform:anycpu") { "/platform:x64" } elseif ($_ -eq "/out:AdeeboMeter.exe") { "/out:obj\store\AdeeboMeter.exe" } else { $_ } }
        [IO.File]::WriteAllLines((Join-Path $here "obj\store.rsp"), [string[]]($sopts + $extra + $res))
        & $csc "@obj\store.rsp"; $rc = $LASTEXITCODE
    }
    if (Test-Path obj\HofKey.cs) { Remove-Item obj\HofKey.cs }
    if ($rc -ne 0) { throw "build failed" }
}
if ($StoreOnly) { Get-Item obj\store\AdeeboMeter.exe | Format-Table Name, Length -AutoSize; exit 0 }
if ($TestOnly) { if (Test-Path dist) { Remove-Item -Recurse -Force dist }; exit 0 }   # a released number with other code never gets this far without it
function Sha([string]$p) { (Get-FileHash $p -Algorithm SHA256).Hash.ToLowerInvariant() }

$dist = Join-Path $here "dist"
if (Test-Path $dist) { Remove-Item -Recurse -Force $dist }
$stage = Join-Path $dist "AdeeboMeter"
New-Item -ItemType Directory -Force $stage | Out-Null
# 19 Dec (H8-9): the exe packaged is this version's, whichever way it was made (-NoBuild too)
if (-not (Test-Path AdeeboMeter.exe)) { throw "No AdeeboMeter.exe here - build it first (or drop -NoBuild)" }
$exeVer = (Get-Item AdeeboMeter.exe).VersionInfo.ProductVersion
if ($exeVer -ne $ver -and -not $exeVer.StartsWith("$ver.")) { throw "AdeeboMeter.exe says version $exeVer, this release is $ver - build it again" }
Copy-Item AdeeboMeter.exe $stage
if (Test-Path ask\index.html) { & "$here\tools\ask\pack.ps1" -Stage (Join-Path $stage "ask") }
$t = (Get-Content -Raw "assets\READ ME.txt").Replace("__VERSION__", $ver) -replace "`r?`n", "`r`n"
[IO.File]::WriteAllText((Join-Path $stage "READ ME.txt"), $t, (New-Object Text.UTF8Encoding $false))
Copy-Item "LICENSE" (Join-Path $stage "LICENSE.txt")
Copy-Item "docs\AdeeboMeter-Theory-of-Everything.pdf" (Join-Path $stage "AdeeboMeter - Theory of Everything.pdf")
$exeSum = Sha (Join-Path $stage "AdeeboMeter.exe")
# bug-hunt L-166: every file in the folder, not only the exe
$inner = Get-ChildItem $stage -File -Recurse | Where-Object { $_.Name -ne "SHA256SUMS" } | Sort-Object FullName | ForEach-Object { "$(Sha $_.FullName)  $($_.FullName.Substring($stage.Length + 1).Replace('\', '/'))" }
[IO.File]::WriteAllText((Join-Path $stage "SHA256SUMS"), (($inner -join "`n") + "`n"))   # LF, like dist\SHA256SUMS: sha256sum -c works on Linux, Git Bash and WSL

$win = Join-Path $dist "AdeeboMeter-$ver-win64.zip"
# 19 Dec (H8-14): zipped by hand like tools/finish-release.ps1 - Windows PowerShell 5.1's Compress-Archive writes "AdeeboMeter\file"
# entries (backslashes), which Mac/Linux unzip tools show as odd names. Entry names here always use "/".
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
if (Test-Path $win) { Remove-Item $win -Force }
$zbase = (Split-Path (Resolve-Path $stage).Path -Parent).TrimEnd('\') + '\'
$zs = [IO.File]::Open($win, [IO.FileMode]::CreateNew)
$za = New-Object IO.Compression.ZipArchive($zs, [IO.Compression.ZipArchiveMode]::Create)
try { Get-ChildItem $stage -File -Recurse | Sort-Object FullName | ForEach-Object { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $_.FullName, $_.FullName.Substring($zbase.Length).Replace('\', '/'), [IO.Compression.CompressionLevel]::Optimal) } }
finally { $za.Dispose(); $zs.Dispose() }
$srcZip = Join-Path $dist "AdeeboMeter-$ver.zip"
git archive --format=zip --prefix="AdeeboMeter-$ver/" -o $srcZip HEAD
if ($LASTEXITCODE -ne 0) { throw "git archive failed" }

$sums = "$exeSum  AdeeboMeter.exe`n$(Sha $win)  $(Split-Path -Leaf $win)`n$(Sha $srcZip)  $(Split-Path -Leaf $srcZip)`n"
[IO.File]::WriteAllText((Join-Path $dist "SHA256SUMS"), $sums)
Copy-Item (Join-Path $stage "AdeeboMeter.exe") $dist

$body = ($section -split "`n", 2)[1].Trim()
$body = $body -replace "\r?\n  +(?=\S)", " "      # CHANGELOG wraps bullets at 120 columns; GitHub would show each wrap as a line break
$winName = Split-Path -Leaf $win; $srcName = Split-Path -Leaf $srcZip
$winMB = "{0:N1} MB" -f ((Get-Item $win).Length / 1MB)
$notes = @"
<p align="center"><img src="https://raw.githubusercontent.com/adeeb111/AdeeboMeter/main/docs/favicon.svg" width="72" alt=""></p>
<h1 align="center">AdeeboMeter $ver</h1>
<p align="center"><b>Is it me or the network?</b> One glance tells you.<br>No cloud. No telemetry. Never listens.</p>

## Download

| | File | For |
|---|---|---|
| ⭐ | **[$winName](https://github.com/adeeb111/AdeeboMeter/releases/download/v$ver/$winName)** ($winMB) | Everyone — the app, a READ ME and the Theory of Everything PDF |
| | [AdeeboMeter.exe](https://github.com/adeeb111/AdeeboMeter/releases/download/v$ver/AdeeboMeter.exe) | The app without Ask |
| | [$srcName](https://github.com/adeeb111/AdeeboMeter/releases/download/v$ver/$srcName) | Source code |

**Install in ten seconds:** right-click the zip → **Extract All** → double-click **AdeeboMeter.exe** → **Install**. It installs just for you — no administrator rights — and starts in the bottom-right corner of your screen.
**Update:** run the new exe and choose **Update**; your settings come along. **Remove:** Settings › Apps › AdeeboMeter.

> Not code-signed yet: the signed files replace these within the day.

**Requirements:** Windows 10 or 11 (64-bit), .NET Framework 4.8 (built into Windows). Optional: Wireshark for live capture and *Find my switch port*.

$body

## Verify your download

Built by GitHub Actions on a clean Windows machine with Microsoft's own .NET Framework compiler, from this exact source.

| File | SHA256 |
|---|---|
| AdeeboMeter.exe | ``$exeSum`` |
| $winName | ``$(Sha $win)`` |
| $srcName | ``$(Sha $srcZip)`` |

In PowerShell: ``Get-FileHash .\AdeeboMeter.exe`` — the hash must match.

## Feedback

[Report a problem](https://github.com/adeeb111/AdeeboMeter/issues/new/choose) · [Ideas & questions](https://github.com/adeeb111/AdeeboMeter/discussions) · [Website & suggestion box](https://adeebometer.com/#feedback) · [Full changelog](https://github.com/adeeb111/AdeeboMeter/blob/main/CHANGELOG.md)

<sub>Created by Adeeb Khan · GNU GPL v3 · AdeeboMeter™ and its logo are Adeeb Khan's.</sub>
"@
[IO.File]::WriteAllText((Join-Path $dist "RELEASE-NOTES-$ver.md"), $notes)
Remove-Item -Recurse -Force $stage
Get-ChildItem $dist | Format-Table Name, Length -AutoSize
Write-Host $sums
