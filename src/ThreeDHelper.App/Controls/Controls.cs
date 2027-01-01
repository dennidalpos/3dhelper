using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
}

/// <summary>Campo di ricerca con suggerimento.</summary>
public sealed class SearchBox : Control
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(SearchBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(SearchBox));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string? Placeholder { get => (string?)GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }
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
