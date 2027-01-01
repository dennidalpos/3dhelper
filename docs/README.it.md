# 3dhelper

[English](../README.md)

![Libreria di 3dhelper con un progetto dimostrativo](images/library.png)

App per Windows che organizza la cartella dei progetti per stampa 3D: indicizza, mostra anteprime, riordina in sicurezza e importa da ZIP o da Thingiverse.

## Cosa fa

- **Libreria:** albero delle categorie, miniature, ricerca per nome, tag, autore, note o file. La lettura non modifica i progetti.
- **Varianti:** ogni progetto mostra i suoi modelli in una striscia di miniature che scorre con la rotella; un clic apre quello scelto nel viewer. Le sottocartelle aggiunte a un progetto già ordinato sono varianti dello stesso progetto.
- **Anteprime:** quattro viste per ogni STL, 3MF e OBJ, create in background, e viewer 3D interattivo.
- **Riordino:** mostra dove andrà ogni file, applica solo ciò che confermi e si può annullare.
- **ZIP automatici:** uno ZIP con almeno un STL, 3MF o OBJ trovato nella cartella di lavoro viene estratto nella categoria adatta e poi spostato nel Cestino. Se il progetto c'è già, si aggiungono solo i file mancanti. In Impostazioni puoi disattivarlo o estenderlo ai nuovi ZIP che arrivano in Download. Gli ZIP senza modelli o danneggiati restano dove sono.
- **Importazione manuale:** ZIP, modelli e cartelle, anche per trascinamento. Gli originali restano, salvo richiesta di spostare gli ZIP nel Cestino.
- **Modifica STL:** rotazione, scala, pollici/mm, appoggio sul piano e centratura, sempre in una nuova copia `nome modificato.stl`.
- **Thingiverse:** ricerca nel browser e import dello ZIP scaricato. La ricerca diretta con token personale, salvato in Gestione credenziali di Windows, è per ora bloccata dal sito (vedi [Limiti noti](#limiti-noti)).

Categorie proposte: Bagno, Bambini, Casa, Contenitori, Cucina, Elettronica, Lampade, Monete, Natale, Placche elettriche, Stampante e utensili, Vasi e Altro. La scelta usa nome e tag, poi i nomi dei modelli; uno ZIP messo nella cartella di una categoria in uso resta in quella. Le regole sono in `CategorySuggester.cs`.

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

I test xUnit non coprono l'interfaccia: miniature, messaggi di stato e chiusura dell'app vanno provati a mano, anche chiudendo da una scheda diversa da Libreria dopo aver aperto un modello.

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

## Licenza

3dhelper è distribuito con [licenza MIT](../LICENSE); i componenti di terze parti sono in [CREDITS.md](../CREDITS.md). I modelli 3D restano soggetti alle licenze dei loro autori.

## Limiti noti

- Ricerca e download da Thingiverse non funzionano ancora con il servizio reale: il controllo anti-bot del sito blocca le richieste dell'app prima di esaminare il token. Nel frattempo si usano la ricerca nel browser e l'import degli ZIP.
- STEP, F3D, SCAD e G-code sono elencati senza anteprima.
- Dagli archivi si importano solo gli ZIP, non RAR o 7z.
- Uno ZIP contenuto in un altro ZIP non viene estratto: resta tra i file del progetto, in `source`.
- L'estrazione automatica non si annulla dalla scheda Riordina: elimina il progetto e, se serve, recupera lo ZIP dal Cestino.
- L'annullamento di un riordino ritrova solo i file ancora nella libreria: quelli eliminati dopo vengono segnalati.
- La categoria automatica dipende dalle parole di nome, tag e file, quindi può sbagliare: si corregge nella scheda Progetto, poi con Riordina.
