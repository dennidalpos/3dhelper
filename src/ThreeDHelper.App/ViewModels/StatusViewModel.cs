using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Messaggio e avanzamento mostrati nella barra inferiore.</summary>
public sealed partial class StatusViewModel : ObservableObject
{
    [ObservableProperty] public partial string Message { get; set; } = "";
    /// <summary>Il messaggio segnala un errore. Un messaggio nuovo lo azzera.</summary>
    [ObservableProperty] public partial bool IsProblem { get; private set; }
    [ObservableProperty] public partial bool IsBusy { get; set; }

    /// <summary>Avanzamento delle anteprime, separato da <see cref="Message"/> per non coprire esiti ed errori.</summary>
    [ObservableProperty] public partial string PreviewProgress { get; set; } = "";

    partial void OnMessageChanged(string value) => IsProblem = false;

    public void ShowProblem(string message) => (Message, IsProblem) = (message, true);

    /// <summary>Esegue un'operazione mostrando gli errori previsti nella barra invece di interrompere l'app.
    /// Senza messaggio lavora in silenzio: lascia quello presente, a meno di errori.</summary>
    public async Task RunAsync(string? message, Func<Task> action)
    {
        if (message is not null) (IsBusy, Message) = (true, message);
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            if (message is not null) Message = "Operazione annullata.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
            or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            ShowProblem(Infrastructure.Problems.Describe(e));
        }
        finally
        {
            if (message is not null) IsBusy = false;
        }
    }
}
