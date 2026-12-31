using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Zer0Talk.Controls.Markdown;

public sealed class MarkdownMessageView : ContentControl
{
    private static readonly MarkdownParser Parser = new();
    private static readonly MarkdownRenderer Renderer = new();

    public MarkdownMessageView()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
    }

    public static readonly StyledProperty<string> MarkdownProperty =
        AvaloniaProperty.Register<MarkdownMessageView, string>(nameof(Markdown), string.Empty);

    public static readonly StyledProperty<bool> IsEmojiOnlyProperty =
        AvaloniaProperty.Register<MarkdownMessageView, bool>(nameof(IsEmojiOnly));

    public string Markdown
    {
        get => GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    public bool IsEmojiOnly
    {
        get => GetValue(IsEmojiOnlyProperty);
        set => SetValue(IsEmojiOnlyProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == MarkdownProperty || change.Property == IsEmojiOnlyProperty)
        {
            RenderMarkdown();
        }
    }

    private void RenderMarkdown()
    {
        var source = Markdown ?? string.Empty;
        try
        {
            var document = Parser.Parse(source);
            Content = document is null
                ? CreatePlainTextFallback(source)
                : Renderer.Render(document, IsEmojiOnly ? 72 : 16);
        }
        catch
        {
            Content = CreatePlainTextFallback(source);
        }
    }

    private TextBlock CreatePlainTextFallback(string source) => new()
    {
        Text = source,
        TextWrapping = TextWrapping.Wrap,
        FontSize = IsEmojiOnly ? 72 : 16
    };
}