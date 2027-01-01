using System.IO;
using ThreeDHelper.Ui.ViewModels;

namespace ThreeDHelper.Tests;

/// <summary>La barra di stato non deve nascondere esiti ed errori (fix 0.1.2, commit 9bff60a).</summary>
public class StatusTests
{
    [Fact]
    public async Task Expected_errors_are_shown_as_problem()
    {
        var status = new StatusViewModel();
        await status.RunAsync("Lettura…", () => throw new IOException("cartella non leggibile"));
        Assert.Equal(("cartella non leggibile", true, false), (status.Message, status.IsProblem, status.IsBusy));
    }

    [Fact]
    public async Task Silent_run_keeps_the_previous_message()
    {
        var status = new StatusViewModel { Message = "Importato: gancio." };
        await status.RunAsync(null, () => Task.CompletedTask);
        Assert.Equal(("Importato: gancio.", false), (status.Message, status.IsProblem));
    }

    [Fact]
    public async Task Silent_run_still_reports_errors()
    {
        var status = new StatusViewModel { Message = "Importato: gancio." };
        await status.RunAsync(null, () => throw new IOException("file aperto altrove"));
        Assert.Equal(("file aperto altrove", true), (status.Message, status.IsProblem));
    }

    [Fact]
    public async Task Cancellation_is_reported_only_when_announced()
    {
        var status = new StatusViewModel();
        await status.RunAsync("Operazione…", () => throw new OperationCanceledException());
        Assert.Equal("Operazione annullata.", status.Message);
        status.Message = "Esito precedente.";
        await status.RunAsync(null, () => throw new OperationCanceledException());
        Assert.Equal("Esito precedente.", status.Message);
    }

    [Fact]
    public void Preview_progress_does_not_cover_errors()
    {
        var status = new StatusViewModel();
        status.ShowProblem("La cartella di lavoro non è disponibile.");
        status.PreviewProgress = "Anteprime: 3 di 10";
        Assert.Equal(("La cartella di lavoro non è disponibile.", true), (status.Message, status.IsProblem));
        status.PreviewProgress = "";
        Assert.Equal(("La cartella di lavoro non è disponibile.", true), (status.Message, status.IsProblem));
    }

    [Fact]
    public Task Automatic_rescan_does_not_cover_errors() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        app.Status.ShowProblem("Errore precedente.");
        await app.Library.RescanAsync();
        await Wpf.WaitUntilAsync(() => app.Status.PreviewProgress == "");
        Assert.Equal(("Errore precedente.", true), (app.Status.Message, app.Status.IsProblem));
    });

    [Fact]
    public Task Announced_refresh_reports_the_result() => Wpf.RunAsync(async () =>
    {
        using var app = new AppHarness();
        app.Temp.AddModel(@"casa\gancio\a.stl");
        await app.OpenAsync();
        await app.Library.RefreshAsync();
        Assert.Equal(("Libreria aggiornata.", false), (app.Status.Message, app.Status.IsProblem));
    });
}