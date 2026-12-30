@echo off
setlocal
cd /d "%~dp0"
title Building RetroBar

where dotnet >nul 2>nul
if errorlevel 1 goto nosdk
dotnet --list-sdks | findstr /b "10." >nul
if errorlevel 1 goto nosdk

set PROFILE=x64
if /i "%PROCESSOR_ARCHITECTURE%"=="ARM64" set PROFILE=ARM64

echo Building RetroBar (%PROFILE%). The first build downloads some files and can take a few minutes...
dotnet publish RetroBar\RetroBar.csproj -f net10.0-windows -p:PublishProfile=%PROFILE% -p:PublishDir=..\Built\ > build-log.txt 2>&1
if errorlevel 1 goto failed

echo.
echo Done. Exit any RetroBar that is already running, then start Built\RetroBar.exe
explorer "%~dp0Built"
pause
exit /b 0

:nosdk
echo The .NET 10 SDK is not installed. Get it from https://dotnet.microsoft.com/download/dotnet/10.0
echo Choose the SDK installer for Windows, then run this file again.
pause
exit /b 1

:failed
echo.
echo The build failed. These are the errors (full details are in build-log.txt):
echo.
findstr /c:": error " build-log.txt
pause
exit /b 1
