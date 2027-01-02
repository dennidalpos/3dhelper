using System.Windows;
using System.Windows.Threading;
using ThreeDHelper.Infrastructure;
using ThreeDHelper.Infrastructure.Import;
using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Infrastructure.Previews;
using ThreeDHelper.Infrastructure.Reorganize;
using ThreeDHelper.Ui.Controls;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

// Gli hook dei dialoghi sono statici e il thread WPF è uno solo: le prove non girano in parallelo.
[assembly: Xunit.v3.Parallelization(Mode = Xunit.Sdk.ParallelMode.None)]

namespace ThreeDHelper.Tests;

/// <summary>Un solo thread STA con Dispatcher e Application, per le prove che toccano i ViewModel dell'app.</summary>
internal static class Wpf
{
    private static readonly Lazy<Dispatcher> Host = new(() =>
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            var app = new Application();
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/3dhelper;component/Controls/Controls.xaml") });
            // Senza una MainWindow esplicita, WPF assegna il primo dialogo creato: i dialoghi poi si imposterebbero Owner da soli.
            // Va mostrata perché Owner accetta solo finestre già visualizzate: 0×0 fuori schermo, senza rubare il fuoco.
            app.MainWindow = new Window { Width = 0, Height = 0, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
            app.MainWindow.Show();
            dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            ready.Set();
            Dispatcher.Run();
        })
        { IsBackground = true, Name = "WPF tests" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        ready.Wait();
        return dispatcher!;
    });

    public static Task RunAsync(Func<Task> body) => Host.Value.InvokeAsync(body).Task.Unwrap();

    public static TreeNode CategoryNode(LibraryViewModel library, string path)
    {
        TreeNode? Find(IEnumerable<TreeNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (n.Kind == NodeKind.Category && n.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) return n;
                if (Find(n.Children) is { } found) return found;
            }
            return null;
        }
        return Find(library.Tree) ?? throw new InvalidOperationException($"Categoria non trovata: {path}");
    }

    /// <summary>Attende una condizione lasciando girare il Dispatcher, con un limite di tempo.</summary>
    public static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 15_000)
    {
        var limit = Environment.TickCount64 + timeoutMs;
        while (!condition())
        {
            if (Environment.TickCount64 > limit) throw new TimeoutException("La condizione attesa non si è avverata.");
            await Task.Delay(20);
        }
    }
}

/// <summary>Risponde ai dialoghi senza finestre e registra le domande; Dispose ripristina tutto.</summary>
internal sealed class DialogHooks : IDisposable
{
    public List<string> Asks { get; } = [];
    public List<string> Problems { get; } = [];
    public bool? Answer { get; set; }
    /// <summary>Risposta per titolo, quando domande diverse vogliono risposte diverse.</summary>
    public Func<string, bool?>? AnswerFor { get; set; }

    public DialogHooks(bool? answer = true)
    {
        Answer = answer;
        MessageDialog.AskHook = (title, _, _, _) => { Asks.Add(title); return AnswerFor is { } answerFor ? answerFor(title) : Answer; };
        MessageDialog.ProblemsHook = (title, _) => Problems.Add(title);
    }

    public void Dispose()
    {
        MessageDialog.AskHook = null;
        MessageDialog.ProblemsHook = null;
        ImportDialog.ShowHook = null;
        CategoryDialog.ShowHook = null;
        FoldersDialog.ShowHook = null;
        UnifyDialog.ShowHook = null;
    }
}

/// <summary>I servizi dell'app su una cartella temporanea, come in App.OnStartup ma senza finestra.</summary>
internal sealed class AppHarness : IDisposable
{
    public TempFolder Temp { get; } = new();
    public SettingsStore Settings { get; }
    public LibraryIndex Index { get; }
    public PreviewService Previews { get; }
    public Inbox Inbox { get; }
    public Reorganizer Reorganizer { get; }
    public StatusViewModel Status { get; } = new();
    public LibraryViewModel Library { get; }
    public ReorganizeViewModel Reorganize { get; }

    public AppHarness()
    {
        Settings = new SettingsStore(Temp.Paths);
        // Niente Cestino vero nelle prove: gli originali restano al loro posto.
        Settings.Update(s => s with { LibraryRoots = [Temp.Library], WatchedFolders = [], RecycleOriginals = false });
        Index = new LibraryIndex(Temp.Paths);
        Previews = new PreviewService(Temp.Paths, Index);
        Inbox = new Inbox(Temp.Paths);
        Reorganizer = new Reorganizer(Temp.Paths);
        Library = new LibraryViewModel(Settings, Index, Previews, new ProjectImporter(), Inbox, Reorganizer, Temp.Paths, new SlicerViewModel(Settings, Status), Status);
        Reorganize = new ReorganizeViewModel(Library, Reorganizer, Status);
    }

    public Task OpenAsync() => Library.StartAsync();

    public void Dispose()
    {
        Library.Dispose();
        Index.Dispose();
        // Le anteprime in corso possono tenere un file aperto per un istante dopo la cancellazione.
        for (var i = 0; ; i++)
            try { Temp.Dispose(); break; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException && i < 40) { Thread.Sleep(50); }
    }
}
