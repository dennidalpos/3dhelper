using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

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

    private CancellationTokenSource? _stop;
    /// <summary>L'operazione in corso si può fermare tra un progetto e l'altro.</summary>
    [ObservableProperty] public partial bool CanStop { get; private set; }
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(StopCommand))] public partial bool IsStopping { get; private set; }

    /// <summary>Offre Interrompi finché il risultato non viene rilasciato. Con un solo elemento non c'è nulla da interrompere.</summary>
    public StopScope AllowStop(int count)
    {
        _stop = new CancellationTokenSource();
        (CanStop, IsStopping) = (count > 1, false);
        return new StopScope(this, _stop.Token);
    }

    public sealed class StopScope(StatusViewModel status, CancellationToken token) : IDisposable
    {
        public CancellationToken Token => token;
        public void Dispose() => (status._stop, status.CanStop, status.IsStopping) = (null, false, false);
    }

    private bool CanRequestStop => !IsStopping;

    [RelayCommand(CanExecute = nameof(CanRequestStop))]
    private void Stop()
    {
        if (_stop is null) return;
        IsStopping = true;
        _stop.Cancel();
        Message = "Mi fermo dopo il progetto in corso…";
    }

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
