using System.Text.RegularExpressions;

namespace GanjoorPdfToGdb.Wordpress;

/// <summary>One printed line (a hemistich in two-column forms) of a post.</summary>
internal sealed record WpLine(string Text, bool Band, bool Centered, int Indent);

internal sealed class WpGroup
{
    public List<WpLine> Lines { get; } = new();
    public bool Band => Lines.Count > 0 && Lines[0].Band;
}

internal sealed class ParsedPost
{
    public List<WpGroup> Groups { get; } = new();
    /// <summary>Text outside the verse blocks: footnotes, dates, remarks.</summary>
    public List<string> Notes { get; } = new();
    /// <summary>Notes that come before the first verse (a dedication, an occasion).</summary>
    public List<string> PreNotes { get; } = new();
    public bool HasIndent { get; set; }
    public bool HasStanzaMarks { get; set; }
}

/// <summary>
/// Reads the HTML body of a poem post. The blog authors write each hemistich as its own &lt;div&gt; (usually inside
/// &lt;div class="gzl"&gt;); a &lt;div class="bnd"&gt; marks refrain/band lines; paragraphs and the part after
/// &lt;hr&gt; are notes; "***" lines separate stanzas.
/// </summary>
internal static class WpPoemParser
{
    private static readonly Regex Stars = new(@"^[\s\*∗✱٭\-–—_•]+$", RegexOptions.Compiled);
    private static readonly Regex PaddingPx = new(@"padding-(?:right|left)\s*:\s*(\d+(?:\.\d+)?)\s*px", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static ParsedPost Parse(string html)
    {
        var root = MiniHtml.Parse(html);
        var result = new ParsedPost();
        WpGroup? run = null;
        bool afterHr = false; // everything after a horizontal rule is a footnote / glossary

        void Note(string text)
        {
            if (text.Length == 0) return;
            if (result.Groups.Count == 0 && (run == null || run.Lines.Count == 0)) result.PreNotes.Add(text);
            else result.Notes.Add(text);
        }

        void Flush()
        {
            if (run != null && run.Lines.Count > 0) result.Groups.Add(run);
            run = null;
        }

        void Walk(HNode parent, bool bandContext)
        {
            foreach (var n in parent.Kids)
            {
                if (n.IsText)
                {
                    string t = Clean(n.Text);
                    if (t.Length > 0) { Flush(); Note(t); }
                    continue;
                }
                switch (n.Tag)
                {
                    case "div":
                        if (n.HasClass("lft"))
                        {
                            // left-aligned block: dedication / date / place, not verse
                            Flush();
                            foreach (var d in n.Descendants().Where(d => d.Tag == "div" && !d.Descendants().Any(x => x.Tag == "div")))
                                Note(Clean(d.InnerText("sup")));
                            if (!n.Descendants().Any(d => d.Tag == "div")) Note(Clean(n.InnerText("sup")));
                        }
                        else if (n.Descendants().Any(d => d.Tag == "div"))
                        {
                            Flush();
                            Walk(n, bandContext || n.HasClass("bnd"));
                            Flush();
                        }
                        else
                        {
                            if (n.Descendants().Any(d => d.Tag == "hr")) { Flush(); afterHr = true; }
                            string text = Clean(n.InnerText("sup"));
                            if (text.Length == 0) break;
                            if (afterHr) { Flush(); Note(text); break; }
                            if (n.Kids.Count > 0 && n.Kids.All(k => k.Tag is "strong" or "b" or "h1" or "h2" or "h3" or "h4" || (k.IsText && Clean(k.Text).Length == 0)))
                            { Flush(); Note(text); break; } // a bold heading line such as «واژه‌نامه:»
                            if (Stars.IsMatch(text)) { Flush(); result.HasStanzaMarks = true; break; }

                            // a left-aligned line (the date or place under the poem) and a loose line next to the verse blocks are notes
                            bool leftAligned = Regex.IsMatch(n.Style, @"text-align\s*:\s*left", RegexOptions.IgnoreCase) || n.HasClass("lft");
                            bool looseBesideBlocks = n.Parent?.Tag == "#root" && n.Parent.Kids.Any(k => k.Tag == "div" && k != n && k.Descendants().Any(d => d.Tag == "div"));
                            if (leftAligned || looseBesideBlocks) { Flush(); Note(text); break; }
                            int indent = 0;
                            var m = PaddingPx.Match(n.Style);
                            if (m.Success) indent = (int)double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                            if (indent > 0) result.HasIndent = true;
                            bool band = bandContext || n.HasClass("bnd");
                            bool centered = n.Style.Contains("text-align: center", StringComparison.OrdinalIgnoreCase)
                                            || n.Style.Contains("text-align:center", StringComparison.OrdinalIgnoreCase);
                            // a band line standing between ordinary blocks is a group of its own
                            if (run != null && run.Lines.Count > 0 && run.Lines[0].Band != band) Flush();
                            run ??= new WpGroup();
                            run.Lines.Add(new WpLine(text, band, centered, indent));
                        }
                        break;
                    case "ul":
                    case "ol":
                    {
                        Flush();
                        int k = 0;
                        foreach (var li in n.Kids.Where(x => x.Tag == "li"))
                        {
                            string t = Clean(li.InnerText("sup"));
                            k++;
                            if (t.Length > 0) Note(n.Tag == "ol" ? $"{k}- {t}" : t);
                        }
                        break;
                    }
                    case "p":
                    case "blockquote":
                    case "h1": case "h2": case "h3": case "h4": case "h5": case "h6":
                    {
                        Flush();
                        string t = Clean(n.InnerText("sup"));
                        if (t.Length > 0) Note(t);
                        break;
                    }
                    case "hr":
                        Flush();
                        afterHr = true;
                        break;
                    case "br":
                        break;
                    default: // span, em, a... directly in the body
                    {
                        string t = Clean(n.InnerText("sup"));
                        if (t.Length > 0) { Flush(); Note(t); }
                        break;
                    }
                }
            }
        }

        Walk(root, false);
        Flush();
        return result;
    }

    private static string Clean(string s)
        => Regex.Replace(s.Replace(' ', ' ').Replace('​', ' '), @"\s+", " ").Trim();
}
