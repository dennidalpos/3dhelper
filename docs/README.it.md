# 3dhelper

[English](../README.md)

![Libreria di 3dhelper con un progetto dimostrativo](images/library.png)

App per Windows che organizza le cartelle dei progetti per stampa 3D: indicizza, mostra anteprime e foto, riordina in sicurezza e propone la categoria di ogni nuovo download.

## Cosa fa

- **Libreria:** albero con le tue categorie e quelle di Thingiverse, miniature di grandezza regolabile, ricerca per nome, autore, codice Thingiverse, note o file. Si ordina per nome, autore, categoria o data dei file. Ogni card mostra anteprima, titolo, autore, numero di modelli, categoria e codice Thingiverse; il nome della cartella è nel suggerimento. Un progetto composto da più file ne mostra il numero nell'angolo dell'anteprima e i tipi nel suggerimento: contano i modelli e i sorgenti, come CAD e G-code, non i testi e le foto. Scegliere un progetto nell'albero lo apre e mostra il resto della sua categoria. Aprirne uno dall'elenco lo evidenzia nell'albero, con le categorie che lo contengono, e lascia l'elenco com'è. La lettura non modifica i progetti.
- **Tastiera:** Ctrl+F cerca, Ctrl+S salva la scheda e F5 rilegge la libreria.
- **Cartelle:** la libreria tiene una o più cartelle indipendenti, mostrate insieme. Il pulsante **Cartelle** nella barra le aggiunge, toglie, apre o riordina, e la prima è la principale; un filtro mostra una cartella alla volta e con più cartelle ogni card dice da quale viene. Aggiungere una cartella la legge senza toccarla, poi propone di normalizzarla. Togliere una cartella non elimina mai i file. Le categorie si uniscono tra cartelle; rinominarne una la rinomina in ogni cartella che la contiene. Ogni cartella ha lettura, sorveglianza e riordino propri, e una cartella scollegata non blocca le altre: i suoi progetti restano visibili in secondo piano, in sola lettura, finché non torna; allora l'app la rilegge da sola. Se nel frattempo hai rinominato una categoria, propone di rinominarla anche lì.
- **Doppioni:** lo stesso progetto presente in due cartelle ha un badge. Il confronto usa l'indirizzo di origine o, se manca, il contenuto dei modelli. Senza indirizzo, una copia incompleta non ha il badge: l'elenco compatto e il pannello dicono quanti modelli sono uguali. **Unifica…** elenca tutte le copie, chiede quale tenere, le aggiunge solo i file mancanti e sposta le altre nel Cestino. **Annulla unificazione…** le riporta al loro posto.
- **Scheda:** categoria e cartella di origine sono mostrate sopra i pulsanti. Contiene solo titolo, categoria, autore, codice, licenza e note. Se lasci un progetto con modifiche non salvate, l'app chiede se salvarle. **Preferito** si salva appena lo premi.
- **Eliminazione:** **Elimina…** sposta un progetto nel Cestino, oppure lo elimina definitivamente dopo una seconda conferma esplicita, in cui Invio annulla. Sulle chiavette e sulle cartelle di rete, dove di solito il Cestino non c'è, propone solo l'eliminazione definitiva, e dopo un'importazione gli originali restano al loro posto. Il cestino sotto il visore, il tasto Canc e **Foto e file → Elimina file…** fanno lo stesso per un solo file; il progetto resta con gli altri. I file sciolti e le cartelle **Varie** eliminano solo i propri file, mai i progetti accanto.
- **Viewer 3D:** il tasto destro ruota, quello centrale o Maiusc+destro sposta, la rotella ingrandisce e un clic sul cubo cambia vista. Funzionano anche frecce, +, − e Home.
- **Slicer:** l'app trova gli slicer installati e la prima volta che apri un modello chiede quale usare. Se non ce ne sono, scegli un programma o apri la pagina ufficiale di uno dei più diffusi.
- **Varianti e foto:** modelli e foto del progetto stanno nella stessa striscia. Un clic apre il modello nel viewer 3D o la foto in grande. Anche i file di testo si aprono nell'app.
- **Anteprime:** quattro viste per ogni STL, 3MF e OBJ, create in background.
- **Nuovi download:** scegli le cartelle da analizzare. Quando lì o nella libreria arriva uno ZIP, un modello o una cartella di progetto, l'app propone la categoria. Importa solo dopo la tua conferma. Se il progetto c'è già, aggiunge solo i file mancanti. La cartella principale della libreria è la destinazione predefinita; con più cartelle, il dialogo di importazione la fa scegliere per ogni elemento.
- **Thingiverse:** il sito si sfoglia in un browser dentro l'app. I download passano subito alla conferma della categoria. Il browser può ricordare la password e l'accesso resta finché non scegli **Disconnetti**. Il badge dice lo stato a parole accanto a un puntino colorato.
- **Riordino:** mostra dove andrà ogni file, applica solo ciò che confermi e si può annullare. **Interrompi** ferma un riordino o un'importazione lunga dopo il progetto in corso: ciò che è fatto resta e si può annullare. Lavora su una cartella alla volta e non sposta mai file tra cartelle. Può anche proporre la categoria Thingiverse dei progetti esistenti.
- **Nomi dei file:** **Riordina** e le nuove importazioni usano lo `snake_case` per file, progetti e categorie. Il titolo leggibile resta nella scheda. Gli OBJ con materiali, e gli script SCAD quando un progetto ne ha più di uno, conservano il nome perché possono richiamarsi tra loro.
- **Categorie:** quelle personali si creano, si rinominano e, se vuote, si tolgono dall'app.
- **Importazione manuale:** ZIP, modelli e cartelle, anche per trascinamento.
- **Annullare un'importazione:** **Annulla importazione…** nel pannello del progetto manda nel Cestino i file importati e riporta l'originale. I file modificati o aggiunti dopo restano.
- **Modifica STL:** rotazione, scala, pollici/mm, appoggio sul piano e centratura, sempre in una nuova copia `nome_modificato.stl`. I numeri accettano la virgola o il punto.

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
| `src/ThreeDHelper.App` | Interfaccia WPF (MVVM). Il ViewModel della libreria è diviso per argomento in `ViewModels/Library`, controlli e stili condivisi sono in `Controls`, il viewer Direct3D 11 in `Rendering` e `Views/ModelViewer` |
| `tests/ThreeDHelper.Tests` | Test xUnit, inclusi i ViewModel per la logica dell'interfaccia, in una cartella per area; gli aiuti comuni sono in `Support` |
| `tools` | Prove dell'interfaccia (`ui-checks`), di chiusura e di memoria, script dell'icona |

I test xUnit coprono la logica dell'interfaccia a livello di ViewModel: messaggi di stato, modifiche non salvate, preferiti, filtri, proposte dei nuovi download, gestione delle categorie, più cartelle (adozione, riordino per cartella, ordine, destinazione degli import, rimozione, scollegamento, doppioni), unificazione e importazione con i loro annullamenti, ed eliminazione di progetti e file. I test delle viste coprono il tasto Canc, le scorciatoie (Ctrl+F, Ctrl+S, F5), i file trascinati sulla finestra, il numero di file sulle schede più piccole, i campi numerici, la finestra più piccola, i divisori da tastiera e i nomi accessibili. GitHub Actions compila con gli analizzatori .NET e di threading, controlla il formato e gli script PowerShell ed esegue tutti i test a ogni push su `main` e a ogni pull request. `tools/check-shutdown.ps1` e `tools/check-memory.ps1` sono prove ripetibili di chiusura e memoria via UI Automation (la chiusura anche da una scheda diversa da Libreria dopo aver aperto un modello). `dotnet run --project tools/ui-checks` compila l'app, crea una libreria dimostrativa e pilota l'interfaccia vera in circa un minuto: unificazione, eliminazione, riordino e importazione con i loro annullamenti, **Interrompi**, cartella scollegata, cartella di rete non raggiungibile e nomi accessibili. Serve una sessione di Windows sbloccata; i file dimostrativi finiscono nel Cestino vero e le schermate restano in `artifacts/ui-checks`. Vede solo il tema attuale di Windows; i test xUnit controllano il numero di file in entrambi. Con `-- --only file` esegue un solo gruppo (`file`, `importazione`, `interrompi`, `viste` o `avvio`), con `-- --exe <percorso>` prova un'app già compilata. Stampa la durata di ogni prova; con il computer o il disco occupati i tempi si allungano. Vanno ancora provati a mano il rendering delle miniature, il viewer 3D, le foto e il browser di Thingiverse.

Indice, anteprime, profilo del browser e registro dei riordini stanno in `%LOCALAPPDATA%\3dhelper`; `THREEDHELPER_DATA` indica un'altra cartella, con un profilo del browser e un accesso a Thingiverse separati. I dati inseriti dall'utente stanno solo nei file `project.json`.

**Prove su una libreria reale.** Riordinano tutti i file e poi annullano, quindi vanno eseguite su una cartella di cui hai una copia:

```powershell
$env:THREEDHELPER_REAL_LIBRARY = 'D:\cartella-di-prova'
dotnet test 3dhelper.slnx --filter Category=Real
```

## Installer

Con Inno Setup 7 installato:

```powershell
./build/build-installer.ps1
```

Il setup è in `artifacts\installer`, con il nome che include versione e numero build incrementale (`3dhelper-0.8.3-build.N-setup.exe`); a ogni run resta solo l'ultimo e i vecchi vengono rimossi. La versione si imposta in `Directory.Build.props`. Non è firmato: SmartScreen può mostrare un avviso.

Si installa per il solo utente, senza diritti di amministratore. Per aggiornare, chiudi l'app e avvia il nuovo setup: impostazioni, anteprime e registro dei riordini restano, anche dopo la disinstallazione. Dopo la 0.8.3 le impostazioni delle vecchie versioni a cartella singola non si convertono più: aggiungi di nuovo la cartella da **Cartelle**, i file restano come sono.

Dalla 0.2: vanno aggiunte di nuovo anche le cartelle da analizzare, gli ZIP non si estraggono più da soli e le categorie di prima restano come personali, finché non scegli **Riordina → Proponi categorie Thingiverse**. Il vecchio token di Thingiverse non serve più: puoi eliminare `3dhelper/thingiverse` da Gestione credenziali di Windows.

## Licenza

3dhelper è distribuito con [licenza MIT](../LICENSE); i componenti di terze parti sono in [CREDITS.md](../CREDITS.md). I modelli 3D restano soggetti alle licenze dei loro autori.

## Limiti noti

- La scheda Thingiverse richiede [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/), già presente in Windows 11. Se il sito chiede di confermare che sei una persona, la verifica la completi tu: l'app non la aggira.
- STEP, F3D, SCAD e G-code sono elencati senza anteprima.
- L'app non può leggere le password salvate in Chrome, Edge o altri browser: l'accesso a Thingiverse si fa una volta nel browser dell'app.
- I tag salvati con le versioni precedenti restano e si trovano con la ricerca, ma non si modificano dall'app.
- Dagli archivi si importano solo gli ZIP, non RAR o 7z.
- Gli ZIP contenuti in un altro ZIP si aprono a un solo livello; lo ZIP interno resta tra i file del progetto, in `source`.
- **Annulla importazione…** resta disponibile per 30 giorni, finché l'originale è nel Cestino (se ci è andato) e il progetto non è stato spostato. Non funziona sui dischi senza Cestino. Una cartella già nella libreria viene solo spostata: quell'importazione si annulla da **Riordina**. Un file scaricato dalla scheda Thingiverse non ha un originale da riportare: il progetto va nel Cestino.
- Se un altro programma tiene occupato il disco, la prima lettura della libreria dopo l'avvio può durare qualche secondo in più.
- L'annullamento di un riordino ritrova solo i file ancora nella libreria: quelli eliminati dopo vengono segnalati.
- La categoria proposta dipende dalle parole di nome e file, quindi può sbagliare: si corregge in Scheda, poi con Riordina.
- I doppioni senza indirizzo di origine si riconoscono solo dopo la creazione delle anteprime. Una copia incompleta è segnalata solo se tutti i suoi modelli, almeno due, sono anche nell'altra.
- **Annulla unificazione…** resta disponibile per 30 giorni, finché le copie sono nel Cestino e il progetto non è stato spostato. Le copie su chiavette e cartelle di rete, che di solito non hanno il Cestino, si possono tenere ma **Unifica…** non le toglie.
- Su quegli stessi dischi **Elimina…** può solo eliminare definitivamente, con la seconda conferma, e gli originali di un'importazione restano al loro posto.
