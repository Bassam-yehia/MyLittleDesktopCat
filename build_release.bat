@echo off
setlocal
title My Little Desktop Cat - Build Standalone Release

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] .NET SDK is not installed. Run: winget install Microsoft.DotNet.SDK.10
    pause
    exit /b 1
)

for /f "tokens=1 delims=." %%v in ('dotnet --version') do set DOTNET_MAJOR=%%v
set TFM=net%DOTNET_MAJOR%.0-windows

echo Publishing self-contained single-file Windows x64 build (%TFM%)...
dotnet publish MyLittleDesktopCat.csproj -c Release -r win-x64 --self-contained true -p:TargetFramework=%TFM% -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish

if errorlevel 1 (
    echo [ERROR] Publish failed!
    pause
    exit /b 1
)

echo.
echo [SUCCESS] Standalone app built in the "publish" folder!
echo You can run "publish\MyLittleDesktopCat.exe" on any Windows 10/11 PC (keep the Assets folder beside it).
echo To create a single Setup.exe installer, open Installer\MyLittleDesktopCat.iss in Inno Setup and click Compile!
pause
