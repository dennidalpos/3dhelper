using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;
using static ThreeDHelper.UiChecks.Driver;

namespace ThreeDHelper.UiChecks;

internal static class Groups
{
    public static readonly (string Name, Action<Driver, DemoLibrary> Run)[] All =
    [
        ("file", Files), ("importazione", Import), ("interrompi", Interrupt), ("viste", Views), ("avvio", Startup),
    ];

    /// <summary>Operazioni sui file della libreria e loro annullamento.</summary>
    private static void Files(Driver d, DemoLibrary demo)
    {
        d.Start("file", [demo.Main, demo.Second]);
        d.Check("unifica e annulla", () =>
        {
            string first = Path.Combine(demo.Main, @"casa\giardino\faceted_planter"), second = Path.Combine(demo.Second, @"casa\giardino\faceted_planter");
            var before = (Snapshot(first), Snapshot(second));
            d.Step("scelta del progetto", () => d.Select("Faceted planter"));
            d.Step("pulsante Unifica…", () => d.Click("Unifica…"));
            d.Step("dialogo Unifica", () => d.Click("Unifica", d.Dialog("Unificare il progetto")));
            d.Step("unificazione sul disco", () => Until(() => Directory.Exists(first) ^ Directory.Exists(second)));
            d.Step("rilettura dopo l'unificazione", () => d.Idle());
            d.Step("pulsante Annulla unificazione…", () => d.Click("Annulla unificazione…"));
            d.Step("dialogo Annulla unificazione", () => d.Click("Annulla unificazione", d.Dialog("Annulla unificazione")));
            d.Step("annullamento sul disco", () => Until(() => Directory.Exists(first) && Directory.Exists(second)));
            d.Step("rilettura dopo l'annullamento", () => d.Idle());
            Same(before.Item1, Snapshot(first));
            Same(before.Item2, Snapshot(second));
        });
        d.Check("elimina un file, Cestino e definitiva", () =>
        {
            var files = Path.Combine(demo.Main, @"casa\decorazioni\twisted_vase\files");
            d.Select("Twisted vase");
            d.Click("Elimina il file mostrato…");
            d.Click("Sposta nel Cestino", d.Dialog("Eliminare il file"));
            Until(() => Directory.GetFiles(files).Length == 2);
            d.Idle();
            d.Click("Elimina il file mostrato…");
            d.Click("Elimina definitivamente", d.Dialog("Eliminare il file"));
            d.Click("Elimina definitivamente", d.Dialog("Elimina definitivamente"));
            Until(() => Directory.GetFiles(files).Length == 1);
            d.Idle();
        });
        d.Check("ordine delle cartelle", () =>
        {
            d.Click("Cartelle");
            var dialog = d.Dialog();
            d.Click("Sposta giù", dialog);
            Until(() => Roots(demo)[0] == demo.Second);
            d.Shot("cartelle", dialog);
            d.Click("Chiudi", dialog);
            d.Idle();
        });
        d.Check("cartella che manca e ritorna", () =>
        {
            var away = demo.Second + "_via";
            d.Click("Rileggi la libreria");
            d.Idle();
            Move(demo.Second, away);
            d.Click("Rileggi la libreria");
            Until(() => d.Status.Contains("disponibil"));
            d.Shot("cartella-mancante");
            Move(away, demo.Second);
            Until(() => d.Status.Contains("di nuovo disponibile"), 20);
        });
        d.Check("riordino applicato e annullato", () =>
        {
            var before = Snapshot(demo.Main);
            var untidy = Path.Combine(demo.Main, "Da Sistemare");
            d.Tab("Riordina");
            d.Choose("Cartella da riordinare", Array.IndexOf(Roots(demo), demo.Main));
            d.Click("Calcola proposte");
            d.Idle();
            d.Shot("riordino");
            Reorganize(d);
            Until(() => !Directory.Exists(untidy), 20);
            d.Idle();
            d.Click("Annulla ultimo riordino…");
            Press(d.Buttons(d.Dialog())[0]);
            Until(() => Directory.Exists(untidy), 20);
            d.Idle();
            Same(before, Snapshot(demo.Main));
        });
        d.Stop();
    }

    private static void Import(Driver d, DemoLibrary demo)
    {
        d.Start("importazione", [demo.Main, demo.Second], demo.Downloads);
        d.Check("importazione dal banner, ZIP annidato, annulla", () =>
        {
            var zip = demo.AddDownload("Gancio prova", nested: true);
            Until(() => d.IsShown("Importa"), 30);
            d.Shot("banner");
            d.Click("Importa");
            Until(() => !File.Exists(zip), 15);
            d.Idle();
            d.Select("Gancio prova");
            var project = Directory.GetDirectories(demo.Main, "gancio_prova", SearchOption.AllDirectories).Single();
            Require(Directory.GetFiles(project, "*.stl", SearchOption.AllDirectories).Length == 2, "manca il modello dello ZIP annidato");
            d.Click("Annulla importazione…");
            d.Click("Annulla importazione", d.Dialog("Annulla importazione"));
            Until(() => File.Exists(zip) && !Directory.Exists(project));
            d.Idle();
        });
        d.Check("importazione dal dialogo", () =>
        {
            demo.AddDownload("Staffa uno");
            demo.AddDownload("Staffa due");
            d.Shot("dialogo-importazione", Review(d, 2));
            Press(d.Buttons(d.Dialog()).First(b => b.Current.Name.StartsWith("Importa", StringComparison.Ordinal)));
            Until(() => Directory.GetFiles(demo.Downloads, "Staffa*").Length == 0, 20);
            d.Idle();
        });
        d.Check("molti problemi in un solo elenco", () =>
        {
            for (var i = 0; i < 30; i++) demo.AddDownload($"Blocco {i:00}");
            var dialog = Review(d, 30);
            var locks = Directory.GetFiles(demo.Downloads, "Blocco*").Select(f => new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.None)).ToList();
            try
            {
                Press(d.Buttons(dialog).First(b => b.Current.Name.StartsWith("Importa", StringComparison.Ordinal)));
                dialog = d.Dialog("Elementi non importati", 40);
                d.Shot("problemi", dialog);
                Press(d.Buttons(dialog)[0]);
            }
            finally { locks.ForEach(l => l.Dispose()); }
            d.Idle();
        });
        d.Check("file occupato segnalato nella barra", () =>
        {
            d.Select("Lantern");
            using var busy = new FileStream(Path.Combine(demo.Main, @"regali\lantern\files\lantern.stl"), FileMode.Open, FileAccess.Read, FileShare.Read);
            d.Click("Elimina…");
            d.Click("Elimina definitivamente", d.Dialog("Eliminare il progetto"));
            d.Click("Elimina definitivamente", d.Dialog("Elimina definitivamente"));
            Until(() => d.IsShown("Problema"), 15);
            Require(File.Exists(busy.Name), "il file occupato non c'è più");
            d.Shot("avviso");
        });
        d.Stop();
    }

    private static void Interrupt(Driver d, DemoLibrary demo)
    {
        const int downloads = 25, projects = 300;
        // Gli originali restano al loro posto: non servono decine di ZIP nel Cestino.
        d.Start("importazione", [demo.Main], demo.Downloads, recycle: false);
        d.Check("interrompi un'importazione", () =>
        {
            for (var i = 0; i < downloads; i++) demo.AddDownload($"Serie {i:00}", large: true);
            Press(d.Buttons(Review(d, downloads)).First(b => b.Current.Name.StartsWith("Importa", StringComparison.Ordinal)));
            int Done() => Directory.GetDirectories(demo.Main, "serie_*", SearchOption.AllDirectories).Length;
            PressStop(d, () => Done() > 0, "Importazione interrotta.");
            var done = Done();
            d.Note($"{done} di {downloads} importati");
            Require(done is > 0 and < downloads, $"importati {done} di {downloads}");
            d.Shot("importazione-interrotta");
        });
        d.Stop();

        var root = demo.AddUntidy(projects);
        d.Start("riordino", [root]);
        d.Check("interrompi un riordino e annullalo", () =>
        {
            var before = Snapshot(root);
            d.Tab("Riordina");
            d.Click("Calcola proposte");
            d.Idle();
            Reorganize(d);
            int Left() => Directory.GetDirectories(Path.Combine(root, "Casa Mia"), "Pezzo Numero *").Length;
            PressStop(d, () => Left() < projects, "Riordino interrotto:");
            var left = Left();
            d.Note($"{projects - left} di {projects} riordinati");
            Require(left is > 0 and < projects, $"rimasti {left} di {projects}");
            d.Shot("riordino-interrotto");
            d.Click("Annulla ultimo riordino…");
            Press(d.Buttons(d.Dialog())[0]);
            Until(() => Left() == projects, 30);
            d.Idle();
            Same(before, Snapshot(root));
        });
        d.Stop();
    }

    /// <summary>Nomi letti dall'Assistente vocale, numero di file sulle anteprime e schermate. Il tema è quello di Windows.</summary>
    private static void Views(Driver d, DemoLibrary demo)
    {
        d.Start("viste", [demo.Main, demo.Second], cardSize: 110);
        d.Check("numero di file alla grandezza minima", () =>
        {
            var card = d.Card("Twisted vase");
            var badge = Raw(card).FirstOrDefault(e => e.Current.ControlType == ControlType.Text && e.Current.Name == "3") ?? throw new InvalidOperationException("numero di file non trovato");
            var (outer, inner) = (card.Current.BoundingRectangle, badge.Current.BoundingRectangle);
            Require(outer.Contains(inner) && inner.Height >= 10 && inner.Left - outer.Left < outer.Width / 4 && inner.Top - outer.Top < outer.Height / 4, $"numero fuori posto: {inner} in {outer}");
            Require(!Raw(d.Card("Faceted planter")).Any(e => e.Current.ControlType == ControlType.Text && e.Current.Name == "1"), "numero mostrato con un solo file");
            d.Shot("libreria-minima");
        });
        d.Check("nomi e ordine per l'Assistente vocale", () =>
        {
            // Il nome di una scheda comincia dal titolo: "Twisted vase, di Ada Demo, 3 file: …".
            var cards = d.Cards.Select(c => c.Current.Name.Split(", ")[0]).ToList();
            Require(cards.Count == 14, $"{cards.Count} progetti invece di 14");
            Require(cards.SequenceEqual(cards.Order(StringComparer.CurrentCultureIgnoreCase)), "progetti non in ordine: " + string.Join(", ", cards));
            string[] expected = ["Nuova categoria", "Rinomina categoria", "Togli categoria"];
            var buttons = d.All(ControlType.Button).Select(b => b.Current.Name).ToList();
            Require(buttons.Where(expected.Contains).SequenceEqual(expected), "pulsanti delle categorie mancanti o in un altro ordine");
            Require(buttons.Count(b => b.StartsWith("Thingiverse: ", StringComparison.Ordinal)) == 1, "stato di Thingiverse senza nome");
            var unnamed = new List<string>();
            d.Select("Twisted vase");
            foreach (var tab in new[] { "Libreria", "Riordina", "Impostazioni" })
            {
                d.Tab(tab);
                unnamed.AddRange(Unnamed(d).Select(u => $"{u} in {tab}"));
            }
            Require(unnamed.Count == 0, "controlli senza nome: " + string.Join(", ", unnamed.Distinct()));
        });
        d.Check("schermate principali", () =>
        {
            d.Select("Twisted vase");
            d.Shot("progetto");
            d.Toggle("Elenco");
            d.Shot("elenco");
            d.Toggle("Elenco");
            d.Click("Elimina…");
            var dialog = d.Dialog("Eliminare il progetto");
            d.Shot("elimina", dialog);
            d.Click("Annulla", dialog);
            d.Tab("Impostazioni");
            d.Shot("impostazioni");
        });
        d.Stop();
        d.Start("piccola", [demo.Main, demo.Second], width: 1000, height: 600);
        d.Check("finestra più piccola", () =>
        {
            d.Select("Twisted vase");
            d.Shot("piccola");
            Require(d.IsShown("Progetti") && d.IsShown("Elimina il file mostrato…"), "controlli fuori dalla finestra");
        });
        d.Stop();
    }

    private static void Startup(Driver d, DemoLibrary demo)
    {
        d.Start("primo", [], width: 1000, height: 700);
        d.Check("primo avvio", () => d.Shot("primo-avvio"));
        d.Stop();
        var empty = Directory.CreateDirectory(Path.Combine(demo.Root, "vuota")).FullName;
        d.Start("vuota", [empty], width: 1000, height: 700);
        d.Check("libreria vuota", () =>
        {
            // Find cerca nella vista per l'Assistente vocale: i testi devono arrivare anche lì.
            Until(() => d.IsShown("La libreria è vuota. Trascina qui uno ZIP, un modello o una cartella, oppure scegli i file."));
            Until(() => d.IsShown("Seleziona un progetto per vederlo in 3D."));
            d.Shot("libreria-vuota");
        });
        d.Stop();
        // 192.0.2.0/24 è riservato agli esempi: non risponde mai.
        d.Start("rete", [demo.Main, @"\\192.0.2.1\modelli"], width: 1200, height: 700);
        d.Check("rete non raggiungibile", () =>
        {
            var worst = d.WorstResponse(25);
            d.Note($"attesa massima della finestra: {worst} ms");
            d.Shot("rete");
            Require(worst <= 1000, $"interfaccia bloccata per {worst} ms");
            Require(d.Cards.Count == 7, "i progetti della cartella raggiungibile non ci sono tutti");
        });
        d.Stop();
    }

    private static AutomationElement Review(Driver d, int count)
    {
        Until(() => d.HasText($"{count} nuovi"), 40, $"{count} nuovi elementi proposti");
        d.Click("Rivedi…");
        return d.Dialog();
    }

    private static void Reorganize(Driver d)
    {
        d.Click("Seleziona tutti");
        Press(d.Buttons(d.Window).First(b => b.Current.Name.StartsWith("Riordina ", StringComparison.Ordinal)));
        Press(d.Buttons(d.Dialog())[0]);
    }

    /// <summary>Preme Interrompi a lavoro cominciato e attende l'esito.</summary>
    private static void PressStop(Driver d, Func<bool> started, string outcome)
    {
        AutomationElement? button = null;
        Until(() => (button = d.Find("Interrompi", ControlType.Button, d.StatusBar)) is { Current.IsEnabled: true, Current.IsOffscreen: false }, 20, "pulsante «Interrompi»");
        Until(started, 20, "primo progetto completato");
        Press(button!);
        Until(() => d.Status.Contains(outcome), 30, $"messaggio «{outcome}»");
        d.Idle();
    }

    private static IEnumerable<string> Unnamed(Driver d)
    {
        ControlType[] types = [ControlType.Button, ControlType.Edit, ControlType.ComboBox, ControlType.CheckBox, ControlType.RadioButton, ControlType.Slider, ControlType.List, ControlType.ListItem, ControlType.TabItem, ControlType.TreeItem];
        // Le parti interne di un controllo (frecce, campo della casella combinata) hanno il nome del controllo.
        ControlType[] owners = [ControlType.ScrollBar, ControlType.Slider, ControlType.ComboBox, ControlType.TreeItem, ControlType.TitleBar];
        foreach (var type in types)
            foreach (var element in d.All(type))
                // Attivo ma non raggiungibile da tastiera: è un contenitore o una decorazione.
                if (string.IsNullOrWhiteSpace(element.Current.Name) && !element.Current.IsOffscreen && (element.Current.IsKeyboardFocusable || !element.Current.IsEnabled) && !owners.Contains(TreeWalker.ControlViewWalker.GetParent(element).Current.ControlType))
                    yield return $"{type.ProgrammaticName} {element.Current.AutomationId}";
    }

    /// <summary>Tutti gli elementi, anche quelli che la vista per l'Assistente vocale salta.</summary>
    private static IEnumerable<AutomationElement> Raw(AutomationElement element)
    {
        for (var child = TreeWalker.RawViewWalker.GetFirstChild(element); child is not null; child = TreeWalker.RawViewWalker.GetNextSibling(child))
        {
            yield return child;
            foreach (var inner in Raw(child)) yield return inner;
        }
    }

    private static string[] Roots(DemoLibrary demo) =>
        [.. JsonElement.Parse(File.ReadAllText(Path.Combine(demo.Root, "dati-file", "settings.json"))).EnumerateObject()
            .First(p => p.Name.Equals("libraryRoots", StringComparison.OrdinalIgnoreCase)).Value.EnumerateArray().Select(r => r.GetString()!)];

    /// <summary>Sposta una cartella appena l'app ha finito di leggerla.</summary>
    private static void Move(string from, string to)
    {
        for (var i = 0; ; i++)
            try { Directory.Move(from, to); return; }
            catch (IOException) when (i < 50) { Thread.Sleep(100); }
    }

    private static string[] Snapshot(string folder) =>
        [.. Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order().Select(f => Path.GetRelativePath(folder, f) + " " + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))))];

    private static void Same(string[] before, string[] after)
    {
        var changed = before.Except(after).Concat(after.Except(before)).ToList();
        Require(changed.Count == 0, "contenuto diverso: " + string.Join("; ", changed.Take(5)));
    }
}
