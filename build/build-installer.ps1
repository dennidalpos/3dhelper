# Pubblica l'app con il runtime .NET incluso e crea il setup con Inno Setup 7.
# Nome dell'installer con versione + numero build incrementale; a ogni run tiene
# solo l'installer appena generato e cancella i vecchi in artifacts\installer.
# Uso: powershell -File build\build-installer.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$publish = Join-Path $root 'artifacts\publish'
$outDir = Join-Path $root 'artifacts\installer'
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe", "$env:ProgramFiles\Inno Setup 7\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 7 non trovato.' }

# Numero build incrementale: contatore locale accanto allo script (non tracciato da git).
$counterFile = Join-Path $PSScriptRoot 'build-number.txt'
$build = if (Test-Path $counterFile) { [int](Get-Content $counterFile -Raw).Trim() } else { 0 }
$build++
Set-Content -Path $counterFile -Value $build -Encoding ascii

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish (Join-Path $root 'src\ThreeDHelper.App') -c Release -r win-x64 --self-contained -p:DebugType=none -p:SatelliteResourceLanguages=it -o $publish -v q
if ($LASTEXITCODE) { throw 'Pubblicazione non riuscita.' }

$suffix = "-build.$build"
& $iscc /Qp "/DAppVersion=$version" "/DBuildSuffix=$suffix" (Join-Path $root 'installer\3dhelper.iss')
if ($LASTEXITCODE) { throw 'Creazione del setup non riuscita.' }

$setup = Join-Path $outDir "3dhelper-$version$suffix-setup.exe"
if (-not (Test-Path $setup)) { throw "Setup non generato: $setup" }
# Tiene solo l'installer appena generato: cancella i vecchi (output locali, le release restano su GitHub).
Get-ChildItem $outDir -Filter '*.exe' | Where-Object { $_.FullName -ne $setup } | ForEach-Object {
    Write-Host "Rimuovo vecchio installer: $($_.Name)"
    Remove-Item $_.FullName -Force
}
Get-Item $setup