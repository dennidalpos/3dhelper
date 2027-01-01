# 3dhelper

App per Windows che organizza la cartella dei progetti per stampa 3D: indicizza, mostra anteprime, riordina in sicurezza e importa da ZIP o da Thingiverse.

## Cosa fa

- **Libreria:** albero delle categorie, miniature, ricerca per nome, tag, autore, note o file. La lettura non modifica nulla.
- **Anteprime:** quattro viste per ogni STL, 3MF e OBJ, create in background, e viewer 3D interattivo.
- **Riordino:** mostra dove andrà ogni file, applica solo ciò che confermi e si può annullare.
- **Importazione:** ZIP, modelli e cartelle, anche per trascinamento. Gli originali restano, salvo richiesta di spostare gli ZIP nel Cestino. Se lo attivi in Impostazioni, l'app propone l'import degli ZIP che arrivano in Download.
- **Modifica STL:** rotazione, scala, pollici/mm, appoggio sul piano e centratura, sempre in una nuova copia `nome modificato.stl`.
- **Thingiverse:** ricerca nel browser e import dello ZIP scaricato. La ricerca diretta con token personale, salvato in Gestione credenziali di Windows, è per ora bloccata dal sito (vedi [Limiti noti](#limiti-noti)).

Struttura di un progetto riordinato:

```
Categoria\Nome progetto\
  files\   modelli        images\  foto
  docs\    testi          source\  CAD e G-code
  .3dhelper\project.json  categoria, tag, origine, autore, licenza, note
```

## Sviluppo

Serve l'SDK .NET 10 su Windows.

```powershell
dotnet build 3dhelper.slnx
dotnet test 3dhelper.slnx
dotnet run --project src/ThreeDHelper.App
```

| Percorso | Contenuto |
|---|---|
| `src/ThreeDHelper.Core` | Formati 3D, renderer, regole per nomi e categorie. Nessuna dipendenza esterna |
| `src/ThreeDHelper.Infrastructure` | Lettura della libreria, indice SQLite, import, riordino, Thingiverse |
| `src/ThreeDHelper.App` | Interfaccia WPF (MVVM) |
| `tests/ThreeDHelper.Tests` | Test xUnit |

I test xUnit non coprono l'interfaccia: messaggi di stato e chiusura dell'app vanno provati a mano, anche chiudendo da una scheda diversa da Libreria dopo aver aperto un modello.

Un nuovo sito di modelli è una nuova implementazione di `IModelSource`.

Indice, anteprime e registro dei riordini stanno in `%LOCALAPPDATA%\3dhelper`; `THREEDHELPER_DATA` indica un'altra cartella. I dati inseriti dall'utente stanno solo nei file `project.json`.

**Prove su una libreria reale.** Riordinano tutti i file e poi annullano, quindi vanno eseguite su una cartella di cui hai una copia:

```powershell
$env:THREEDHELPER_REAL_LIBRARY = 'D:\cartella-di-prova'
dotnet test 3dhelper.slnx --filter Category=Real
```

## Installer

Con Inno Setup 6 installato:

```powershell
./tools/build-installer.ps1
```

Il setup è in `artifacts\installer`; la versione si imposta in `Directory.Build.props`. Non è firmato: SmartScreen può mostrare un avviso.

Si installa per il solo utente, senza diritti di amministratore. Per aggiornare, chiudi l'app e avvia il nuovo setup: impostazioni, anteprime e registro dei riordini restano, anche dopo la disinstallazione.

## Limiti noti

- Ricerca e download da Thingiverse non funzionano ancora con il servizio reale: il controllo anti-bot del sito blocca le richieste dell'app prima di esaminare il token. Nel frattempo si usano la ricerca nel browser e l'import degli ZIP.
- STEP, F3D, SCAD e G-code sono elencati senza anteprima.
- Dagli archivi si importano solo gli ZIP, non RAR o 7z.
