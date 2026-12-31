using System;
using System.Collections.Generic;
using System.Linq;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Zer0Talk.Controls.Markdown;

/// <summary>
/// Converts Markdown text into a safe, serializable RenderModel.
/// Uses Markdig for parsing, then maps blocks/inlines to local render model types.
/// </summary>
public sealed class MarkdownParser
{
    private readonly MarkdownPipeline _pipeline;

    public MarkdownParser()
    {
        // Keep the pipeline small and predictable. HTML stays disabled.
        _pipeline = new MarkdownPipelineBuilder()
            .UseEmphasisExtras()      // Bold, italic, strikethrough
            .UsePipeTables()           // Table support
            .UseAutoLinks()            // Auto-detect URLs
            .DisableHtml()             // Security: no HTML injection
            .Build();
    }

    /// <summary>
    /// Parses markdown text into a RenderModel document.
    /// Returns null on hard failure; callers can fall back to plain text rendering.
    /// </summary>
    public Document? Parse(string markdownText)
    {
        if (string.IsNullOrWhiteSpace(markdownText))
        {
            return new Document { Blocks = new List<BlockNode>() };
        }

        try
        {
            // Parse with Markdig inside a local guard.
            MarkdownDocument? markdigDoc = null;
            try
            {
                markdigDoc = Markdig.Markdown.Parse(markdownText, _pipeline);
            }
            catch (Exception markdigEx)
            {
                // Markdig failed here; log and let caller fall back.
                System.Diagnostics.Debug.WriteLine($"[MarkdownParser] Markdig.Parse failed: {markdigEx.Message}");
                return null;
            }

            if (markdigDoc == null)
            {
                return null;
            }

            // Convert each block independently so one bad block does not kill the document.
            var blocks = new List<BlockNode>();
            try
            {
                foreach (var block in markdigDoc)
                {
                    try
                    {
                        var renderBlock = ConvertBlock(block);
                        if (renderBlock != null)
                        {
                            blocks.Add(renderBlock);
                        }
                    }
                    catch (Exception blockEx)
                    {
                        // One block failed; keep going with the rest.
                        System.Diagnostics.Debug.WriteLine($"[MarkdownParser] Block conversion failed: {blockEx.Message}");
                        // Add a small placeholder so layout remains stable.
                        try
                        {
                            blocks.Add(new Paragraph 
                            { 
                                Inlines = new List<InlineNode> 
                                { 
                                    new TextInline { Text = "[Block render error]" } 
                                } 
                            });
                        }
                        catch { }
                    }
                }
            }
            catch (Exception iterEx)
            {
                // Iteration failed; return whatever was collected.
                System.Diagnostics.Debug.WriteLine($"[MarkdownParser] Block iteration failed: {iterEx.Message}");
            }

            // Always return a document, even if it's empty.
            return new Document { Blocks = blocks };
        }
        catch (Exception topEx)
        {
            // Top-level parser failure.
            System.Diagnostics.Debug.WriteLine($"[MarkdownParser] Top-level parse failed: {topEx.Message}");
            return null;
        }
    }

    /// <summary>
    /// Convert a Markdig Block to a RenderModel BlockNode.
    /// </summary>
    private BlockNode? ConvertBlock(Block block)
    {
        try
        {
            return block switch
            {
                ParagraphBlock paragraph => ConvertParagraph(paragraph),
                HeadingBlock heading => ConvertHeading(heading),
                QuoteBlock quote => ConvertBlockQuote(quote),
                CodeBlock code => ConvertCodeBlock(code),
                ListBlock list => ConvertList(list),
                Markdig.Extensions.Tables.Table table => ConvertTable(table),
                ThematicBreakBlock => new ThematicBreak(),
                _ => null // Unsupported block types are skipped
            };
        }
        catch
        {
            // Skip blocks that fail to convert
            return null;
        }
    }

    private Paragraph ConvertParagraph(ParagraphBlock paragraph)
    {
        var inlines = new List<InlineNode>();
        
        if (paragraph.Inline != null)
        {
            foreach (var inline in paragraph.Inline)
            {
                ConvertInline(inline, inlines);
            }
        }

        return new Paragraph { Inlines = inlines };
    }

    private Heading ConvertHeading(HeadingBlock heading)
    {
        var inlines = new List<InlineNode>();
        
        if (heading.Inline != null)
        {
            foreach (var inline in heading.Inline)
            {
                ConvertInline(inline, inlines);
            }
        }

        // Clamp level to valid range (1-6)
        var level = Math.Clamp(heading.Level, 1, 6);

        return new Heading 
        { 
            Level = level,
            Inlines = inlines 
        };
    }

    private BlockQuote ConvertBlockQuote(QuoteBlock quote)
    {
        var blocks = new List<BlockNode>();
        
        try
        {
            foreach (var block in quote)
            {
                try
                {
                    var renderBlock = ConvertBlock(block);
                    if (renderBlock != null)
                    {
                        blocks.Add(renderBlock);
                    }
                }
                catch (Exception blockEx)
                {
                    System.Diagnostics.Debug.WriteLine($"[MarkdownParser] Quote block conversion failed: {blockEx.Message}");
                    // Skip problematic block in quote
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[MarkdownParser] BlockQuote conversion failed: {ex.Message}");
        }

        return new BlockQuote { Blocks = blocks };
    }

    private FencedCode? ConvertCodeBlock(CodeBlock codeBlock)
    {
        // Extract code text from lines
        var codeText = string.Empty;
        if (codeBlock.Lines.Lines != null)
        {
            codeText = string.Join("\n", codeBlock.Lines.Lines.Select(line => line.Slice.ToString()));
        }

        // Don't create empty code blocks
        if (string.IsNullOrWhiteSpace(codeText))
        {
            return null;
        }

        // Get language identifier if it's a fenced code block
        string? language = null;
        if (codeBlock is FencedCodeBlock fenced && !string.IsNullOrWhiteSpace(fenced.Info))
        {
            language = fenced.Info.Trim();
        }

        return new FencedCode 
        { 
            Language = language,
            Code = codeText 
        };
    }

    private List? ConvertList(ListBlock list)
    {
        var items = new List<ListItem>();

        foreach (var item in list)
        {
            if (item is ListItemBlock listItem)
            {
                var blocks = new List<BlockNode>();
                
                foreach (var block in listItem)
                {
                    var renderBlock = ConvertBlock(block);
                    if (renderBlock != null)
                    {
                        blocks.Add(renderBlock);
                    }
                }

                items.Add(new ListItem { Blocks = blocks });
            }
        }

        return new List 
        { 
            IsOrdered = list.IsOrdered,
            Items = items 
        };
    }

    private MarkdownTable ConvertTable(Markdig.Extensions.Tables.Table table)
    {
        var rows = new List<MarkdownTableRow>();
        foreach (var rowBlock in table)
        {
            if (rowBlock is not Markdig.Extensions.Tables.TableRow row)
            {
                continue;
            }

            var cells = new List<MarkdownTableCell>();
            foreach (var cellBlock in row)
            {
                if (cellBlock is not Markdig.Extensions.Tables.TableCell cell)
                {
                    continue;
                }

                var inlines = new List<InlineNode>();
                foreach (var cellChild in cell)
                {
                    if (cellChild is ParagraphBlock paragraph && paragraph.Inline != null)
                    {
                        foreach (var inline in paragraph.Inline)
                        {
                            ConvertInline(inline, inlines);
                        }
                    }
                }

                cells.Add(new MarkdownTableCell { Inlines = inlines });
            }

            rows.Add(new MarkdownTableRow { IsHeader = row.IsHeader, Cells = cells });
        }

        return new MarkdownTable { Rows = rows };
    }

    /// <summary>
    /// Convert a Markdig Inline to RenderModel InlineNodes.
    /// May add zero, one, or multiple inlines to the list.
    /// </summary>
    private void ConvertInline(Markdig.Syntax.Inlines.Inline inline, List<InlineNode> inlines)
    {
        try
        {
            switch (inline)
            {
                case LiteralInline literal:
                    var text = literal.Content.ToString();
                    if (!string.IsNullOrEmpty(text))
                    {
                        foreach (var segment in Zer0Talk.Utilities.SpoilerTokenizer.Tokenize(text))
                        {
                            if (segment.IsSpoiler)
                                inlines.Add(new SpoilerInline { Text = segment.Text });
                            else if (!string.IsNullOrEmpty(segment.Text))
                                inlines.Add(new TextInline { Text = segment.Text });
                        }
                    }
                    break;

                case LineBreakInline:
                    // Represent line breaks as newline text
                    inlines.Add(new TextInline { Text = "\n" });
                    break;

                case EmphasisInline emphasis:
                    var emphasisNode = ConvertEmphasis(emphasis);
                    if (emphasisNode != null)
                    {
                        inlines.Add(emphasisNode);
                    }
                    break;

                case CodeInline code:
                    if (!string.IsNullOrEmpty(code.Content))
                    {
                        inlines.Add(new InlineCode { Code = code.Content });
                    }
                    break;

                case LinkInline link:
                    var linkNode = ConvertLink(link);
                    if (linkNode != null)
                    {
                        inlines.Add(linkNode);
                    }
                    break;

                case AutolinkInline autolink:
                    // Convert autolinks to plain links
                    if (!string.IsNullOrEmpty(autolink.Url))
                    {
                        inlines.Add(new Link 
                        { 
                            Url = autolink.Url,
                            Title = null,
                            Inlines = new List<InlineNode> 
                            { 
                                new TextInline { Text = autolink.Url } 
                            }
                        });
                    }
                    break;


                case ContainerInline container:
                    // Process nested inlines recursively
                    foreach (var child in container)
                    {
                        ConvertInline(child, inlines);
                    }
                    break;

                // Skip other inline types (they'll be handled by fallback or ignored)
            }
        }
        catch
        {
            // Skip inlines that fail to convert
        }
    }

    private Emphasis? ConvertEmphasis(EmphasisInline emphasis)
    {
        // Collect child inlines
        var childInlines = new List<InlineNode>();
        foreach (var child in emphasis)
        {
            ConvertInline(child, childInlines);
        }

        // Don't create empty emphasis nodes
        if (childInlines.Count == 0)
        {
            return null;
        }

        // Determine emphasis style from delimiter
        string style = "italic"; // default
        
        if (emphasis.DelimiterChar == '*' || emphasis.DelimiterChar == '_')
        {
            if (emphasis.DelimiterCount == 2)
            {
                style = "bold";
            }
            else if (emphasis.DelimiterCount == 1)
            {
                style = "italic";
            }
        }
        else if (emphasis.DelimiterChar == '~' && emphasis.DelimiterCount == 2)
        {
            style = "strikethrough";
        }
        else if (emphasis.DelimiterChar == '+' && emphasis.DelimiterCount == 2)
        {
            style = "underline";
        }

        return new Emphasis 
        { 
            Style = style,
            Inlines = childInlines 
        };
    }

    private Link? ConvertLink(LinkInline link)
    {
        // Collect link text from child inlines
        var childInlines = new List<InlineNode>();
        foreach (var child in link)
        {
            ConvertInline(child, childInlines);
        }

        // If no link text, use URL as text
        if (childInlines.Count == 0 && !string.IsNullOrEmpty(link.Url))
        {
            childInlines.Add(new TextInline { Text = link.Url });
        }

        // Skip empty links
        if (string.IsNullOrEmpty(link.Url) && childInlines.Count == 0)
        {
            return null;
        }

        // Product policy: no image rendering. Images render as 🖼️ links (no file/attachment transfers).
        if (link.IsImage)
        {
            // Prepend image indicator
            childInlines.Insert(0, new TextInline { Text = "🖼️ " });
        }

        return new Link 
        { 
            Url = link.Url ?? string.Empty,
            Title = link.Title,
            Inlines = childInlines 
        };
    }

    /// <summary>
    /// Helper to extract plain text from Markdig inlines (for debugging/fallback).
    /// </summary>
    private static string ExtractText(ContainerInline container)
    {
        var parts = new List<string>();
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    parts.Add(literal.Content.ToString());
                    break;
                case CodeInline code:
                    parts.Add(code.Content);
                    break;
                case LineBreakInline:
                    parts.Add("\n");
                    break;
                case ContainerInline nested:
                    parts.Add(ExtractText(nested));
                    break;
            }
        }
        return string.Join("", parts);
    }
}
