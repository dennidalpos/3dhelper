using ThreeDHelper.Infrastructure.Library;
using ThreeDHelper.Ui.ViewModels;
using ThreeDHelper.Ui.Views;

namespace ThreeDHelper.Tests;

/// <summary>Modifiche non salvate, preferiti e filtri (task #16), a livello di ViewModel.</summary>
public class UnsavedEditsTests
{
    [Fact]
    public Task Switching_project_with_unsaved_edits_saves_them() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(true);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModel(@"casa\morsetto\b.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "gancio");
        app.Library.Detail!.Notes = "nota da salvare";
        Assert.True(app.Library.Detail.IsDirty);
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "morsetto");
        await Wpf.WaitUntilAsync(() => app.Library.Detail?.Project.Name == "morsetto");
        Assert.Contains("Modifiche non salvate", hooks.Asks);
        Assert.Equal("nota da salvare", MetadataStore.TryRead(Path.Combine(app.Temp.Library, "casa", "gancio"))!.Notes);
    });

    [Fact]
    public Task Discarding_leaves_the_file_unchanged() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(false);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModel(@"casa\morsetto\b.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "gancio");
        app.Library.Detail!.Notes = "nota da buttare";
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "morsetto");
        await Wpf.WaitUntilAsync(() => app.Library.Detail?.Project.Name == "morsetto");
        Assert.Null(MetadataStore.TryRead(Path.Combine(app.Temp.Library, "casa", "gancio"))?.Notes);
    });

    [Fact]
    public Task Cancelling_stays_on_the_edited_project() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModel(@"casa\morsetto\b.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "gancio");
        var detail = app.Library.Detail!;
        detail.Notes = "nota ancora aperta";
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "morsetto");
        await Wpf.WaitUntilAsync(() => app.Library.SelectedCard?.Project.Name == "gancio");
        Assert.Same(detail, app.Library.Detail);
        Assert.True(app.Library.Detail!.IsDirty);
        Assert.Null(MetadataStore.TryRead(Path.Combine(app.Temp.Library, "casa", "gancio"))?.Notes);
    });

    [Fact]
    public Task Closing_answers_drive_save_and_exit() => Wpf.RunAsync(async () =>
    {
        // La chiusura della finestra chiama ConfirmLeaveAsync: vero salva, falso esce senza salvare, null resta.
        foreach (var (answer, expected) in new (bool? Answer, bool Expected)[] { (true, true), (false, true), (null, false) })
        {
            using var app = new AppHarness();
            using var hooks = new DialogHooks(answer);
            app.Temp.AddModel(@"casa\gancio\a.stl");
            await app.OpenAsync();
            app.Library.SelectedCard = app.Library.Cards[0];
            app.Library.Detail!.Notes = "nota";
            Assert.Equal(expected, await app.Library.ConfirmLeaveAsync());
            var saved = MetadataStore.TryRead(Path.Combine(app.Temp.Library, "casa", "gancio"))?.Notes;
            Assert.Equal(answer == true ? "nota" : null, saved);
        }
    });

    [Fact]
    public Task Favorite_is_saved_alone_without_losing_edits() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        var detail = app.Library.Detail!;
        detail.Notes = "bozza non salvata";
        detail.RotateX = 30;
        detail.Favorite = true;
        var folder = Path.Combine(app.Temp.Library, "casa", "gancio");
        await Wpf.WaitUntilAsync(() => app.Status.Message == "Aggiunto ai preferiti.");
        Assert.Same(detail, app.Library.Detail);
        Assert.True(app.Library.Detail!.IsDirty);
        Assert.Equal(30, app.Library.Detail.RotateX);
        Assert.Null(MetadataStore.TryRead(folder)?.Notes);
        Assert.Equal("Aggiunto ai preferiti.", app.Status.Message);
    });

    [Fact]
    public Task Clearing_filters_restores_the_selection() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        app.Temp.AddModel(@"casa\morsetto\b.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "gancio");
        var detail = app.Library.Detail!;
        app.Library.SearchText = "xyznessuno";
        app.Library.SelectedCard = null; // come fa la lista quando la scheda aperta esce dalla vista
        Assert.Same(detail, app.Library.Detail);
        app.Library.ClearFiltersCommand.Execute(null);
        app.Library.SelectNode(app.Library.Tree[0]);
        Assert.Equal("", app.Library.SearchText);
        Assert.True(app.Library.Tree[0].IsSelected);
        Assert.Equal("gancio", app.Library.SelectedCard?.Project.Name);
        Assert.Same(detail, app.Library.Detail);
    });

    [Fact]
    public Task Reorganize_and_import_are_disabled_without_choices() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        await app.OpenAsync();
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        Assert.False(app.Reorganize.HasRows);
        Assert.False(app.Reorganize.ApplyCommand.CanExecute(null));
        app.Temp.AddModel(@"Gancio\a.stl");
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        Assert.True(app.Reorganize.HasRows);
        app.Reorganize.SelectNoneCommand.Execute(null);
        Assert.False(app.Reorganize.ApplyCommand.CanExecute(null));
        app.Reorganize.SelectAllCommand.Execute(null);
        Assert.True(app.Reorganize.ApplyCommand.CanExecute(null));

        var items = new[]
        {
            new ImportProposal { Source = "a.zip", Name = "a", Note = "n" },
            new ImportProposal { Source = "b.zip", Name = "b", Note = "n" },
        };
        var dialog = new ImportDialog(items, recycle: false);
        Assert.True(dialog.Import.IsEnabled); // le proposte nascono selezionate
        items[0].IsSelected = false;
        items[1].IsSelected = false;
        Assert.False(dialog.Import.IsEnabled);
        items[1].IsSelected = true;
        Assert.True(dialog.Import.IsEnabled);
    });

    [Fact]
    public Task Reorganization_asks_and_can_be_cancelled() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"Gancio\a.stl");
        await app.OpenAsync();
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        Assert.True(app.Reorganize.HasRows);
        await app.Reorganize.ApplyCommand.ExecuteAsync(null);
        Assert.Contains("Riordina", hooks.Asks);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "Gancio")));
        hooks.Answer = true;
        await app.Reorganize.ApplyCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library, "Gancio")));
    });

    [Fact]
    public Task Reorganization_with_unsaved_edits_asks_twice() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(true);
        app.Temp.AddModel(@"Gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        app.Library.Detail!.Notes = "bozza";
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        await app.Reorganize.ApplyCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library, "Gancio")));
        Assert.Equal(["Riordina", "Modifiche non salvate"], hooks.Asks);
    });

    [Fact]
    public Task Undo_asks_and_restores_files() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(true);
        app.Temp.AddModel(@"Gancio\a.stl");
        await app.OpenAsync();
        await app.Reorganize.ComputeCommand.ExecuteAsync(null);
        await app.Reorganize.ApplyCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library, "Gancio")));
        app.Reorganize.UpdateUndo();
        Assert.True(app.Reorganize.CanUndo);
        await app.Reorganize.UndoCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => Directory.Exists(Path.Combine(app.Temp.Library, "Gancio")));
        Assert.Contains("Annulla riordino", hooks.Asks);
    });

    [Fact]
    public Task Moving_a_project_already_in_library_asks_about_edits() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"gancio\a.stl");
        await app.OpenAsync();
        await Wpf.WaitUntilAsync(() => app.Library.HasPending);
        Assert.True(app.Library.HasOnePending);
        Assert.Contains("gancio", app.Library.PendingLabel);
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "gancio");
        app.Library.Detail!.Notes = "bozza";
        await app.Library.ConfirmPendingCommand.ExecuteAsync(null);
        Assert.Contains("Modifiche non salvate", hooks.Asks);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
        hooks.Answer = true;
        await app.Library.ConfirmPendingCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !Directory.Exists(Path.Combine(app.Temp.Library, "gancio")));
    });

    [Fact]
    public Task A_failed_save_keeps_the_edits_and_reports() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(true);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        var detail = app.Library.Detail!;
        detail.Notes = "bozza";
        var ok = true;
        // Un file al posto della cartella .3dhelper fa fallire la scrittura; sorveglianza sospesa per non richiudere il dettaglio.
        await app.Library.RunExclusiveAsync(async () =>
        {
            File.WriteAllText(Path.Combine(detail.Folder, ".3dhelper"), "non è una cartella");
            ok = await app.Library.ConfirmLeaveAsync();
        });
        Assert.False(ok);
        Assert.True(detail.IsDirty);
        Assert.True(app.Status.IsProblem);
    });

    [Fact]
    public Task Renaming_a_category_asks_about_edits() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks(null);
        app.Temp.AddModel(@"mie\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectNode(Wpf.CategoryNode(app.Library, "mie"));
        app.Library.SelectedCard = app.Library.Cards.First(c => c.Project.Name == "gancio");
        app.Library.Detail!.Notes = "bozza";
        CategoryDialog.ShowHook = d => { d.Input.Text = "nuove"; return true; };
        Assert.True(app.Library.RenameCategoryCommand.CanExecute(null));
        await app.Library.RenameCategoryCommand.ExecuteAsync(null);
        Assert.Contains("Modifiche non salvate", hooks.Asks);
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "mie")));
        hooks.Answer = true;
        await app.Library.RenameCategoryCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => Directory.Exists(Path.Combine(app.Temp.Library, "nuove")));
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, "mie")));
    });
}
