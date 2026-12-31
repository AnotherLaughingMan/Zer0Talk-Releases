using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace Zer0Talk.Controls.Markdown;

/// <summary>
/// Renders a RenderModel Document into Avalonia UI controls.
/// Creates fresh controls per render - never reuses visual elements.
/// </summary>
public sealed class MarkdownRenderer
{
    private static readonly FontFamily MonospaceFont = new("Consolas, Monaco, 'Courier New', monospace");

    /// <summary>
    /// Render a Document into an Avalonia Control.
    /// Returns a TextBlock for simple single-paragraph content,
    /// or a StackPanel for complex multi-block content.
    /// CRITICAL: Never throws - always returns a valid Control for safe rendering.
    /// </summary>
    public Control Render(Document document, double? fontSizeOverride = null)
    {
        if (document == null || document.Blocks == null || document.Blocks.Count == 0)
        {
            return new TextBlock { Text = string.Empty, FontSize = fontSizeOverride ?? 14 };
        }

        try
        {
            // Optimize for single paragraph - most common case in chat
            if (document.Blocks.Count == 1 && document.Blocks[0] is Paragraph paragraph)
            {
                try
                {
                    return RenderParagraphAsTextBlock(paragraph, fontSizeOverride);
                }
                catch (Exception paraEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[MarkdownRenderer] Single paragraph render failed: {paraEx.Message}");
                    return CreateErrorTextBlock("[Paragraph render error]");
                }
            }

            // Multi-block content - use StackPanel
            var container = new StackPanel
            {
                Spacing = 8,
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch
            };

            // Render each block defensively
            foreach (var block in document.Blocks)
            {
                try
                {
                    var control = RenderBlock(block, fontSizeOverride);
                    if (control != null)
                    {
                        container.Children.Add(control);
                    }
                }
                catch (Exception blockEx)
                {
                    // Single block failed - add error indicator, continue with others
                    System.Diagnostics.Debug.WriteLine($"[MarkdownRenderer] Block render failed: {blockEx.Message}");
                    try
                    {
                        container.Children.Add(CreateErrorTextBlock("[Block render error]"));
                    }
                    catch { }
                }
            }

            // Return container with whatever we successfully rendered
            return container.Children.Count switch
            {
                0 => CreateErrorTextBlock("[Empty render]"),
                _ => container
            };
        }
        catch (Exception topEx)
        {
            // Top-level rendering failure - return error indicator
            System.Diagnostics.Debug.WriteLine($"[MarkdownRenderer] Top-level render failed: {topEx.Message}");
            return CreateErrorTextBlock("[Render Error]");
        }
    }

    private static TextBlock CreateErrorTextBlock(string message)
    {
        return new TextBlock
        {
            Text = message,
            Foreground = Brushes.Orange,
            FontStyle = FontStyle.Italic,
            TextWrapping = TextWrapping.Wrap
        };
    }

    /// <summary>
    /// Render a block-level element.
    /// </summary>
    private Control? RenderBlock(BlockNode block, double? fontSizeOverride = null)
    {
        try
        {
            return block switch
            {
                Paragraph p => RenderParagraphAsTextBlock(p, fontSizeOverride),
                Heading h => RenderHeading(h),
                BlockQuote q => RenderBlockQuote(q),
                FencedCode c => RenderFencedCode(c),
                List l => RenderList(l),
                MarkdownTable table => RenderTable(table),
                ThematicBreak => RenderThematicBreak(),
                _ => null // Unsupported block types
            };
        }
        catch
        {
            return null; // Skip blocks that fail to render
        }
    }

    private TextBlock RenderParagraphAsTextBlock(Paragraph paragraph, double? fontSizeOverride = null)
    {
        var textBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        if (fontSizeOverride.HasValue)
        {
            textBlock.FontSize = fontSizeOverride.Value;
        }

        if (paragraph.Inlines != null)
        {
            foreach (var inline in paragraph.Inlines)
            {
                RenderInline(inline, textBlock.Inlines!);
            }
        }

        // Fallback if no inlines were added
        if (textBlock.Inlines!.Count == 0)
        {
            textBlock.Text = string.Empty;
        }

        // Wire spoiler toggle if the paragraph contains any spoiler runs.
        WireSpoilerToggle(textBlock, paragraph.Inlines);

        return textBlock;
    }

    /// <summary>
    /// If any SpoilerInline nodes are present, attach a PointerPressed handler on
    /// the TextBlock that toggles hidden/revealed state for every spoiler Run.
    /// </summary>
    private void WireSpoilerToggle(TextBlock textBlock, List<InlineNode>? inlines)
    {
        if (inlines == null || !ContainsSpoiler(inlines)) return;

        textBlock.Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand);

        var revealed = false;
        textBlock.PointerPressed += (_, e) =>
        {
            try
            {
                revealed = !revealed;
                textBlock.Inlines!.Clear();
                foreach (var inline in inlines)
                    RenderInlineWithReveal(inline, textBlock.Inlines!, revealed);
                e.Handled = true;
            }
            catch { }
        };
    }

    private void RenderInlineWithReveal(InlineNode inline, InlineCollection inlines, bool revealed)
    {
        if (inline is SpoilerInline spoiler && !string.IsNullOrEmpty(spoiler.Text))
        {
            var mask = new string('\u2588', spoiler.Text.Length);
            inlines.Add(new Run
            {
                Text = revealed ? spoiler.Text : mask,
                Foreground = revealed
                    ? new SolidColorBrush(Color.FromRgb(220, 220, 220))
                    : new SolidColorBrush(Colors.Black),
                Background = revealed
                    ? new SolidColorBrush(Color.FromArgb(60, 68, 68, 68))
                    : new SolidColorBrush(Colors.Black)
            });
            return;
        }
        RenderInline(inline, inlines);
    }

    private static bool ContainsSpoiler(List<InlineNode> inlines)
    {
        foreach (var n in inlines)
        {
            if (n is SpoilerInline) return true;
            if (n is Emphasis em && ContainsSpoiler(em.Inlines)) return true;
        }
        return false;
    }

    private TextBlock RenderHeading(Heading heading)
    {
        var textBlock = new TextBlock
        {
            FontWeight = FontWeight.Bold,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 16, 0, 8)
        };

        // Set font size based on heading level
        textBlock.FontSize = heading.Level switch
        {
            1 => 24,
            2 => 20,
            3 => 18,
            4 => 16,
            5 => 14,
            6 => 12,
            _ => 14
        };

        if (heading.Inlines != null)
        {
            foreach (var inline in heading.Inlines)
            {
                RenderInline(inline, textBlock.Inlines!);
            }
        }

        return textBlock;
    }

    private Border RenderBlockQuote(BlockQuote quote)
    {
        try
        {
            var border = new Border
            {
                BorderThickness = new Thickness(4, 0, 0, 0),
                Padding = new Thickness(12, 8),
                Margin = new Thickness(0, 8),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                // CRITICAL: Force unique instance with name to prevent Avalonia caching
                Name = $"Quote_{Guid.NewGuid().ToString("N").Substring(0, 8)}"
            };
            border.Classes.Add("markdown-quote");

            var container = new StackPanel
            {
                Spacing = 4,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                // CRITICAL: Force unique instance
                Name = $"QuoteContainer_{Guid.NewGuid().ToString("N").Substring(0, 8)}"
            };

            if (quote.Blocks != null)
            {
                foreach (var block in quote.Blocks)
                {
                    try
                    {
                        var control = RenderBlock(block);
                        if (control != null)
                        {
                            container.Children.Add(control);
                        }
                    }
                    catch (Exception blockEx)
                    {
                        System.Diagnostics.Debug.WriteLine($"[MarkdownRenderer] Quote block render failed: {blockEx.Message}");
                        // Add error indicator but continue
                        try
                        {
                            container.Children.Add(CreateErrorTextBlock("[Quote block error]"));
                        }
                        catch { }
                    }
                }
            }

            border.Child = container;
            return border;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MarkdownRenderer] BlockQuote render failed: {ex.Message}");
            // Return a border with error text instead of bare TextBlock
            return new Border
            {
                Child = CreateErrorTextBlock("[Blockquote error]"),
                Padding = new Thickness(12, 8),
                Margin = new Thickness(0, 8)
            };
        }
    }

    private Border RenderFencedCode(FencedCode code)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        border.Classes.Add("markdown-code-block");

        var textBlock = new TextBlock
        {
            Text = code.Code ?? string.Empty,
            FontFamily = MonospaceFont,
            TextWrapping = TextWrapping.NoWrap,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Top
        };
        textBlock.Classes.Add("markdown-code-text");

        // Add language label if present
        if (!string.IsNullOrWhiteSpace(code.Language))
        {
            var languageLabel = new TextBlock
            {
                Text = code.Language,
                FontFamily = MonospaceFont,
                FontSize = 11,
                Margin = new Thickness(0, 0, 0, 4)
            };
            languageLabel.Classes.Add("markdown-code-language");

            var stack = new StackPanel { Spacing = 4 };
            stack.Children.Add(languageLabel);
            stack.Children.Add(textBlock);
            border.Child = stack;
        }
        else
        {
            border.Child = textBlock;
        }

        return border;
    }

    private Control RenderTable(MarkdownTable table)
    {
        var columnCount = 0;
        foreach (var row in table.Rows)
        {
            columnCount = Math.Max(columnCount, row.Cells.Count);
        }

        if (columnCount == 0)
        {
            return new TextBlock { Text = string.Empty };
        }

        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        for (var column = 0; column < columnCount; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(1, GridUnitType.Star)));
        }

        for (var rowIndex = 0; rowIndex < table.Rows.Count; rowIndex++)
        {
            var row = table.Rows[rowIndex];
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

            for (var column = 0; column < columnCount; column++)
            {
                var textBlock = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    FontWeight = row.IsHeader ? FontWeight.SemiBold : FontWeight.Normal
                };

                if (column < row.Cells.Count)
                {
                    foreach (var inline in row.Cells[column].Inlines)
                    {
                        RenderInline(inline, textBlock.Inlines!);
                    }
                }

                var cellBorder = new Border
                {
                    Padding = new Thickness(8, 5),
                    BorderThickness = new Thickness(1),
                    Child = textBlock
                };
                cellBorder.Classes.Add("markdown-table-cell");
                if (row.IsHeader)
                {
                    cellBorder.Classes.Add("markdown-table-header");
                }

                Grid.SetRow(cellBorder, rowIndex);
                Grid.SetColumn(cellBorder, column);
                grid.Children.Add(cellBorder);
            }
        }

        return grid;
    }

    private static Border RenderThematicBreak()
    {
        var rule = new Border
        {
            Height = 1,
            Margin = new Thickness(0, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        rule.Classes.Add("markdown-thematic-break");
        return rule;
    }

    private StackPanel RenderList(List list)
    {
        var container = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(0, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        if (list.Items != null)
        {
            for (int i = 0; i < list.Items.Count; i++)
            {
                var item = list.Items[i];
                var itemControl = RenderListItem(item, list.IsOrdered, i + 1);
                if (itemControl != null)
                {
                    container.Children.Add(itemControl);
                }
            }
        }

        return container;
    }

    private StackPanel? RenderListItem(ListItem item, bool isOrdered, int index)
    {
        var itemContainer = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        // Add bullet or number
        var bullet = new TextBlock
        {
            Text = isOrdered ? $"{index}." : "•",
            VerticalAlignment = VerticalAlignment.Top,
            MinWidth = 20
        };

        var content = new StackPanel
        {
            Spacing = 4,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };

        if (item.Blocks != null)
        {
            foreach (var block in item.Blocks)
            {
                var control = RenderBlock(block);
                if (control != null)
                {
                    content.Children.Add(control);
                }
            }
        }

        itemContainer.Children.Add(bullet);
        itemContainer.Children.Add(content);

        return itemContainer;
    }

    /// <summary>
    /// Render an inline element into a collection of Avalonia Inlines.
    /// </summary>
    private void RenderInline(InlineNode inline, InlineCollection inlines)
    {
        try
        {
            switch (inline)
            {
                case TextInline text:
                    if (!string.IsNullOrEmpty(text.Text))
                    {
                        inlines.Add(new Run { Text = text.Text });
                    }
                    break;

                case Emphasis emphasis:
                    var emphasisInline = RenderEmphasis(emphasis);
                    if (emphasisInline != null)
                    {
                        inlines.Add(emphasisInline);
                    }
                    break;

                case InlineCode code:
                    if (!string.IsNullOrEmpty(code.Code))
                    {
                        inlines.Add(new Run
                        {
                            Text = code.Code,
                            FontFamily = MonospaceFont
                        });
                    }
                    break;

                case Link link:
                    var linkInline = RenderLink(link);
                    if (linkInline != null)
                    {
                        inlines.Add(linkInline);
                    }
                    break;

                case SpoilerInline spoiler:
                    if (!string.IsNullOrEmpty(spoiler.Text))
                    {
                        var hiddenMask = new string('\u2588', spoiler.Text.Length);
                        inlines.Add(new Run
                        {
                            Text = hiddenMask,
                            Foreground = new SolidColorBrush(Colors.Black),
                            Background = new SolidColorBrush(Colors.Black)
                        });
                    }
                    break;
            }
        }
        catch
        {
            // Skip inlines that fail to render
        }
    }

    private Avalonia.Controls.Documents.Inline? RenderEmphasis(Emphasis emphasis)
    {
        if (emphasis.Inlines == null || emphasis.Inlines.Count == 0)
        {
            return null;
        }

        try
        {
            // Create a Span to hold nested inlines with formatting
            var span = new Span();

            // Apply style based on emphasis type
            switch (emphasis.Style?.ToLowerInvariant())
            {
                case "bold":
                    span.FontWeight = FontWeight.Bold;
                    break;
                case "italic":
                    span.FontStyle = FontStyle.Italic;
                    break;
                case "strikethrough":
                    span.TextDecorations = TextDecorations.Strikethrough;
                    break;
                case "underline":
                    span.TextDecorations = TextDecorations.Underline;
                    break;
            }

            // Add child inlines
            foreach (var child in emphasis.Inlines)
            {
                RenderInline(child, span.Inlines!);
            }

            return span;
        }
        catch
        {
            return null;
        }
    }

    private Avalonia.Controls.Documents.Inline? RenderLink(Link link)
    {
        if (link.Inlines == null || link.Inlines.Count == 0)
        {
            return null;
        }

        try
        {
            // P2P Safety: Don't make links clickable, just style them
            var span = new Span
            {
                TextDecorations = TextDecorations.Underline
            };

            // Add link text
            foreach (var child in link.Inlines)
            {
                RenderInline(child, span.Inlines!);
            }

            // Append URL in parentheses if present
            if (!string.IsNullOrWhiteSpace(link.Url))
            {
                span.Inlines!.Add(new Run
                {
                    Text = $" ({link.Url})",
                    FontSize = 12
                });
            }

            return span;
        }
        catch
        {
            return null;
        }
    }
}
