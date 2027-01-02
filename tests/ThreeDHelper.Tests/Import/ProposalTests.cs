using System.Windows;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Proposte di nuovi file, categorie e operazioni esclusive sui file (task #8), a livello di ViewModel.</summary>
public class ProposalTests
{
    [Fact]
    public Task Confirm_imports_the_proposed_project() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"gancio\a.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.HasPending);
        Assert.True(app.Library.HasOnePending);
        Assert.Contains("gancio", app.Library.PendingLabel);
        await app.Library.ConfirmPendingCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !app.Library.HasPending);
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
        Assert.Contains("Importato", app.Status.Message);
    });

    [Fact]
    public Task Ignore_keeps_files_and_stops_proposing() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"gancio\a.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.HasPending);
        await app.Library.IgnorePendingCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !app.Library.HasPending);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
        await app.Library.FindNewAsync();
        Assert.False(app.Library.HasPending);
    });

    [Fact]
    public Task Review_applies_only_checked_items() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"gancio\a.stl");
        app.Temp.AddModel(@"morsetto\b.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.Pending.Count == 2);
        ImportDialog.ShowHook = d =>
        {
            foreach (var item in app.Library.Pending) item.IsSelected = item.Name == "gancio";
            d.Recycle.IsChecked = false;
            return true;
        };
        await app.Library.ReviewPendingCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => app.Library.Pending.Count == 1 && app.Library.Pending[0].Name == "morsetto");
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "morsetto")));
    });

    [Fact]
    public Task Review_cancelled_changes_nothing() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"gancio\a.stl");
        app.Temp.AddModel(@"morsetto\b.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.Pending.Count == 2);
        ImportDialog.ShowHook = _ => false;
        await app.Library.ReviewPendingCommand.ExecuteAsync(null);
        Assert.Equal(2, app.Library.Pending.Count);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "morsetto")));
    });

    [Fact]
    public Task Category_add_and_remove_with_stale_filter_fallback() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        CategoryDialog.ShowHook = d => { d.Input.Text = "progetti_miei"; return true; };
        await app.Library.AddCategoryCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => Directory.Exists(Path.Combine(app.Temp.Library, "progetti_miei")));
        app.Library.SelectNode(Wpf.CategoryNode(app.Library, "progetti_miei"));
        Assert.Empty(app.Library.View.Cast<object>());
        await app.Library.RemoveCategoryCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library, "progetti_miei")));
        // Il filtro sulla categoria tolta non deve lasciare una libreria vuota: si torna a "Tutti i progetti".
        Assert.True(app.Library.Tree[0].IsSelected);
        Assert.Equal(app.Library.Cards.Count, app.Library.View.Cast<object>().Count());
    });

    [Fact]
    public Task RunExclusiveAsync_serializes_file_changes() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        await app.OpenAsync();
        var entered = new List<int>();
        var gate = new TaskCompletionSource();
        var first = app.Library.RunExclusiveAsync(async () => { entered.Add(1); await gate.Task; });
        await Wpf.WaitUntilAsync(() => entered.Count == 1);
        var second = app.Library.RunExclusiveAsync(() => { entered.Add(2); return Task.CompletedTask; });
        await Task.Delay(120);
        Assert.Equal([1], entered);
        gate.SetResult();
        await Task.WhenAll(first, second);
        Assert.Equal([1, 2], entered);
    });

    [Fact]
    public Task A_confirmed_proposal_waits_for_the_file_gate() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"gancio\a.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.HasPending);
        var gate = new TaskCompletionSource();
        var busy = app.Library.RunExclusiveAsync(() => gate.Task);
        var import = app.Library.ConfirmPendingCommand.ExecuteAsync(null);
        await Task.Delay(150);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
        gate.SetResult();
        await Task.WhenAll(busy, import);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
    });

    [Fact]
    public Task Recycle_option_hidden_when_no_originals_to_move() => Wpf.RunAsync(async () =>
    {
        var external = new ImportProposal { Source = "x.zip", Name = "x", Note = "n" };
        var temporary = new ImportProposal { Source = "y.zip", Name = "y", Note = "n", IsTemporary = true };
        Assert.Equal(Visibility.Visible, new ImportDialog([external], recycle: true).Recycle.Visibility);
        Assert.Equal(Visibility.Collapsed, new ImportDialog([temporary], recycle: true).Recycle.Visibility);
    });
}
