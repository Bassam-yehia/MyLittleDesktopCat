@echo off
setlocal
title My Little Desktop Cat - Build & Run

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] .NET SDK is not installed!
    echo Please install the free .NET 10 SDK (or .NET 8 SDK) from:
    echo   https://dotnet.microsoft.com/download
    echo Or run in PowerShell:
    echo   winget install Microsoft.DotNet.SDK.10
    pause
    exit /b 1
)

for /f "tokens=1 delims=." %%v in ('dotnet --version') do set DOTNET_MAJOR=%%v
set TFM=net%DOTNET_MAJOR%.0-windows
echo Detected .NET %DOTNET_MAJOR% SDK. Building My Little Desktop Cat (%TFM%)...

dotnet build MyLittleDesktopCat.csproj -c Release -p:TargetFramework=%TFM%
if errorlevel 1 (
    echo [ERROR] Build failed. See messages above.
    pause
    exit /b 1
)

echo Launching My Little Desktop Cat...
start "" "bin\Release\%TFM%\MyLittleDesktopCat.exe"
echo Cat is now on your desktop! Check your system tray near the clock for controls.
exit /b 0
