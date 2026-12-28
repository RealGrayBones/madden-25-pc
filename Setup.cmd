@echo off
rem Builds the launcher with the C# compiler that comes with Windows, then opens it.
rem Double-click this once. After that, use "Madden 25.exe".
setlocal
cd /d "%~dp0"
set "EXE=Madden 25.exe"
set "NEW=Madden 25.new.exe"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
rem "rebuild" comes from the launcher itself, with no window to read a message in.
set "LOG="
if /i "%~1"=="rebuild" set "LOG=reports\launcher-build.log"
if defined LOG if not exist reports mkdir reports
if defined LOG type nul > "%LOG%"
if not exist "%CSC%" set "PROBLEM=The .NET Framework 4 compiler of Windows was not found." & goto failed

if defined LOG goto quiet
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%NEW%" /win32icon:launcher\icon.ico /win32manifest:launcher\app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll launcher\*.cs
goto compiled
:quiet
"%CSC%" /nologo /target:winexe /optimize+ /codepage:65001 /out:"%NEW%" /win32icon:launcher\icon.ico /win32manifest:launcher\app.manifest /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.IO.Compression.dll launcher\*.cs > "%LOG%" 2>&1
:compiled
if errorlevel 1 set "PROBLEM=The launcher did not compile. The message is above." & goto failed

rem The old launcher can take a moment to close.
for /l %%i in (1,1,20) do (
  move /y "%NEW%" "%EXE%" >nul 2>&1
  if not exist "%NEW%" goto start
  ping -n 2 127.0.0.1 >nul
)
set "PROBLEM=Close the launcher first, then try again."

:failed
if defined LOG >> "%LOG%" echo %PROBLEM%
if defined LOG if exist "%EXE%" start "" "%EXE%" /built /failed & exit /b 1
echo.
echo %PROBLEM%
pause
exit /b 1

:start
start "" "%EXE%" /built
