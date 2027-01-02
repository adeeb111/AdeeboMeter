# The Ask page (ask\): what of it ships, for build_exe.cmd, release.ps1 and store\pack.ps1.
#   tools\ask\pack.ps1                 writes obj\ask.sum - each file's SHA-256 and name. It rides in the exe, which opens no other page
#   tools\ask\pack.ps1 -Stage <dir>    also copies those files to <dir> (the ask folder beside the exe in the zip and the Store package)
# MindBot's type files (*.d.ts, types\) and its ready-made tabs (ui.js, a second copy of the screens in app.js, with the
# Academy) are left out: only the code and knowledge run. Names use /.
param([string]$Src = 'ask', [string]$Out = 'obj\ask.sum', [string]$Stage = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path $Src).Path.TrimEnd('\')
# Journey is the package's (ask\mindbot\journey.js): an older one, a changed file, or one built into app.js stops every build
$pkg = Get-Content "$root\mindbot\package.json" -Raw | ConvertFrom-Json
if (-not $pkg.journey -or $pkg.journey.version -lt 2) { throw 'Ask needs Journey 2 or newer: ask\mindbot is from an older MindBot' }
foreach ($j in $pkg.journey.files.PSObject.Properties) {
  $p = Join-Path $root "mindbot\$($j.Name)"
  if (-not (Test-Path $p) -or (Get-FileHash $p -Algorithm SHA256).Hash -ne $j.Value) { throw "Journey: ask\mindbot\$($j.Name) is missing or changed" }
}
if (Select-String -Path "$root\app.js" -SimpleMatch 'j-replay' -Quiet) { throw 'ask\app.js has an old Journey built in: run tools/ask/build.mjs' }
$files = Get-ChildItem $root -Recurse -File | Where-Object { $_.Name -notlike '*.d.ts' -and $_.FullName -notlike "$root\mindbot\types\*" -and $_.FullName -ne "$root\mindbot\ui.js" } | Sort-Object FullName
$lines = foreach ($f in $files) {
  $name = $f.FullName.Substring($root.Length + 1)
  if ($Stage) { $to = Join-Path $Stage $name; New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null; Copy-Item $f.FullName $to }
  "$((Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($name.Replace('\', '/'))"
}
$o = Join-Path (Get-Location) $Out; New-Item -ItemType Directory -Force (Split-Path $o) | Out-Null
[IO.File]::WriteAllText($o, (($lines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
