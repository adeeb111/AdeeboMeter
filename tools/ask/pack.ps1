# Packs the Ask page (ask\) into obj\ask.zip for build_exe.cmd, which puts it inside AdeeboMeter.exe: an installed copy
# has no ask\ folder next to it, so the window unpacks this on its first open (AskWindow.Folder).
# MindBot's type files (*.d.ts, types\) and its ready-made tabs (ui.js, a second copy of the screens in app.js, with the
# Academy) are left out: only the code and knowledge run. Entry names use / (ZIP's rule;
# Compress-Archive in PowerShell 5.1 writes \ and that breaks other readers).
param([string]$Src = 'ask', [string]$Out = 'obj\ask.zip')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$root = (Resolve-Path $Src).Path.TrimEnd('\')
if (Test-Path $Out) { Remove-Item $Out -Force }
$zip = [IO.Compression.ZipFile]::Open((Join-Path (Get-Location) $Out), 'Create')
try {
  Get-ChildItem $root -Recurse -File | Where-Object { $_.Name -notlike '*.d.ts' -and $_.FullName -notlike "$root\mindbot\types\*" -and $_.FullName -ne "$root\mindbot\ui.js" } | Sort-Object FullName | ForEach-Object {
    $name = $_.FullName.Substring($root.Length + 1).Replace('\', '/')
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $_.FullName, $name, 'Optimal')
  }
} finally { $zip.Dispose() }
