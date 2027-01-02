# Prova ripetibile di chiusura (task #4): il processo deve uscire entro 8 secondi,
# sia senza aprire un modello, sia con un modello 3D aperto e chiudendo da un'altra scheda.
# Uso: powershell -File tools\check-shutdown.ps1 [-Exe <percorso 3dhelper.exe>]
# Non tocca la libreria vera: lavora su una cartella temporanea con THREEDHELPER_DATA.
param(
    [string]$Exe = (Join-Path $PSScriptRoot "..\src\ThreeDHelper.App\bin\Debug\net11.0-windows\3dhelper.exe")
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

if (-not (Test-Path $Exe)) { throw "Eseguibile non trovato: $Exe (compila prima l'app)" }
$Exe = (Resolve-Path $Exe).Path

# Una scatola STL minima perché il viewer 3D carichi un modello vero.
function New-BoxStl([string]$Path) {
    # Coordinate piatte (8 vertici x 3) per evitare l'appiattimento degli array annidati di PowerShell.
    $pts = @(0.0,0.0,0.0, 10.0,0.0,0.0, 0.0,20.0,0.0, 10.0,20.0,0.0, 0.0,0.0,30.0, 10.0,0.0,30.0, 0.0,20.0,30.0, 10.0,20.0,30.0)
    $idx = @(0,2,1, 1,2,3, 4,5,6, 5,7,6, 0,1,4, 1,5,4, 2,6,3, 3,6,7, 0,4,2, 2,4,6, 1,3,5, 3,7,5)
    $fs = [System.IO.File]::Create($Path)
    $w = New-Object System.IO.BinaryWriter($fs)
    $w.Write((New-Object byte[] 80)); $w.Write([uint32]12)
    for ($t = 0; $t -lt 12; $t++) {
        $ia = $idx[$t*3]*3; $ib = $idx[$t*3+1]*3; $ic = $idx[$t*3+2]*3
        $ax=$pts[$ia]; $ay=$pts[$ia+1]; $az=$pts[$ia+2]
        $bx=$pts[$ib]; $by=$pts[$ib+1]; $bz=$pts[$ib+2]
        $cx=$pts[$ic]; $cy=$pts[$ic+1]; $cz=$pts[$ic+2]
        $ux=$bx-$ax; $uy=$by-$ay; $uz=$bz-$az
        $vx=$cx-$ax; $vy=$cy-$ay; $vz=$cz-$az
        $nx=$uy*$vz-$uz*$vy; $ny=$uz*$vx-$ux*$vz; $nz=$ux*$vy-$uy*$vx
        $len=[Math]::Sqrt($nx*$nx+$ny*$ny+$nz*$nz); if($len -eq 0){$len=1}
        $w.Write([float]($nx/$len)); $w.Write([float]($ny/$len)); $w.Write([float]($nz/$len))
        $w.Write([float]$ax); $w.Write([float]$ay); $w.Write([float]$az)
        $w.Write([float]$bx); $w.Write([float]$by); $w.Write([float]$bz)
        $w.Write([float]$cx); $w.Write([float]$cy); $w.Write([float]$cz)
        $w.Write([uint16]0)
    }
    $w.Close()
}

# Cerca per processo e non per nome: potrebbe essere aperta anche la 3dhelper installata, che non va toccata.
function Find-Window($proc, [int]$TimeoutSec = 25) {
    $deadline = (Get-Date).AddSeconds($TimeoutSec)
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)
    while ((Get-Date) -lt $deadline) {
        $win = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst([System.Windows.Automation.TreeScope]::Children, $cond)
        if ($win) { return $win }
        Start-Sleep -Milliseconds 300
    }
    throw "La finestra principale non è comparsa entro $TimeoutSec secondi."
}

function Find-ByName($root, [string]$name) {
    $cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::NameProperty, $name)
    return $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
}

function Select-First($element) {
    $item = $element.FindFirst([System.Windows.Automation.TreeScope]::Children, [System.Windows.Automation.Condition]::TrueCondition)
    if (-not $item) { throw "Nessun elemento selezionabile." }
    $pattern = $item.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)
    $pattern.Select()
}

function Close-And-Time($win, $proc) {
    $pattern = $win.GetCurrentPattern([System.Windows.Automation.WindowPattern]::Pattern)
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    $pattern.Close()
    if (-not $proc.WaitForExit(8000)) {
        $proc.Kill()
        throw "Il processo NON è uscito entro 8 secondi dalla chiusura."
    }
    $sw.Stop()
    return [Math]::Round($sw.Elapsed.TotalSeconds, 2)
}

$work = Join-Path ([System.IO.Path]::GetTempPath()) ("3dhelper-shutdown-" + [Guid]::NewGuid().ToString("N"))
$lib = Join-Path $work "library"; $data = Join-Path $work "data"
New-Item -ItemType Directory -Force -Path (Join-Path $lib "casa\gancio") | Out-Null
New-Item -ItemType Directory -Force -Path $data | Out-Null
New-BoxStl (Join-Path $lib "casa\gancio\a.stl")
Set-Content -Path (Join-Path $data "settings.json") -Value (@{ libraryRoots = @($lib); watchedFolders = @() } | ConvertTo-Json) -Encoding UTF8
$env:THREEDHELPER_DATA = $data

try {
    # Scenario A: chiusura senza aprire un modello.
    $p = Start-Process $Exe -PassThru
    $win = Find-Window $p
    Start-Sleep -Seconds 2
    $secs = Close-And-Time $win $p
    Write-Host "PASS A: uscita senza modello in $secs s"

    # Scenario B: modello 3D aperto, poi chiusura dalla scheda Impostazioni.
    $p = Start-Process $Exe -PassThru
    $win = Find-Window $p
    $list = Find-ByName $win "Progetti"
    if (-not $list) { throw "Elenco Progetti non trovato." }
    Select-First $list
    Start-Sleep -Seconds 4   # attende il caricamento del modello nel viewer 3D
    $tab = Find-ByName $win "Impostazioni"
    if (-not $tab) { throw "Scheda Impostazioni non trovata." }
    ($tab.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern)).Select()
    Start-Sleep -Seconds 1
    $secs = Close-And-Time $win $p
    Write-Host "PASS B: uscita con modello aperto, da altra scheda, in $secs s"
    Write-Host "CHIUSURA OK"
}
finally {
    Remove-Item Env:THREEDHELPER_DATA -ErrorAction SilentlyContinue
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}