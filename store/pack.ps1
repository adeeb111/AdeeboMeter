# Builds the Microsoft Store package from the x64 AdeeboMeter.exe that release.ps1 already built (obj\store) and the self-test passed:
#   store\out\AdeeboMeter-<version>.msixbundle   upload this in Partner Center (Microsoft signs it after review)
# x64 only: the Store refused the AnyCPU x64 + arm64 bundle from 1.1.9 on (error 5001). Windows 11 on ARM runs the x64 one emulated;
# the download from the website is still AnyCPU, native on ARM. Uploads stay a .msixbundle: the app was published as one.
# Needs the Windows SDK's makeappx / makepri (GitHub's windows-latest machines have them). Usage: store\pack.ps1 [path\to\AdeeboMeter.exe]
param([string]$Exe = "obj\store\AdeeboMeter.exe")
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Set-Location $root
if (-not (Test-Path $Exe)) { throw "$Exe not found - run release.ps1 first" }

$m = [regex]::Match((Get-Content -Raw "src\Program.cs"), 'public const string Version = "([^"]+)"')
if (-not $m.Success) { throw "Version not found in src\Program.cs" }
# bug-hunt L-248: a "-beta" (or any suffix) can't be a Store version - stop rather than guess
if ($m.Groups[1].Value -notmatch '^\d+(\.\d+){0,3}$') { throw "Version '$($m.Groups[1].Value)' isn't plain numbers - the Store takes only a released version (no -beta)" }
$parts = @($m.Groups[1].Value.Split('.')); while ($parts.Count -lt 3) { $parts += "0" }
# bug-hunt L-227: the Store wants four numbers and the last one 0 - a real 4th number would be lost, so it stops
if ($parts.Count -ge 4 -and $parts[3] -ne "0") { throw "Version $($m.Groups[1].Value) has a 4th number - the Store's last number must be 0; use x.y.z" }
$ver = ($parts[0..2] -join ".") + ".0"
# the Store takes only a higher number than its last package; 2.0.0 reached it as 2.0.2.0 (2.0.1.0 was a test build that went live).
# So the first release after 2.0.0 must be 2.0.3 or higher - after it, this floor does nothing
if ([version]$ver -lt [version]"2.0.2.0") { $ver = "2.0.2.0"; Write-Host "numbered $ver for the Store: a lower number is refused" }
# bug-hunt L-247: the exe must be the one built from this source (its product version says which)
$exeVer = (Get-Item $Exe).VersionInfo.ProductVersion
if ($exeVer -and $exeVer -ne $m.Groups[1].Value) { throw "$Exe says version $exeVer, but src\Program.cs says $($m.Groups[1].Value) - build it again (release.ps1) first" }
$pe = [IO.File]::ReadAllBytes((Resolve-Path $Exe).Path)   # the machine type from the file itself: PowerShell 7 gives no ProcessorArchitecture
if ([BitConverter]::ToUInt16($pe, [BitConverter]::ToInt32($pe, 0x3C) + 4) -ne 0x8664) { throw "$Exe isn't the x64 build - release.ps1 makes it in obj\store" }
Write-Host "Store package $ver"

$kits = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
$tool = Get-ChildItem $kits -Recurse -Filter makeappx.exe -ErrorAction SilentlyContinue | Where-Object FullName -like "*\x64\*" |
  Sort-Object @{ Expression = { $v = [regex]::Match($_.FullName, '\\(\d+\.\d+\.\d+\.\d+)\\').Groups[1].Value; if ($v) { [version]$v } else { [version]'0.0' } } } -Descending | Select-Object -First 1   # by version, as sign.ps1 (L-164)
if (-not $tool) { throw "makeappx.exe not found - install the Windows SDK" }
$bin = Split-Path $tool.FullName

$out = Join-Path $root "store\out"; $parts = Join-Path $root "store\obj\parts"
foreach ($d in $out, $parts) { if (Test-Path $d) { Remove-Item -Recurse -Force $d }; New-Item -ItemType Directory -Force $d | Out-Null }
foreach ($arch in @("x64")) {
  $stage = Join-Path $root "store\obj\pkg-$arch"
  if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }; New-Item -ItemType Directory -Force $stage | Out-Null
  Copy-Item $Exe (Join-Path $stage "AdeeboMeter.exe")
  Copy-Item "store\images" (Join-Path $stage "images") -Recurse
  Copy-Item "LICENSE" (Join-Path $stage "LICENSE.txt")
  $man = (Get-Content -Raw "store\Package.appxmanifest").Replace("__VERSION__", $ver).Replace("__ARCH__", $arch)
  [IO.File]::WriteAllText((Join-Path $stage "AppxManifest.xml"), $man, (New-Object Text.UTF8Encoding $false))
  # resources.pri lets Windows pick the right icon size (taskbar, Start, Settings)
  $cfg = Join-Path $root "store\obj\priconfig-$arch.xml"
  & "$bin\makepri.exe" createconfig /cf $cfg /dq en-US /pv 10.0.0 /o | Out-Null
  if ($LASTEXITCODE -ne 0) { throw "makepri createconfig failed" }
  & "$bin\makepri.exe" new /pr $stage /cf $cfg /mn (Join-Path $stage "AppxManifest.xml") /of (Join-Path $stage "resources.pri") /o
  if ($LASTEXITCODE -ne 0) { throw "makepri new failed" }
  # the Ask page, after makepri: it would read the page's file names as resources of the app
  if (Test-Path ask\index.html) { & "$root\tools\ask\pack.ps1" -Stage (Join-Path $stage "ask") }
  & "$bin\makeappx.exe" pack /d $stage /p (Join-Path $parts "AdeeboMeter-$ver-$arch.msix") /o
  if ($LASTEXITCODE -ne 0) { throw "makeappx pack ($arch) failed" }
}
$bundle = Join-Path $out "AdeeboMeter-$ver.msixbundle"
& "$bin\makeappx.exe" bundle /d $parts /p $bundle /bv $ver /o
if ($LASTEXITCODE -ne 0) { throw "makeappx bundle failed" }
Remove-Item -Recurse -Force (Join-Path $root "store\obj")
Get-Item $bundle | Format-Table Name, Length -AutoSize
