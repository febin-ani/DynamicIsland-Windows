@echo off
echo ========================================================
echo Building Dynamic Island for Windows (Developed by Febin)
echo ========================================================

if not exist "bin" mkdir "bin"

set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe

if not exist "%CSC%" (
    echo Error: C# compiler not found at %CSC%
    exit /b 1
)

echo Compiling src\Program.cs...
"%CSC%" /target:winexe /optimize+ /out:bin\DynamicIsland.exe src\Program.cs

if %ERRORLEVEL% EQU 0 (
    echo.
    echo ========================================================
    echo Build Succeeded!
    echo Executable: bin\DynamicIsland.exe
    echo ========================================================
) else (
    echo.
    echo Build Failed with error code %ERRORLEVEL%
    exit /b %ERRORLEVEL%
)
