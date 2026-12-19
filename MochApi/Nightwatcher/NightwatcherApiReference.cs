using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace MochApi.Nightwatcher;

/// <summary>
/// Single source for the hidden control page's API Reference: loads the repository-root
/// AGENTS.md (embedded into the assembly at build time) and renders the small Markdown
/// subset it uses to HTML. There is no hand-maintained copy of the reference in ControlPage.html.
/// </summary>
public static class NightwatcherApiReference
{
    public const string EmbeddedResourceName = "MochApi.Agents.md";
    public const string PageMarker = "<!-- API_REFERENCE -->";

    private static readonly Regex HeadingPattern = new(@"^(#{1,6})\s+(.+?)\s*$", RegexOptions.Compiled);
    private static readonly Regex HorizontalRulePattern = new(@"^\s{0,3}([-*_])(?:\s*\1){2,}\s*$", RegexOptions.Compiled);
    private static readonly Regex UnorderedItemPattern = new(@"^\s{0,3}[-*+]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex OrderedItemPattern = new(@"^\s{0,3}\d+[.)]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex TableSeparatorCellPattern = new(@"^:?-{2,}:?$", RegexOptions.Compiled);
    private static readonly Regex CodeSpanPattern = new(@"`([^`]+)`", RegexOptions.Compiled);
    private static readonly Regex BoldPattern = new(@"\*\*([^*]+)\*\*", RegexOptions.Compiled);
    private static readonly Regex LinkPattern = new(@"\[([^\]]+)\]\((https?://[^)\s]+)\)", RegexOptions.Compiled);

    private static readonly Lazy<string> MarkdownLazy = new(LoadMarkdown);
    private static readonly Lazy<string> HtmlLazy = new(() => RenderMarkdown(MarkdownLazy.Value));

    /// <summary>Raw AGENTS.md text embedded into the assembly at build time.</summary>
    public static string Markdown => MarkdownLazy.Value;

    /// <summary>Embedded AGENTS.md rendered as an HTML fragment.</summary>
    public static string RenderHtml() => HtmlLazy.Value;

    /// <summary>Injects the rendered AGENTS.md reference at the placeholder in the control page.</summary>
    public static string RenderPage(string pageHtml)
    {
        if (!pageHtml.Contains(PageMarker, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"Control page is missing the {PageMarker} placeholder.");
        }

        return pageHtml.Replace(PageMarker, RenderHtml(), StringComparison.Ordinal);
    }

    /// <summary>Converts the Markdown subset used by AGENTS.md to escaped HTML.</summary>
    public static string RenderMarkdown(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var output = new StringBuilder();
        var i = 0;

        while (i < lines.Length)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line))
            {
                i++;
                continue;
            }

            if (TryOpenFence(line, out var language, out var fence))
            {
                i++;
                var code = new List<string>();
                while (i < lines.Length && !IsClosingFence(lines[i], fence))
                {
                    code.Add(lines[i]);
                    i++;
                }

                if (i < lines.Length)
                {
                    i++;
                }

                output.Append("<pre><code");
                if (!string.IsNullOrWhiteSpace(language))
                {
                    output.Append(" class=\"language-").Append(WebUtility.HtmlEncode(language)).Append('"');
                }

                output.Append('>')
                    .Append(WebUtility.HtmlEncode(string.Join("\n", code)))
                    .Append("</code></pre>\n");
                continue;
            }

            var heading = HeadingPattern.Match(line);
            if (heading.Success)
            {
                var level = heading.Groups[1].Value.Length;
                output.Append("<h").Append(level).Append('>')
                    .Append(Inline(heading.Groups[2].Value))
                    .Append("</h").Append(level).Append(">\n");
                i++;
                continue;
            }

            if (HorizontalRulePattern.IsMatch(line))
            {
                output.Append("<hr>\n");
                i++;
                continue;
            }

            if (i + 1 < lines.Length &&
                line.Contains('|') &&
                IsTableSeparator(lines[i + 1]))
            {
                var header = SplitTableRow(line);
                i += 2;
                var rows = new List<string[]>();
                while (i < lines.Length && !string.IsNullOrWhiteSpace(lines[i]) && lines[i].Contains('|'))
                {
                    rows.Add(SplitTableRow(lines[i]));
                    i++;
                }

                output.Append("<div class=\"table-wrap\"><table class=\"ref-table\"><thead><tr>");
                foreach (var cell in header)
                {
                    output.Append("<th>").Append(Inline(cell)).Append("</th>");
                }

                output.Append("</tr></thead><tbody>");
                foreach (var row in rows)
                {
                    output.Append("<tr>");
                    for (var c = 0; c < header.Length; c++)
                    {
                        output.Append("<td>")
                            .Append(Inline(c < row.Length ? row[c] : string.Empty))
                            .Append("</td>");
                    }

                    output.Append("</tr>");
                }

                output.Append("</tbody></table></div>\n");
                continue;
            }

            if (IsBlockquote(line))
            {
                var quote = new List<string>();
                while (i < lines.Length && IsBlockquote(lines[i]))
                {
                    var content = lines[i].TrimStart()[2..];
                    quote.Add(content.Trim());
                    i++;
                }

                output.Append("<blockquote><p>")
                    .Append(Inline(string.Join(" ", quote)))
                    .Append("</p></blockquote>\n");
                continue;
            }

            if (UnorderedItemPattern.IsMatch(line))
            {
                output.Append("<ul>\n");
                while (i < lines.Length)
                {
                    var item = UnorderedItemPattern.Match(lines[i]);
                    if (!item.Success)
                    {
                        break;
                    }

                    output.Append("<li>").Append(Inline(item.Groups[1].Value)).Append("</li>\n");
                    i++;
                }

                output.Append("</ul>\n");
                continue;
            }

            if (OrderedItemPattern.IsMatch(line))
            {
                output.Append("<ol>\n");
                while (i < lines.Length)
                {
                    var item = OrderedItemPattern.Match(lines[i]);
                    if (!item.Success)
                    {
                        break;
                    }

                    output.Append("<li>").Append(Inline(item.Groups[1].Value)).Append("</li>\n");
                    i++;
                }

                output.Append("</ol>\n");
                continue;
            }

            var paragraph = new List<string> { line.Trim() };
            i++;
            while (i < lines.Length && !string.IsNullOrWhiteSpace(lines[i]) && !StartsBlock(lines, i))
            {
                paragraph.Add(lines[i].Trim());
                i++;
            }

            output.Append("<p>").Append(Inline(string.Join(" ", paragraph))).Append("</p>\n");
        }

        return output.ToString();
    }

    private static string LoadMarkdown()
    {
        var assembly = typeof(NightwatcherApiReference).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{EmbeddedResourceName}' was not found in {assembly.GetName().Name}.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd().Replace("\r\n", "\n").Replace('\r', '\n').Trim() + "\n";
    }

    private static bool StartsBlock(string[] lines, int index)
    {
        var line = lines[index];
        if (TryOpenFence(line, out _, out _) ||
            HeadingPattern.IsMatch(line) ||
            HorizontalRulePattern.IsMatch(line) ||
            IsBlockquote(line) ||
            UnorderedItemPattern.IsMatch(line) ||
            OrderedItemPattern.IsMatch(line))
        {
            return true;
        }

        return index + 1 < lines.Length && line.Contains('|') && IsTableSeparator(lines[index + 1]);
    }

    private static bool TryOpenFence(string line, out string language, out string fence)
    {
        var trimmed = line.TrimStart();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            fence = "```";
            language = trimmed[3..].Trim();
            return true;
        }

        if (trimmed.StartsWith("~~~", StringComparison.Ordinal))
        {
            fence = "~~~";
            language = trimmed[3..].Trim();
            return true;
        }

        language = string.Empty;
        fence = string.Empty;
        return false;
    }

    private static bool IsClosingFence(string line, string fence)
    {
        return line.TrimStart().StartsWith(fence, StringComparison.Ordinal);
    }

    private static bool IsBlockquote(string line)
    {
        return line.TrimStart().StartsWith(">", StringComparison.Ordinal);
    }

    private static bool IsTableSeparator(string line)
    {
        if (!line.Contains('|'))
        {
            return false;
        }

        var cells = SplitTableRow(line);
        return cells.Length > 0 && cells.All(cell => TableSeparatorCellPattern.IsMatch(cell));
    }

    private static string[] SplitTableRow(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|'))
        {
            trimmed = trimmed[1..];
        }

        if (trimmed.EndsWith('|'))
        {
            trimmed = trimmed[..^1];
        }

        var cells = new List<string>();
        var current = new StringBuilder();
        for (var i = 0; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];
            if (ch == '\\' && i + 1 < trimmed.Length && trimmed[i + 1] == '|')
            {
                current.Append('|');
                i++;
                continue;
            }

            if (ch == '|')
            {
                cells.Add(current.ToString().Trim());
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        cells.Add(current.ToString().Trim());
        return cells.ToArray();
    }

    private static string Inline(string text)
    {
        var escaped = WebUtility.HtmlEncode(text);

        var codeTokens = new List<string>();
        escaped = CodeSpanPattern.Replace(escaped, match =>
        {
            var index = codeTokens.Count;
            codeTokens.Add("<code>" + match.Groups[1].Value + "</code>");
            return $"\u0001{index}\u0002";
        });

        escaped = BoldPattern.Replace(escaped, "<strong>$1</strong>");
        escaped = LinkPattern.Replace(escaped, "<a href=\"$2\" target=\"_blank\" rel=\"noopener noreferrer\">$1</a>");

        for (var i = 0; i < codeTokens.Count; i++)
        {
            escaped = escaped.Replace($"\u0001{i}\u0002", codeTokens[i], StringComparison.Ordinal);
        }

        return escaped;
    }
}
