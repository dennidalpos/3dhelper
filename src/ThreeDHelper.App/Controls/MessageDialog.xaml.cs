using System.Windows;

namespace ThreeDHelper.Ui.Controls;

/// <summary>Domande e avvisi con pulsanti che dicono cosa succede.</summary>
public partial class MessageDialog : Window
{
    private bool? _answer;

    internal MessageDialog(string title, string message, string yes, string? no, string? cancel, bool danger = false)
    {
        InitializeComponent();
        (Title, Message.Text, Yes.Content, No.Content, Cancel.Content) = (title, message, yes, no, cancel);
        No.Visibility = no is null ? Visibility.Collapsed : Visibility.Visible;
        Cancel.Visibility = cancel is null ? Visibility.Collapsed : Visibility.Visible;
        // Senza alternative Esc chiude l'avviso.
        Yes.IsCancel = cancel is null;
        Owner = Application.Current.MainWindow;
        if (danger)
        {
            // Un Invio di troppo non deve eliminare nulla: il pulsante predefinito è quello che annulla.
            Yes.SetResourceReference(StyleProperty, "DangerButton");
            (Yes.IsDefault, Cancel.IsDefault) = (false, true);
        }
        Loaded += (_, _) => (danger ? Cancel : Yes).Focus();
    }

    // Nei test rispondono senza finestra; nell'app restano null.
    internal static Func<string, string, string, string?, bool?>? AskHook;
    internal static Action<string, IEnumerable<string>>? ProblemsHook;

    /// <param name="danger">L'operazione non si può annullare: la scelta predefinita diventa rinunciare.</param>
    /// <returns>Vero per <paramref name="yes"/>, falso per <paramref name="no"/>, null se l'utente annulla.</returns>
    public static bool? Ask(string title, string message, string yes, string? no = null, bool danger = false)
    {
        if (AskHook is { } hook) return hook(title, message, yes, no);
        var dialog = new MessageDialog(title, message, yes, no, yes.StartsWith("Annulla", StringComparison.Ordinal) ? "Lascia com'è" : "Annulla", danger); // due "Annulla" vicini non si distinguono
        dialog.ShowDialog();
        return dialog._answer;
    }

    public static void ShowProblems(string title, IEnumerable<string> problems)
    {
        if (ProblemsHook is { } hook) { hook(title, problems); return; }
        new MessageDialog(title, string.Join("\n", problems), "Chiudi", null, null).ShowDialog();
    }

    private void OnYes(object sender, RoutedEventArgs e) => Answer(true);
    private void OnNo(object sender, RoutedEventArgs e) => Answer(false);

    private void Answer(bool value)
    {
        _answer = value;
        DialogResult = true;
    }
}
