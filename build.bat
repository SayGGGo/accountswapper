@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1 || (echo Install .NET 8 SDK first. & exit /b 1)
dotnet publish AccountSwapper.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o publish\win
if errorlevel 1 exit /b 1
dotnet publish linux\AccountSwapper.Linux.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o publish\arch
if errorlevel 1 exit /b 1
copy /Y arch\install.sh publish\arch\install.sh >nul
copy /Y arch\README.md publish\arch\README.md >nul
echo Ready: publish\win and publish\arch
pause
