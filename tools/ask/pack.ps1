# The Ask page (ask\): what of it ships, for build_exe.cmd, release.ps1 and store\pack.ps1.
#   tools\ask\pack.ps1                 writes obj\ask.sum - each file's SHA-256 and name. It rides in the exe, which opens no other page
#   tools\ask\pack.ps1 -Stage <dir>    also copies those files to <dir> (the ask folder beside the exe in the zip and the Store package)
# MindBot's type files (*.d.ts, types\) and its ready-made tabs (ui.js, a second copy of the screens in app.js, with the
# Academy) are left out: only the code and knowledge run. Names use /.
param([string]$Src = 'ask', [string]$Out = 'obj\ask.sum', [string]$Stage = '')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path $Src).Path.TrimEnd('\')
$files = Get-ChildItem $root -Recurse -File | Where-Object { $_.Name -notlike '*.d.ts' -and $_.FullName -notlike "$root\mindbot\types\*" -and $_.FullName -ne "$root\mindbot\ui.js" } | Sort-Object FullName
$lines = foreach ($f in $files) {
  $name = $f.FullName.Substring($root.Length + 1)
  if ($Stage) { $to = Join-Path $Stage $name; New-Item -ItemType Directory -Force (Split-Path $to) | Out-Null; Copy-Item $f.FullName $to }
  "$((Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $($name.Replace('\', '/'))"
}
$o = Join-Path (Get-Location) $Out; New-Item -ItemType Directory -Force (Split-Path $o) | Out-Null
[IO.File]::WriteAllText($o, (($lines -join "`n") + "`n"), (New-Object Text.UTF8Encoding $false))
