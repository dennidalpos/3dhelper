using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ThreeDHelper.Ui.ViewModels;

/// <summary>Messaggio e avanzamento mostrati nella barra inferiore.</summary>
public sealed partial class StatusViewModel : ObservableObject
{
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial bool IsBusy { get; set; }

    /// <summary>Esegue un'operazione mostrando gli errori previsti nella barra invece di interrompere l'app.</summary>
    public async Task RunAsync(string message, Func<Task> action)
    {
        IsBusy = true;
        Message = message;
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            Message = "Operazione annullata.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException
            or NotSupportedException or System.ComponentModel.Win32Exception or Core.Sources.SourceException)
        {
            Message = e.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}
