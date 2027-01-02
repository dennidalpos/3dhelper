# Prova di memoria (task #3): misura la memoria privata dell'app su cicli ripetuti
# (riscansioni, cambi scheda con WebView2, apertura di progetti con foto) su una COPIA
# della libreria vera, con THREEDHELPER_DATA su una cartella temporanea.
# Uso: powershell -File tools\check-memory.ps1 [-Library D:\stampante_3d\STL] [-Cycles 6]
# Non modifica la libreria vera: la copia e i dati stanno in una cartella temporanea.
param(
    [string]$Exe = (Join-Path $PSScriptRoot "..\src\ThreeDHelper.App\bin\Debug\net11.0-windows\3dhelper.exe"),
    [string]$Library = "D:\stampante_3d\STL",
    [int]$Cycles = 6
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes
if (-not (Test-Path $Exe)) { throw "Eseguibile non trovato: $Exe" }
if (-not (Test-Path $Library)) { throw "Libreria non trovata: $Library" }
$Exe = (Resolve-Path $Exe).Path

# Cerca per processo e non per nome: potrebbe essere aperta anche la 3dhelper installata, che non va toccata.
function Find-Window($proc, [int]$TimeoutSec = 40) {
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    while ((Get-Date) -lt $deadline) {
        $win = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
        if ($win) { return $win }
        Start-Sleep -Milliseconds 400
    }
    throw "Finestra principale non comparsa."
}
function Find-ByName($root, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}
function Invoke-ByName($root, [string]$name) {
    $el = Find-ByName $root $name
    if ($el) { ($el.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)).Invoke(); return $true }
    return $false
}
function Select-Tab($root, [string]$name) {
    $el = Find-ByName $root $name
    if ($el) { ($el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select() }
}
function Select-Project($root, [int]$index) {
    $list = Find-ByName $root "Progetti"
    if (-not $list) { return }
    $items = $list.FindAll([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    if ($items.Count -gt $index) { ($items[$index].GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select() }
}
function Measure-Memory([int]$ProcId) {
    $p = Get-Process -Id $ProcId -ErrorAction SilentlyContinue
    if (-not $p) { return @{ Main = 0; Web = 0 } }
    $p.Refresh(); $main = [Math]::Round($p.PrivateMemorySize64 / 1MB, 0)
    # Figli WebView2 (msedgewebview2) del processo dell'app.
    $kids = Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" | Where-Object { $_.ParentProcessId -eq $ProcId }
    $web = 0; foreach ($k in $kids) { $wp = Get-Process -Id $k.ProcessId -ErrorAction SilentlyContinue; if ($wp) { $web += [Math]::Round($wp.PrivateMemorySize64 / 1MB, 0) } }
    return @{ Main = $main; Web = $web }
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("3dhelper-memory-" + [Guid]::NewGuid().ToString("N"))
$lib = Join-Path $work "library"; $data = Join-Path $work "data"
New-Item -ItemType Directory -Force -Path $data | Out-Null
Write-Host "Copia della libreria in corso (può richiedere un po')..."
robocopy $Library $lib /E /NFL /NDL /NJH /NJS /NP | Out-Null
Set-Content -Path (Join-Path $data "settings.json") -Value (@{ libraryRoots = @($lib); watchedFolders = @() } | ConvertTo-Json) -Encoding UTF8
$env:THREEDHELPER_DATA = $data

try {
    $p = Start-Process $Exe -PassThru
    $win = Find-Window $p
    Start-Sleep -Seconds 8   # lascia finire le anteprime iniziali
    $base = Measure-Memory $p.Id
    Write-Host ("Baseline idle: app {0} MB, WebView2 {1} MB" -f $base.Main, $base.Web)
    $rows = @()
    for ($c = 1; $c -le $Cycles; $c++) {
        # Riscansione.
        if (-not (Invoke-ByName $win "Rileggi la libreria")) { throw "Pulsante Rileggi la libreria non trovato." }
        Start-Sleep -Seconds 3
        # Giro delle schede, inclusa Thingiverse con WebView2.
        foreach ($t in @("Thingiverse","Riordina","Impostazioni","Libreria")) { Select-Tab $win $t; Start-Sleep -Milliseconds 700 }
        Start-Sleep -Seconds 2
        # Apre sempre lo stesso progetto, così la differenza tra cicli non dipende dal contenuto.
        Select-Project $win 0
        Start-Sleep -Seconds 3
        Select-Tab $win "Libreria"
        Start-Sleep -Milliseconds 500
        $m = Measure-Memory $p.Id
        $rows += [pscustomobject]@{ Ciclo = $c; AppMB = $m.Main; WebView2MB = $m.Web }
        Write-Host ("Ciclo {0}: app {1} MB, WebView2 {2} MB" -f $c, $m.Main, $m.Web)
    }
    $rows | Format-Table -AutoSize | Out-String | Write-Host
    $first = $rows[0].AppMB; $last = $rows[-1].AppMB
    $growth = if ($first -gt 0) { [Math]::Round(100.0 * ($last - $first) / $first, 1) } else { 0 }
    Write-Host ("Crescita memoria app dal primo all'ultimo ciclo: {0}%" -f $growth)
    if ($growth -le 25) { Write-Host "MEMORIA STABILE (si assesta entro il 25%)" } else { Write-Host "ATTENZIONE: crescita oltre il 25%, possibile perdita" }
    $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern).Close()
    $p.WaitForExit(8000) | Out-Null
}
finally {
    Remove-Item Env:THREEDHELPER_DATA -ErrorAction SilentlyContinue
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}