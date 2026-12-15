@echo off
setlocal
cd /d "%~dp0"
echo Building Dynamic Island for Windows...
dotnet publish -c Release -o publish
if errorlevel 1 (
    echo.
    echo Build failed.
    exit /b 1
)
echo.
echo Done: %~dp0publish\DynamicIsland.exe
