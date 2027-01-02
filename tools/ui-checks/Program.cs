// Prove ripetibili dell'interfaccia su una libreria dimostrativa.
// Uso: dotnet run --project tools/ui-checks [-- --exe <3dhelper.exe>] [-- --only <gruppo>]
// I gruppi girano insieme, ognuno con la sua app e i suoi dati in artifacts\ui-checks, dove restano le schermate.
// I file dimostrativi eliminati finiscono nel Cestino vero. Il computer deve essere sbloccato.
using System.Diagnostics;
using System.Text;
using ThreeDHelper.UiChecks;

Console.OutputEncoding = Encoding.UTF8;
Native.SetProcessDpiAwarenessContext(-4);

string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
var root = new DirectoryInfo(AppContext.BaseDirectory);
while (root is not null && !File.Exists(Path.Combine(root.FullName, "3dhelper.slnx"))) root = root.Parent;
if (root is null) throw new InvalidOperationException("Cartella del repository non trovata.");
// bin\<configurazione>\<framework>: l'app è stata compilata con la stessa configurazione.
var output = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd('\\'));
var exe = Path.GetFullPath(Option("--exe") ?? Path.Combine(root.FullName, @"src\ThreeDHelper.App\bin", output.Parent!.Name, output.Name, "3dhelper.exe"));
if (!File.Exists(exe)) { Console.Error.WriteLine("App non trovata: " + exe); return 2; }

var groups = Groups.All.Where(g => Option("--only") is not { } only || g.Name == only).ToList();
if (groups.Count == 0) { Console.Error.WriteLine("Gruppi: " + string.Join(", ", Groups.All.Select(g => g.Name))); return 2; }
var work = Path.Combine(root.FullName, @"artifacts\ui-checks");
var total = Stopwatch.StartNew();
Console.WriteLine("App: " + exe);

var results = await Task.WhenAll(groups.Select(group => Task.Factory.StartNew(() =>
{
    var folder = Path.Combine(work, group.Name);
    if (Directory.Exists(folder)) Directory.Delete(folder, true);
    var driver = new Driver(exe, folder);
    string? broken = null;
    try { group.Run(driver, new DemoLibrary(folder)); }
    catch (Exception e) { broken = e.Message; }
    finally { driver.Kill(); }
    lock (groups)
    {
        Console.WriteLine($"{group.Name}:");
        Console.Write(driver.Log);
        if (broken is not null) Console.WriteLine("  NO  gruppo interrotto: " + broken);
    }
    return (driver.Passed, Failed: driver.Failures + (broken is null ? 0 : 1));
}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

var failed = results.Sum(r => r.Failed);
Console.WriteLine($"{results.Sum(r => r.Passed)} prove riuscite, {failed} non riuscite in {total.Elapsed.TotalSeconds:0} s. Schermate: {work}");
return failed == 0 ? 0 : 1;
