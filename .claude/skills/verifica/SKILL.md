---
name: verifica
description: Un solo giro di controlli su 3dhelper (formato, analizzatori, script, test e, se serve, prove dell'interfaccia). Da usare prima di un commit, di un push o di una release, o quando si chiede di verificare il codice.
---

# Verifica di 3dhelper

Esegui **un solo giro**, dalla radice del repository e nell'ordine indicato. Niente ripetizioni a catena né prove di stress non richieste.

1. **Formato e compilazione.** Gli analizzatori girano nella compilazione e ogni avviso è un errore.

   ```powershell
   dotnet build 3dhelper.slnx
   dotnet format whitespace 3dhelper.slnx --no-restore --verify-no-changes
   ```

   Se il formato non va, lancia lo stesso comando senza `--verify-no-changes`.

2. **Script PowerShell**, solo se sono cambiati.

   ```powershell
   Get-ChildItem build, tools -Filter *.ps1 | ForEach-Object { Invoke-ScriptAnalyzer $_.FullName -Settings .\PSScriptAnalyzerSettings.psd1 }
   ```

3. **Test.**

   ```powershell
   dotnet test 3dhelper.slnx --no-build
   ```

4. **Interfaccia**, solo se sono cambiati operazioni sulla libreria, importazioni o viste. Servono Windows sbloccato e circa un minuto; apre finestre e manda file dimostrativi nel Cestino.

   ```powershell
   dotnet run --no-build --project tools/ui-checks
   ```

   `tools/check-shutdown.ps1` serve solo se è cambiata la chiusura dell'app.

## Se qualcosa non passa

- Guarda prima i dati lasciati in `artifacts/ui-checks`, poi ripeti **una volta** solo il gruppo interessato (`-- --only <gruppo>`).
- Se è un difetto dell'app, correggilo prima di pubblicare. Se viene dal programma che la pilota, annotalo e vai avanti.
- Un avviso si corregge. Si spegne solo se non vale per questo progetto, in `.editorconfig` e con il motivo accanto.

## Da non fare

- Non chiudere un'app 3dhelper che non hai avviato tu: trova la finestra per id di processo.
- Non usare una libreria reale senza una copia.
- Commit, push e release solo se richiesti.

Alla fine riporta che cosa è passato, che cosa no e che cosa non è stato controllato.
