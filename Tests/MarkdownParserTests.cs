using System;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Zer0Talk.Controls.Markdown;
using Xunit;

namespace Zer0Talk.Tests;

public sealed class MarkdownParserTests
{
    private readonly MarkdownParser _parser = new();

    [Fact]
    public void Parse_MapsSupportedMessageBlocks()
    {
        const string source = "## Heading\n\nA **bold** and ~~struck~~ phrase.\n\n> quoted text\n\n```csharp\nvar value = 1;\n```\n\n- first\n- second";

        var document = Assert.IsType<Document>(_parser.Parse(source));

        Assert.Collection(document.Blocks,
            block => Assert.IsType<Heading>(block),
            block => Assert.IsType<Paragraph>(block),
            block => Assert.IsType<BlockQuote>(block),
            block => Assert.IsType<FencedCode>(block),
            block => Assert.IsType<Zer0Talk.Controls.Markdown.List>(block));

        var paragraph = Assert.IsType<Paragraph>(document.Blocks[1]);
        Assert.Contains(paragraph.Inlines, inline => inline is Emphasis { Style: "bold" });
        Assert.Contains(paragraph.Inlines, inline => inline is Emphasis { Style: "strikethrough" });

        var code = Assert.IsType<FencedCode>(document.Blocks[3]);
        Assert.Equal("csharp", code.Language);
        Assert.Contains("var value = 1;", code.Code);
    }

    [Fact]
    public void Parse_DisablesRawHtml()
    {
        const string source = "<script>alert(1)</script>";

        var document = Assert.IsType<Document>(_parser.Parse(source));
        var paragraph = Assert.IsType<Paragraph>(Assert.Single(document.Blocks));

        Assert.Contains(paragraph.Inlines, inline =>
            inline is TextInline text && text.Text.Contains(source, StringComparison.Ordinal));
    }

    [Fact]
    public void Parse_MapsPipeTables()
    {
        const string source = "| Name | Value |\n| --- | --- |\n| alpha | **one** |\n| beta | two |";

        var document = Assert.IsType<Document>(_parser.Parse(source));
        var table = Assert.IsType<MarkdownTable>(Assert.Single(document.Blocks));

        Assert.Equal(3, table.Rows.Count);
        Assert.True(table.Rows[0].IsHeader);
        Assert.Equal(2, table.Rows[0].Cells.Count);
        Assert.Contains(table.Rows[1].Cells[1].Inlines, inline => inline is Emphasis { Style: "bold" });
    }

    [Fact]
    public void Parse_MapsThematicBreaks()
    {
        var document = Assert.IsType<Document>(_parser.Parse("---"));

        Assert.IsType<ThematicBreak>(Assert.Single(document.Blocks));
    }

    [Fact]
    public void MessageView_RendersAndRefreshesBoundMarkdown()
    {
        var view = new MarkdownMessageView { Markdown = "**bold**" };

        Assert.Equal(HorizontalAlignment.Stretch, view.HorizontalContentAlignment);
        var firstRender = Assert.IsType<TextBlock>(view.Content);
        var emphasis = Assert.IsType<Span>(Assert.Single(firstRender.Inlines!));
        Assert.Equal(FontWeight.Bold, emphasis.FontWeight);

        view.Markdown = "updated";

        var updatedRender = Assert.IsType<TextBlock>(view.Content);
        var textRun = Assert.IsType<Run>(Assert.Single(updatedRender.Inlines!));
        Assert.Equal("updated", textRun.Text);
    }

    [Fact]
    public void MessageView_KeepsSingleBlockInsideItsContainer()
    {
        var view = new MarkdownMessageView { Markdown = "# Header" };

        var container = Assert.IsType<StackPanel>(view.Content);
        Assert.IsType<TextBlock>(Assert.Single(container.Children));
    }

    [Fact]
    public void MessageView_PreservesMarkdownAndLargeEmojiAcrossParagraphs()
    {
        var view = new MarkdownMessageView { Markdown = "😀\n\n❤️", IsEmojiOnly = true };

        var emojiParagraphs = Assert.IsType<StackPanel>(view.Content);
        Assert.Collection(emojiParagraphs.Children,
            first => Assert.Equal(72, Assert.IsType<TextBlock>(first).FontSize),
            second => Assert.Equal(72, Assert.IsType<TextBlock>(second).FontSize));

        view.Markdown = "**bold**";
        view.IsEmojiOnly = false;

        var markdown = Assert.IsType<TextBlock>(view.Content);
        Assert.Equal(16, markdown.FontSize);
        Assert.Equal(FontWeight.Bold, Assert.IsType<Span>(Assert.Single(markdown.Inlines!)).FontWeight);
    }
}