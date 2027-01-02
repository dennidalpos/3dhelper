using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace ThreeDHelper.UiChecks;

/// <summary>Una 3dhelper avviata su dati propri e pilotata con UI Automation.
/// Agisce solo sulla finestra del processo che ha avviato, mai cercandola per nome, e non scrive nei campi: ruberebbe il focus a chi usa il PC.</summary>
internal sealed class Driver(string exe, string folder)
{
    private static readonly string[] WindowButtons = ["Minimize", "Maximize", "Close", "Restore"];
    private readonly StringBuilder _log = new();
    private Process _process = null!;
    private string _data = "";

    public AutomationElement Window { get; private set; } = null!;
    public int Failures { get; private set; }
    public int Passed { get; private set; }
    public string Log => _log.ToString();

    public void Note(string text) => _log.AppendLine("      " + text);

    /// <summary>Esegue un passo di una prova e ne annota la durata.</summary>
    public void Step(string name, Action body)
    {
        var time = Stopwatch.StartNew();
        body();
        Note($"{name}: {time.Elapsed.TotalSeconds:0.0} s");
    }

    private void Fail(string text) { Failures++; _log.AppendLine("  NO  " + text); }

    public void Start(string name, string[] roots, string? downloads = null, double cardSize = 130, int width = 1500, int height = 844, bool recycle = true)
    {
        _data = Path.Combine(folder, "dati-" + name);
        Directory.CreateDirectory(_data);
        File.WriteAllText(Path.Combine(_data, "settings.json"), JsonSerializer.Serialize(new
        {
            LibraryRoots = roots,
            WatchedFolders = downloads is null ? Array.Empty<string>() : [downloads],
            CardSize = cardSize,
            RecycleOriginals = recycle,
            Window = new { Left = 60, Top = 40, Width = width, Height = height, Maximized = false },
        }));
        var info = new ProcessStartInfo(exe) { UseShellExecute = false };
        info.Environment["THREEDHELPER_DATA"] = _data;
        _process = Process.Start(info)!;
        Until(() => { _process.Refresh(); return _process.MainWindowHandle != 0; }, 30);
        Until(() => (Window = AutomationElement.FromHandle(_process.MainWindowHandle)) is not null);
        Until(() => Find("Libreria", ControlType.TabItem) is not null, 20);
        Idle();
    }

    public void Stop()
    {
        _process.CloseMainWindow();
        if (!_process.WaitForExit(10_000)) { _process.Kill(); Fail("l'app non si è chiusa da sola"); }
        else if (_process.ExitCode != 0) Fail($"l'app è uscita con codice {_process.ExitCode}");
        var errors = Path.Combine(_data, "errors.log");
        if (File.Exists(errors)) Fail("errori nel registro dell'app: " + File.ReadAllText(errors));
    }

    public void Kill() { try { if (_process is { HasExited: false }) _process.Kill(); } catch (InvalidOperationException) { } }

    /// <summary>Esegue una prova. Un errore non ferma le altre: salva la schermata e chiude i dialoghi rimasti.</summary>
    public void Check(string name, Action body)
    {
        var time = Stopwatch.StartNew();
        try
        {
            Tab("Libreria");
            body();
            Passed++;
            _log.AppendLine($"  OK  {name} ({time.Elapsed.TotalSeconds:0.0} s)");
        }
        catch (Exception e)
        {
            Fail($"{name}: {e.Message} | stato: {Try(() => Status)}");
            Try(() => { Shot("errore-" + name.Replace(' ', '-')); return ""; });
            foreach (var dialog in Try(Dialogs) ?? [])
                Try(() => { Pattern<WindowPattern>(dialog, WindowPattern.Pattern).Close(); return ""; });
        }
    }

    private static T? Try<T>(Func<T> action) where T : class { try { return action(); } catch (Exception) { return null; } }

    public static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    public static void Until(Func<bool> condition, int seconds = 10, [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var end = Environment.TickCount64 + seconds * 1000;
        while (true)
        {
            try { if (condition()) return; }
            // Mentre la finestra si ridisegna UI Automation può fallire per un istante.
            catch (Exception e) when (e is ElementNotAvailableException or COMException) { }
            if (Environment.TickCount64 > end) throw new TimeoutException("attesa scaduta: " + what);
            Thread.Sleep(50);
        }
    }

    private static T Pattern<T>(AutomationElement element, AutomationPattern pattern) where T : BasePattern => (T)element.GetCurrentPattern(pattern);

    public AutomationElement? Find(string name, ControlType? type = null, AutomationElement? root = null)
    {
        System.Windows.Automation.Condition condition = new PropertyCondition(AutomationElement.NameProperty, name);
        if (type is not null) condition = new AndCondition(condition, new PropertyCondition(AutomationElement.ControlTypeProperty, type));
        return (root ?? Window).FindFirst(TreeScope.Descendants, condition);
    }

    public List<AutomationElement> All(ControlType type, AutomationElement? root = null) =>
        [.. (root ?? Window).FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, type)).Cast<AutomationElement>()];

    public bool IsShown(string name) => Find(name) is { } e && !e.Current.IsOffscreen;

    /// <summary>Pulsanti attivi di un dialogo, senza quelli della barra del titolo.</summary>
    public List<AutomationElement> Buttons(AutomationElement root) =>
        [.. All(ControlType.Button, root).Where(b => b.Current.IsEnabled && b.Current.Name.Length > 0 && !WindowButtons.Contains(b.Current.AutomationId)
            && TreeWalker.ControlViewWalker.GetParent(b).Current.ControlType != ControlType.TitleBar)];

    public static void Press(AutomationElement button)
    {
        // Se il pulsante apre un dialogo la chiamata torna solo alla sua chiusura.
        var invoke = Pattern<InvokePattern>(button, InvokePattern.Pattern);
        _ = Task.Run(() => { try { invoke.Invoke(); } catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or COMException or TimeoutException) { } });
        Thread.Sleep(200);
    }

    public void Click(string name, AutomationElement? root = null)
    {
        AutomationElement? button = null;
        Until(() => (button = Find(name, ControlType.Button, root)) is { Current.IsEnabled: true }, what: $"pulsante «{name}»");
        Press(button!);
    }

    public void Toggle(string name) { Pattern<TogglePattern>(Find(name, ControlType.Button)!, TogglePattern.Pattern).Toggle(); Thread.Sleep(600); }

    public void Tab(string name) { Pattern<SelectionItemPattern>(Find(name, ControlType.TabItem)!, SelectionItemPattern.Pattern).Select(); Thread.Sleep(300); }

    public void Choose(string combo, int index)
    {
        var box = Find(combo, ControlType.ComboBox)!;
        var list = Pattern<ExpandCollapsePattern>(box, ExpandCollapsePattern.Pattern);
        list.Expand();
        Until(() => All(ControlType.ListItem, box).Count > index);
        Pattern<SelectionItemPattern>(All(ControlType.ListItem, box)[index], SelectionItemPattern.Pattern).Select();
        list.Collapse();
    }

    private List<AutomationElement> Dialogs() => [.. Window.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window)).Cast<AutomationElement>()];

    public AutomationElement Dialog(string? title = null, int seconds = 10)
    {
        AutomationElement? dialog = null;
        Until(() => (dialog = Dialogs().FirstOrDefault(d => title is null || d.Current.Name == title)) is not null, seconds, $"dialogo «{title}»");
        Thread.Sleep(200);
        return dialog!;
    }

    public List<AutomationElement> Cards => All(ControlType.ListItem, Find("Progetti", ControlType.List));

    public AutomationElement Card(string title)
    {
        AutomationElement? card = null;
        Until(() => (card = Cards.FirstOrDefault(c => c.Current.Name.StartsWith(title, StringComparison.Ordinal))) is not null, what: $"progetto «{title}»");
        if (card!.TryGetCurrentPattern(ScrollItemPattern.Pattern, out var scroll)) ((ScrollItemPattern)scroll).ScrollIntoView();
        return card;
    }

    public void Select(string title) { Pattern<SelectionItemPattern>(Card(title), SelectionItemPattern.Pattern).Select(); Thread.Sleep(900); }

    public AutomationElement StatusBar => Window.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.StatusBar));

    public string Status => string.Join(" ", All(ControlType.Text, StatusBar).Select(t => t.Current.Name));

    public bool HasText(string part) => All(ControlType.Text).Any(t => t.Current.Name.Contains(part));

    /// <summary>Attende la fine dell'operazione in corso.</summary>
    public void Idle(int seconds = 30)
    {
        Thread.Sleep(400);
        Until(() => Find("Operazione in corso", root: StatusBar) is not { } bar || bar.Current.IsOffscreen, seconds, "fine dell'operazione");
        Thread.Sleep(200);
    }

    /// <summary>Attesa più lunga della finestra a un messaggio: oltre un secondo l'interfaccia sembra bloccata.</summary>
    public long WorstResponse(int seconds)
    {
        long worst = 0;
        var end = Environment.TickCount64 + seconds * 1000;
        while (Environment.TickCount64 < end)
        {
            var time = Stopwatch.StartNew();
            Native.SendMessageTimeout(Window.Current.NativeWindowHandle, 0, 0, 0, 2, 10_000, out _);
            worst = Math.Max(worst, time.ElapsedMilliseconds);
            Thread.Sleep(50);
        }
        return worst;
    }

    public void Shot(string name, AutomationElement? window = null)
    {
        nint handle = (window ?? Window).Current.NativeWindowHandle;
        Native.GetWindowRect(handle, out var r);
        var screen = Native.GetDC(0);
        var memory = Native.CreateCompatibleDC(screen);
        var bitmap = Native.CreateCompatibleBitmap(screen, r.Right - r.Left, r.Bottom - r.Top);
        try
        {
            Native.SelectObject(memory, bitmap);
            Native.PrintWindow(handle, memory, 2); // funziona anche con la finestra coperta
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions())));
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            encoder.Save(file);
        }
        finally { Native.DeleteDC(memory); Native.DeleteObject(bitmap); _ = Native.ReleaseDC(0, screen); }
    }
}

internal static class Native
{
    public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] public static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(nint value);
    [DllImport("user32.dll")] public static extern nint SendMessageTimeout(nint window, uint message, nint w, nint l, uint flags, uint timeout, out nint result);
    [DllImport("user32.dll")] public static extern nint GetDC(nint window);
    [DllImport("user32.dll")] public static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] public static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] public static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(nint value);
}
