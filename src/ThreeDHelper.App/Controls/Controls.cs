using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace ThreeDHelper.Ui.Controls;

/// <summary>Riquadro con titolo, usato nelle impostazioni.</summary>
public sealed class Card : HeaderedContentControl;

/// <summary>Etichetta sopra un campo. L'etichetta è anche il nome letto dagli screen reader, se il campo non ne ha uno suo.</summary>
public sealed class Field : HeaderedContentControl
{
    protected override void OnInitialized(EventArgs e)
    {
        base.OnInitialized(e);
        if (Content is Control field && Header is string label && AutomationProperties.GetName(field).Length == 0) AutomationProperties.SetName(field, label);
    }
}

/// <summary>Immagine sullo sfondo scuro delle anteprime, con un messaggio quando manca.</summary>
public sealed class PreviewFrame : Control
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(nameof(Source), typeof(ImageSource), typeof(PreviewFrame));
    public static readonly DependencyProperty MessageProperty = DependencyProperty.Register(nameof(Message), typeof(string), typeof(PreviewFrame));
    public static readonly DependencyProperty MessageDetailProperty = DependencyProperty.Register(nameof(MessageDetail), typeof(string), typeof(PreviewFrame));

    public ImageSource? Source { get => (ImageSource?)GetValue(SourceProperty); set => SetValue(SourceProperty, value); }
    public string? Message { get => (string?)GetValue(MessageProperty); set => SetValue(MessageProperty, value); }
    public string? MessageDetail { get => (string?)GetValue(MessageDetailProperty); set => SetValue(MessageDetailProperty, value); }
}

/// <summary>Spiega perché un'area è vuota e, se serve, offre il passo successivo.</summary>
public sealed class EmptyState : Control
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(EmptyState));
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(EmptyState));
    public static readonly DependencyProperty ActionProperty = DependencyProperty.Register(nameof(Action), typeof(string), typeof(EmptyState));
    public static readonly DependencyProperty CommandProperty = DependencyProperty.Register(nameof(Command), typeof(ICommand), typeof(EmptyState));

    public string? Title { get => (string?)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? Text { get => (string?)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string? Action { get => (string?)GetValue(ActionProperty); set => SetValue(ActionProperty, value); }
    public ICommand? Command { get => (ICommand?)GetValue(CommandProperty); set => SetValue(CommandProperty, value); }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    /// <summary>I testi dentro un modello di controllo non arrivano agli screen reader: li legge come nome del riquadro.</summary>
    private sealed class Peer(EmptyState owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override string GetClassNameCore() => nameof(EmptyState);

        private bool HasAction => !string.IsNullOrEmpty(((EmptyState)Owner).Action);

        // Con un pulsante dentro è un gruppo, altrimenti un semplice testo.
        protected override AutomationControlType GetAutomationControlTypeCore() => HasAction ? AutomationControlType.Group : AutomationControlType.Text;

        // Senza azione il pulsante è nascosto, ma WPF lo elencherebbe comunque.
        protected override List<AutomationPeer>? GetChildrenCore() => HasAction ? base.GetChildrenCore() : null;

        protected override string GetNameCore()
        {
            if (base.GetNameCore() is { Length: > 0 } name) return name;
            var state = (EmptyState)Owner;
            return string.Join(". ", new[] { state.Title, state.Text }.Where(t => !string.IsNullOrEmpty(t)));
        }
    }
}

/// <summary>Campo di ricerca con suggerimento.</summary>
public sealed class SearchBox : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(SearchBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(SearchBox));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string? Placeholder { get => (string?)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    /// <summary>Porta il cursore nel campo e ne seleziona il testo.</summary>
    public void FocusText()
    {
        if (GetTemplateChild("Input") is not TextBox input) return;
        input.Focus();
        input.SelectAll();
    }
}

/// <summary>Campo per un numero, con virgola o punto decimale. Il testo resta come lo si scrive: un binding diretto leggerebbe "12,5" come 125.</summary>
public sealed class NumberBox : TextBox
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(NumberBox),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((NumberBox)d).ShowValue(force: false)));

    public NumberBox()
    {
        SetResourceReference(StyleProperty, typeof(TextBox));
        ShowValue(force: true);
    }

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    public static bool TryRead(string text, out double value) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out value)
        && double.IsFinite(value);

    protected override void OnTextChanged(TextChangedEventArgs e)
    {
        base.OnTextChanged(e);
        var valid = TryRead(Text, out var value);
        if (valid) SetCurrentValue(ValueProperty, value);
        if (GetBindingExpression(ValueProperty) is not { } binding) return;
        if (valid) Validation.ClearInvalid(binding);
        else Validation.MarkInvalid(binding, new ValidationError(new ExceptionValidationRule(), binding, "Scrivi un numero, per esempio 12,5.", null));
    }

    /// <summary>Uscendo dal campo si vede il numero davvero usato, anche se il testo non era valido.</summary>
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        ShowValue(force: true);
        GetBindingExpression(ValueProperty)?.UpdateSource();
    }

    private void ShowValue(bool force)
    {
        if (force || !TryRead(Text, out var shown) || shown != Value) Text = Value.ToString("0.######", CultureInfo.GetCultureInfo("it-IT"));
    }
}

/// <summary>Pulsante con la sola icona: l'etichetta diventa suggerimento e nome accessibile.</summary>
public sealed class IconButton : Button
{
    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(IconButton),
        new PropertyMetadata(null, (d, e) => ((IconButton)d).Content = e.NewValue));
    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(nameof(Label), typeof(string), typeof(IconButton),
        new PropertyMetadata(null, (d, e) =>
        {
            ((IconButton)d).ToolTip = e.NewValue;
            AutomationProperties.SetName(d, (string?)e.NewValue ?? "");
        }));

    // Lo stile del tema vale per Button: una classe derivata deve chiederlo.
    public IconButton()
    {
        SetResourceReference(StyleProperty, typeof(Button));
        FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        ToolTipService.SetShowOnDisabled(this, true);
    }

    public string? Glyph { get => (string?)GetValue(GlyphProperty); set => SetValue(GlyphProperty, value); }
    public string? Label { get => (string?)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }
}
