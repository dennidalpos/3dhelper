# 3dhelper

[English](../README.md)

![Libreria di 3dhelper con un progetto dimostrativo](images/library.png)

App per Windows che organizza la cartella dei progetti per stampa 3D: indicizza, mostra anteprime e foto, riordina in sicurezza e propone la categoria di ogni nuovo download.

## Cosa fa

- **Libreria:** albero con le tue categorie e quelle di Thingiverse, miniature di grandezza regolabile, ricerca per nome, autore, codice Thingiverse, note o file. La lettura non modifica i progetti.
- **Varianti e foto:** modelli e foto del progetto stanno nella stessa striscia. Un clic apre il modello nel viewer 3D o la foto in grande. Anche i file di testo si aprono nell'app.
- **Anteprime:** quattro viste per ogni STL, 3MF e OBJ, create in background.
- **Nuovi download:** scegli le cartelle da analizzare. Quando lì o nella libreria arriva uno ZIP, un modello o una cartella di progetto, l'app propone la categoria. Importa solo dopo la tua conferma. Se il progetto c'è già, aggiunge solo i file mancanti.
- **Thingiverse:** il sito si sfoglia in un browser dentro l'app. I download passano subito alla conferma della categoria. Un badge indica se hai effettuato l'accesso.
- **Riordino:** mostra dove andrà ogni file, applica solo ciò che confermi e si può annullare. Può anche proporre la categoria Thingiverse dei progetti esistenti.
- **Categorie:** quelle personali si creano, si rinominano e, se vuote, si tolgono dall'app.
- **Importazione manuale:** ZIP, modelli e cartelle, anche per trascinamento.
- **Modifica STL:** rotazione, scala, pollici/mm, appoggio sul piano e centratura, sempre in una nuova copia `nome_modificato.stl`.

### Non ancora pubblicato

Queste novità sono in `main` e usciranno con la 0.4.0. L'immagine in alto mostra il nuovo viewer, ma non ancora le nuove card:

- Se cambi progetto, chiudi l'app o avvii un riordino con modifiche non salvate, l'app chiede se salvarle.
- **Preferito** si salva appena lo premi. Per gli altri dati del progetto serve ancora **Salva dati**.
- Nelle finestre piccole il modulo del progetto resta visibile sotto il viewer 3D. Il divisore tra i due si trascina per ripartire lo spazio.
- Il viewer 3D è nuovo: i modelli grandi si aprono prima e usano molta meno memoria. Il tasto destro ruota, quello centrale o Maiusc+destro sposta, la rotella ingrandisce e un clic sul cubo cambia vista. Funzionano anche frecce, +, − e Home.
- **Card:** ogni progetto mostra anteprima, nome del file, autore, numero di modelli e codice Thingiverse. La **Scheda** contiene solo titolo, categoria, autore, codice, licenza e note. I tag già salvati restano e si trovano con la ricerca, ma non si modificano più dall'app.
- **Nomi dei file:** **Riordina** e le nuove importazioni usano lo `snake_case` per file, progetti e categorie. Il titolo leggibile resta nella scheda. Gli OBJ con materiali, e gli script SCAD quando un progetto ne ha più di uno, conservano il nome perché possono richiamarsi tra loro.
- **Slicer:** l'app trova gli slicer installati e la prima volta che apri un modello chiede quale usare. Se non ce ne sono, scegli un programma o apri la pagina ufficiale di uno dei più diffusi.
- **Accesso a Thingiverse:** il browser dell'app può ricordare la password e l'accesso resta finché non scegli **Disconnetti**. L'app non può leggere le password salvate in Chrome, Edge o altri browser: si accede una volta. Il badge è un puntino: verde connesso, giallo non connesso, rosso verifica da completare, grigio non ancora noto.
- Ricerca senza risultati, libreria vuota e azioni non disponibili sono più chiare.

Le categorie di Thingiverse, in italiano e su due livelli, sono in `CategoryCatalog.cs`; le regole che le scelgono sono in `CategorySuggester.cs`. La scelta usa il nome e gli eventuali tag già salvati, poi i nomi dei modelli. Nel catalogo i nomi sono leggibili, le cartelle in `snake_case`. Le categorie personali restano.

Struttura di un progetto riordinato:

```
categoria\nome_progetto\
  files\   modelli        images\  foto
  docs\    testi          source\  CAD e G-code
  .3dhelper\project.json  titolo, categoria, origine, autore, licenza, note
```

## Sviluppo

Serve l'SDK .NET 11 su Windows.

```powershell
dotnet build 3dhelper.slnx
dotnet test 3dhelper.slnx
dotnet run --project src/ThreeDHelper.App
```

| Percorso | Contenuto |
|---|---|
| `src/ThreeDHelper.Core` | Formati 3D, renderer, regole per nomi e categorie. Nessuna dipendenza esterna |
| `src/ThreeDHelper.Infrastructure` | Lettura della libreria, indice SQLite, import, riordino, Thingiverse |
| `src/ThreeDHelper.App` | Interfaccia WPF (MVVM). Controlli e stili condivisi sono in `Controls`, il viewer Direct3D 11 in `Rendering` e `Views/ModelViewer` |
| `tests/ThreeDHelper.Tests` | Test xUnit |

I test xUnit non coprono l'interfaccia: miniature, viewer 3D, messaggi di stato e chiusura dell'app vanno provati a mano, anche chiudendo da una scheda diversa da Libreria dopo aver aperto un modello. Lo stesso vale per conferma dei nuovi download, gestione delle categorie, foto, browser di Thingiverse, modifiche non salvate e finestre piccole.

Indice, anteprime, profilo del browser e registro dei riordini stanno in `%LOCALAPPDATA%\3dhelper`; `THREEDHELPER_DATA` indica un'altra cartella, con un profilo del browser e un accesso a Thingiverse separati. I dati inseriti dall'utente stanno solo nei file `project.json`.

**Prove su una libreria reale.** Riordinano tutti i file e poi annullano, quindi vanno eseguite su una cartella di cui hai una copia:

```powershell
$env:THREEDHELPER_REAL_LIBRARY = 'D:\cartella-di-prova'
dotnet test 3dhelper.slnx --filter Category=Real
```

## Installer

Con Inno Setup 7 installato:

```powershell
./tools/build-installer.ps1
```

Il setup è in `artifacts\installer`; la versione si imposta in `Directory.Build.props`. Non è firmato: SmartScreen può mostrare un avviso.

Si installa per il solo utente, senza diritti di amministratore. Per aggiornare, chiudi l'app e avvia il nuovo setup: impostazioni, anteprime e registro dei riordini restano, anche dopo la disinstallazione.

Dalla 0.2: gli ZIP non si estraggono più da soli e le categorie di prima restano come personali, finché non scegli **Riordina → Proponi categorie Thingiverse**. Il vecchio token di Thingiverse non serve più: puoi eliminare `3dhelper/thingiverse` da Gestione credenziali di Windows.

## Licenza

3dhelper è distribuito con [licenza MIT](../LICENSE); i componenti di terze parti sono in [CREDITS.md](../CREDITS.md). I modelli 3D restano soggetti alle licenze dei loro autori.

## Limiti noti

- La scheda Thingiverse richiede [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), già presente in Windows 11. Se il sito chiede di confermare che sei una persona, la verifica la completi tu: l'app non la aggira.
- STEP, F3D, SCAD e G-code sono elencati senza anteprima.
- Dagli archivi si importano solo gli ZIP, non RAR o 7z.
- Uno ZIP contenuto in un altro ZIP non viene estratto: resta tra i file del progetto, in `source`.
- Un'importazione non si annulla dalla scheda Riordina: elimina il progetto e, se serve, recupera lo ZIP dal Cestino.
- L'annullamento di un riordino ritrova solo i file ancora nella libreria: quelli eliminati dopo vengono segnalati.
- La categoria proposta dipende dalle parole di nome e file, quindi può sbagliare: si corregge in Scheda, poi con Riordina.
