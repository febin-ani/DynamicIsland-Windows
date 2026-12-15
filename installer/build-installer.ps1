# Builds dist\DynamicIsland-Setup-<version>.exe
# Needs: .NET 8 SDK and Inno Setup 6.5+ (winget install JRSoftware.InnoSetup)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# Version comes from the project file so the app and its installer always agree.
$version = ([xml](Get-Content "$root\DynamicIsland.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in DynamicIsland.csproj' }

Write-Host "Publishing Dynamic Island $version..."
dotnet publish -c Release -o publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup not found. Install it with: winget install JRSoftware.InnoSetup' }

Write-Host "Compiling installer..."
& $iscc /Q "/DAppVersion=$version" "$PSScriptRoot\DynamicIsland.iss"
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compile failed' }

$out = Join-Path $root "dist\DynamicIsland-Setup-$version.exe"
Write-Host "Done: $out ($([math]::Round((Get-Item $out).Length / 1MB, 1)) MB)"
