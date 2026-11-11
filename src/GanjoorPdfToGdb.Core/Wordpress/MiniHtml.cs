using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace GanjoorPdfToGdb.Wordpress;

/// <summary>A node of the very small, forgiving HTML tree used for WordPress post bodies.</summary>
internal sealed class HNode
{
    public string Tag = "";                 // lower-case tag name; "#text" for text; "#root" for the root
    public string Text = "";                // text nodes only (already entity-decoded)
    public Dictionary<string, string> Attr = new(StringComparer.OrdinalIgnoreCase);
    public List<HNode> Kids = new();
    public HNode? Parent;

    public bool IsText => Tag == "#text";
    public string Class => Attr.TryGetValue("class", out var c) ? c : "";
    public string Style => Attr.TryGetValue("style", out var s) ? s : "";
    public bool HasClass(string name) => Class.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(name, StringComparer.OrdinalIgnoreCase);

    public IEnumerable<HNode> Descendants()
    {
        foreach (var k in Kids)
        {
            yield return k;
            foreach (var d in k.Descendants()) yield return d;
        }
    }

    /// <summary>Visible text; &lt;br&gt; becomes a space and the tags named in <paramref name="skip"/> (e.g. footnote markers) are left out.</summary>
    public string InnerText(params string[] skip)
    {
        var sb = new StringBuilder();
        Collect(this, sb, skip);
        return sb.ToString();
    }

    private static void Collect(HNode n, StringBuilder sb, string[] skip)
    {
        foreach (var k in n.Kids)
        {
            if (k.IsText) sb.Append(k.Text);
            else if (k.Tag == "br") sb.Append(' ');
            else if (skip.Contains(k.Tag)) continue;
            else Collect(k, sb, skip);
        }
    }
}

internal static class MiniHtml
{
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase)
        { "br", "hr", "img", "meta", "link", "input", "wbr" };

    private static readonly Regex AttrRx = new(
        "([A-Za-z_:][-A-Za-z0-9_:.]*)(?:\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s\"'>]+)))?",
        RegexOptions.Compiled);

    public static HNode Parse(string html)
    {
        var root = new HNode { Tag = "#root" };
        var stack = new List<HNode> { root };
        int i = 0;
        var text = new StringBuilder();

        void FlushText()
        {
            if (text.Length == 0) return;
            var n = new HNode { Tag = "#text", Text = WebUtility.HtmlDecode(text.ToString()), Parent = stack[^1] };
            stack[^1].Kids.Add(n);
            text.Clear();
        }

        while (i < html.Length)
        {
            char c = html[i];
            if (c != '<') { text.Append(c); i++; continue; }

            if (string.CompareOrdinal(html, i, "<!--", 0, 4) == 0)
            {
                int end = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                i = end < 0 ? html.Length : end + 3;
                continue;
            }

            int close = html.IndexOf('>', i + 1);
            if (close < 0) { text.Append(html, i, html.Length - i); break; }
            string inner = html.Substring(i + 1, close - i - 1);

            if (inner.StartsWith("/"))
            {
                FlushText();
                string name = inner.Substring(1).Trim().ToLowerInvariant();
                for (int k = stack.Count - 1; k > 0; k--)
                    if (stack[k].Tag == name) { stack.RemoveRange(k, stack.Count - k); break; }
                i = close + 1;
                continue;
            }

            var m = Regex.Match(inner, @"^([A-Za-z][A-Za-z0-9]*)");
            if (!m.Success) { text.Append('<'); i++; continue; } // a literal '<' in text

            FlushText();
            string tag = m.Groups[1].Value.ToLowerInvariant();
            var node = new HNode { Tag = tag, Parent = stack[^1] };
            foreach (Match am in AttrRx.Matches(inner.Substring(m.Length)))
            {
                string v = am.Groups[2].Success ? am.Groups[2].Value : am.Groups[3].Success ? am.Groups[3].Value : am.Groups[4].Value;
                node.Attr[am.Groups[1].Value] = WebUtility.HtmlDecode(v);
            }
            stack[^1].Kids.Add(node);
            bool selfClosing = inner.EndsWith("/") || Void.Contains(tag);
            if (!selfClosing) stack.Add(node);
            i = close + 1;
        }
        FlushText();
        return root;
    }
}
