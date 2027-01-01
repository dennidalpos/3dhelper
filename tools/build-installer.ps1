# Pubblica l'app con il runtime .NET incluso e crea il setup con Inno Setup 6.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$publish = Join-Path $root 'artifacts\publish'
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 non trovato.' }

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish (Join-Path $root 'src\ThreeDHelper.App') -c Release -r win-x64 --self-contained -p:DebugType=none -p:SatelliteResourceLanguages=it -o $publish -v q
if ($LASTEXITCODE) { throw 'Pubblicazione non riuscita.' }
& $iscc /Qp "/DAppVersion=$version" (Join-Path $root 'installer\3dhelper.iss')
if ($LASTEXITCODE) { throw 'Creazione del setup non riuscita.' }
Get-Item (Join-Path $root "artifacts\installer\3dhelper-$version-setup.exe")
