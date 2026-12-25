@echo off
rem Builds AdeeboMeter.exe from the source in src\ with the C# compiler that ships inside Windows (.NET Framework 4.x).
rem Nothing to install, no administrator rights. Double-click it, or run it from a command prompt.
rem   build_exe.cmd            build, fingerprint, self-test
rem   build_exe.cmd notest     build and fingerprint only
setlocal EnableDelayedExpansion
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    echo The .NET Framework 4 compiler was not found in %WINDIR%\Microsoft.NET - it ships with Windows 10 and 11.
    goto fail
)
taskkill /im AdeeboMeter.exe >nul 2>nul
rem the knowledge (knowledge\*.txt) rides compressed inside the exe and is unpacked only when needed
if not exist obj mkdir obj
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem knowledge\*.txt | ForEach-Object { $b=[IO.File]::ReadAllBytes($_.FullName); $o=[IO.File]::Create('obj\'+$_.BaseName+'.gz'); $z=New-Object IO.Compression.GZipStream($o,[IO.Compression.CompressionLevel]::Optimal); $z.Write($b,0,$b.Length); $z.Close(); $o.Close() }" || goto fail
rem 28 Nov: the switches go into a response file, one per line - 155 knowledge files made the command line 13,000+
rem characters, past cmd's 8,191 limit, and the build failed without a word
set "RSP=obj\build.rsp"
> "%RSP%" echo /nologo /target:winexe /platform:anycpu /optimize+ /win32icon:assets\AdeeboMeter.ico /out:AdeeboMeter.exe
>> "%RSP%" echo /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Management.dll /r:System.Security.dll /r:System.Numerics.dll /r:System.IO.Compression.dll
>> "%RSP%" echo /recurse:src\*.cs
for %%F in (knowledge\*.txt) do >> "%RSP%" echo /resource:obj\%%~nF.gz,AdeeboMeter.knowledge.%%~nF.gz
rem the fonts (assets\fonts, SIL Open Font License) ride compressed the same way - without them the app falls back to Segoe UI
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; Get-ChildItem assets\fonts\*.ttf | ForEach-Object { $b=[IO.File]::ReadAllBytes($_.FullName); $o=[IO.File]::Create('obj\'+$_.BaseName+'.ttf.gz'); $z=New-Object IO.Compression.GZipStream($o,[IO.Compression.CompressionLevel]::Optimal); $z.Write($b,0,$b.Length); $z.Close(); $o.Close() }" || goto fail
for %%F in (assets\fonts\*.ttf) do >> "%RSP%" echo /resource:obj\%%~nF.ttf.gz,AdeeboMeter.font.%%~nF.gz
powershell -NoProfile -ExecutionPolicy Bypass -Command "$b=[IO.File]::ReadAllBytes('docs\lab.html'); $o=[IO.File]::Create('obj\lab.html.gz'); $z=New-Object IO.Compression.GZipStream($o,[IO.Compression.CompressionLevel]::Optimal); $z.Write($b,0,$b.Length); $z.Close(); $o.Close()" || goto fail
>> "%RSP%" echo /resource:obj\lab.html.gz,AdeeboMeter.lab.html.gz
rem the Ask page (ask\) rides in the exe too: an installed copy has no ask\ folder, so the window unpacks it once
if exist ask\index.html ( powershell -NoProfile -ExecutionPolicy Bypass -File tools\ask\pack.ps1 || goto fail
  >> "%RSP%" echo /resource:obj\ask.zip,AdeeboMeter.ask.zip )
for %%F in (assets\emoji\*.png) do >> "%RSP%" echo /resource:assets\emoji\%%~nF.png,AdeeboMeter.emoji.%%~nF.png
"%CSC%" @"%RSP%" || goto fail
rem fingerprint of YOUR build (the compiler stamps a fresh id into every build, so it differs from the releases).
rem To check a downloaded release instead: gh attestation verify AdeeboMeter.exe -R adeeb111/AdeeboMeter
certutil -hashfile AdeeboMeter.exe SHA256 | findstr /v ":" > AdeeboMeter.exe.sha256
echo Built AdeeboMeter.exe   SHA256
type AdeeboMeter.exe.sha256
if /i "%~1"=="notest" goto done
echo.
echo Running the self-test (a few seconds; small windows may flash) ...
start "" /wait AdeeboMeter.exe --selftest
set "RC=!errorlevel!"
findstr /b /c:"FAIL" /c:"SKIP" /c:"ALL PASSED" /c:"FAILED" AdeeboMeter-selftest.txt
if not "!RC!"=="0" (
    echo Self-test FAILED - exit code !RC!. Don't release this build.
    pause
    exit /b !RC!
)
:done
echo.
echo Done. Double-click AdeeboMeter.exe - it offers to install itself, or runs from here.
pause
exit /b 0
:fail
echo Build failed - the reason is above.
pause
exit /b 1
