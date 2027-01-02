namespace ThreeDHelper.Tests;

/// <summary>Eliminazione di progetti: Cestino o definitiva, sempre con conferma esplicita.</summary>
public class DeleteTests
{
    private static void AnswerDelete(DialogHooks hooks, bool? choice, bool? confirm) =>
        hooks.AnswerFor = title => title == "Eliminare il progetto" ? choice : confirm;

    [Fact]
    public Task Permanent_delete_removes_the_folder_and_the_card() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: true);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => app.Library.Cards.Count == 0);
        Assert.False(Directory.Exists(Path.Combine(app.Temp.Library, @"casa\gancio")));
        Assert.True(Directory.Exists(Path.Combine(app.Temp.Library, "casa"))); // la categoria resta
        Assert.Null(app.Library.Detail);
        Assert.Contains("Eliminato definitivamente", app.Status.Message);
        Assert.Equal(["Eliminare il progetto", "Elimina definitivamente"], hooks.Asks);
    });

    [Fact]
    public Task Cancelled_delete_keeps_everything() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: null, confirm: true);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"casa\gancio\a.stl")));
        Assert.Single(app.Library.Cards);
        Assert.Single(hooks.Asks);
    });

    [Fact]
    public Task The_second_confirmation_can_be_cancelled() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: null);
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Library.SelectedCard = app.Library.Cards[0];
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"casa\gancio\a.stl")));
        Assert.Equal(["Eliminare il progetto", "Elimina definitivamente"], hooks.Asks);
    });

    [Fact]
    public Task Deleting_loose_files_keeps_the_folder_and_other_projects() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: true);
        app.Temp.AddModel(@"gancio\a.stl");
        app.Temp.AddModel("sciolto.stl");
        await app.OpenAsync();
        var loose = app.Library.Cards.First(c => c.Project.IsLoose);
        app.Library.SelectedCard = loose;
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !File.Exists(Path.Combine(app.Temp.Library, "sciolto.stl")));
        Assert.True(Directory.Exists(app.Temp.Library));
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"gancio\a.stl")));
        Assert.Equal(["gancio"], app.Library.Cards.Select(c => c.Project.Name));
    });

    [Fact]
    public Task Deleting_varie_keeps_child_projects() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        using var hooks = new DialogHooks();
        AnswerDelete(hooks, choice: false, confirm: true);
        app.Temp.AddModel(@"misc\sciolto.stl");
        app.Temp.AddModel(@"misc\sub\b.stl");
        await app.OpenAsync();
        var varie = app.Library.Cards.First(c => c.Project is { IsLoose: true, RelativePath.Length: > 0 });
        app.Library.SelectedCard = varie;
        await app.Library.Detail!.DeleteCommand.ExecuteAsync(null);
        await Wpf.WaitUntilAsync(() => !File.Exists(Path.Combine(app.Temp.Library, @"misc\sciolto.stl")));
        Assert.True(File.Exists(Path.Combine(app.Temp.Library, @"misc\sub\b.stl")));
        Assert.Equal(["sub"], app.Library.Cards.Select(c => c.Project.Name));
    });
}
