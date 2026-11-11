using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GanjoorPdfToGdb.Wordpress;

public sealed class WpOptions
{
    public string XmlPath { get; set; } = "";
    public string OutDir { get; set; } = "";
    /// <summary>JSON mapping of WordPress categories to GDB categories; when empty one is generated from the export.</summary>
    public string? SectionsPath { get; set; }
    /// <summary>Poet name; defaults to the "poet" of the mapping file.</summary>
    public string? PoetName { get; set; }
    public string? FileStem { get; set; }
    /// <summary>Order poems inside a category by post id instead of publish date.</summary>
    public bool OrderById { get; set; }
    public bool IncludeDrafts { get; set; }
}

public sealed class WpResult
{
    public string GdbPath { get; set; } = "";
    public string JsonPath { get; set; } = "";
    public string ReportPath { get; set; } = "";
    public string? GeneratedSectionsPath { get; set; }
    public int Categories { get; set; }
    public int Poems { get; set; }
    public int VerseRows { get; set; }
    public List<string> Issues { get; } = new();
}

/// <summary>Converts the poems of a WordPress export (a poet's blog) into a Desktop Ganjoor .gdb.</summary>
public static class WpConverter
{
    private static readonly Regex ZwnjSpace = new("\u200c+ +| +\u200c+", RegexOptions.Compiled);

    public static WpResult Run(WpOptions opt, AppConfig cfg, Action<string> log)
    {
        if (!File.Exists(opt.XmlPath)) throw new FileNotFoundException("WordPress export file not found: " + opt.XmlPath);
        if (string.IsNullOrWhiteSpace(opt.OutDir)) throw new ArgumentException("Output folder is required.");
        Directory.CreateDirectory(opt.OutDir);

        var result = new WpResult();
        var posts = WxrReader.Read(opt.XmlPath, publishedOnly: !opt.IncludeDrafts);
        log($"{posts.Count} post(s) read from {Path.GetFileName(opt.XmlPath)}");

        WpSections map;
        if (!string.IsNullOrWhiteSpace(opt.SectionsPath))
        {
            map = WpSections.Load(opt.SectionsPath);
            log($"sections: {map.Sections.Count} mapping(s) from {Path.GetFileName(opt.SectionsPath)}");
        }
        else
        {
            map = WpSections.Generate(posts);
            result.GeneratedSectionsPath = Path.Combine(opt.OutDir, "wordpress-sections.generated.json");
            map.Save(result.GeneratedSectionsPath);
            log($"no sections file given: generated one from the categories of the export ({map.Sections.Count} sections) -> {result.GeneratedSectionsPath}");
        }

        string poet = (opt.PoetName ?? map.Poet ?? "").Trim();
        if (poet.Length == 0) throw new ArgumentException("Poet name is required (--poet, or \"poet\" in the sections file).");

        var bySlug = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < map.Sections.Count; i++) bySlug.TryAdd(map.Sections[i].Slug, i);

        // ---- assign posts to sections
        const int Unmapped = -1;
        var perSection = new Dictionary<int, List<WpPost>>();
        var skipped = new List<string>();
        foreach (var p in posts)
        {
            int chosen = Unmapped;
            var all = new List<int>();
            foreach (var (slug, _) in p.Categories)
                if (bySlug.TryGetValue(slug, out int idx)) all.Add(idx);
            if (all.Count > 0) chosen = all[0];

            if (chosen != Unmapped && map.Sections[chosen].Skip) { skipped.Add($"{p.Title} (skipped section «{map.Sections[chosen].Title}», post {p.Id})"); continue; }
            if (chosen == Unmapped && string.IsNullOrWhiteSpace(map.UnmappedSection))
            {
                result.Issues.Add($"post {p.Id} «{p.Title}» has none of the mapped categories and was skipped");
                continue;
            }
            if (all.Distinct().Count() > 1)
                result.Issues.Add($"post {p.Id} «{p.Title}» is in several mapped categories ({string.Join(", ", all.Distinct().Select(a => map.Sections[a].Title))}); filed under «{map.Sections[chosen].Title}»");
            if (!perSection.TryGetValue(chosen, out var list)) perSection[chosen] = list = new List<WpPost>();
            list.Add(p);
        }

        // ---- build the book
        var book = new Book { PoetName = poet };
        var parents = new Dictionary<string, Category>(StringComparer.Ordinal);
        var poemFlagsByPost = new Dictionary<Poem, WpPost>();
        int seq = 0;

        Category NewCategory(string title, Category? parent)
        {
            var c = new Category { Title = title, Parent = parent };
            book.Categories.Add(c);
            return c;
        }

        var order = Enumerable.Range(0, map.Sections.Count).Cast<int>().ToList();
        if (perSection.ContainsKey(Unmapped)) order.Add(Unmapped);

        foreach (int si in order)
        {
            if (!perSection.TryGetValue(si, out var list) || list.Count == 0) continue;
            WpSection sec = si == Unmapped
                ? new WpSection { Title = map.UnmappedSection!.Trim() }
                : map.Sections[si];

            Category? parent = null;
            if (!string.IsNullOrWhiteSpace(sec.Parent))
            {
                if (!parents.TryGetValue(sec.Parent!, out parent))
                    parents[sec.Parent!] = parent = NewCategory(Norm(sec.Parent!, cfg), null);
            }
            var cat = NewCategory(Norm(sec.Title, cfg), parent);
            bool free = string.Equals(sec.Layout, "free", StringComparison.OrdinalIgnoreCase);

            var sorted = opt.OrderById ? list.OrderBy(p => p.Id) : list.OrderBy(p => p.Date).ThenBy(p => p.Id);
            foreach (var wp in sorted)
            {
                var poem = BuildPoem(wp, free, cfg);
                if (poem == null)
                {
                    result.Issues.Add($"post {wp.Id} «{wp.Title}» has no verse lines and was skipped ({wp.Link})");
                    continue;
                }
                poem.Seq = ++seq;
                poem.Category = cat;
                poem.PdfPageStart = 0;
                cat.Poems.Add(poem);
                poemFlagsByPost[poem] = wp;
            }
        }

        // ---- ids (same scheme as the PDF converter)
        book.PoetId = cfg.FirstPoetId;
        book.PoetCatId = cfg.FirstCatId;
        int catId = cfg.FirstCatId + 1, poemId = cfg.FirstPoemId;
        foreach (var c in book.Categories)
        {
            c.Id = catId++;
            int idx = 0;
            foreach (var p in c.Poems) { p.Id = poemId++; p.IndexInCategory = ++idx; }
        }

        foreach (var kv in poemFlagsByPost)
            if (kv.Key.Flags.Count > 0)
                result.Issues.Add($"post {kv.Value.Id} «{kv.Key.Title}»: {string.Join(", ", kv.Key.Flags)} ({kv.Value.Link})");

        result.Categories = book.Categories.Count;
        result.Poems = book.Categories.Sum(c => c.Poems.Count);
        result.VerseRows = book.Categories.Sum(c => c.Poems.Sum(p => p.Verses.Count));

        string stem = Sanitize(opt.FileStem ?? poet);
        result.GdbPath = Path.Combine(opt.OutDir, stem + ".gdb");
        result.JsonPath = Path.Combine(opt.OutDir, stem + ".wordpress.json");
        result.ReportPath = Path.Combine(opt.OutDir, stem + ".report.txt");

        GdbWriter.Write(book, result.GdbPath);
        WriteJson(book, poemFlagsByPost, opt.XmlPath, result.JsonPath);
        File.WriteAllText(result.ReportPath, BuildReport(book, result, skipped), new UTF8Encoding(false));
        log($"{result.Categories} categories, {result.Poems} poems, {result.VerseRows} verse rows; {result.Issues.Count} item(s) to review");
        return result;
    }

    // ------------------------------------------------------------------ poems

    private static Poem? BuildPoem(WpPost wp, bool freeLayout, AppConfig cfg)
    {
        var parsed = WpPoemParser.Parse(wp.Html);
        if (parsed.Groups.Count == 0) return null;

        var poem = new Poem { Title = Norm(wp.Title, cfg) };
        if (poem.Title.Length == 0) poem.Title = "بی‌عنوان";
        bool free = freeLayout || parsed.HasIndent;
        if (free && !freeLayout) poem.Flags.Add("free-form-detected");

        int order = 1; // verse order starts at 1, as in the PDF converter
        void Add(VersePosition pos, string text, string? flag = null)
        {
            var v = new Verse { Order = order++, Position = pos, Text = text };
            if (flag != null) v.Flags.Add(flag);
            poem.Verses.Add(v);
        }

        foreach (var note in parsed.PreNotes)
        {
            string t = Norm(note, cfg);
            if (t.Length > 0) Add(VersePosition.Comment, t);
        }

        foreach (var g in parsed.Groups)
        {
            var lines = g.Lines.Select(l => Norm(l.Text, cfg)).Where(t => t.Length > 0).ToList();
            if (lines.Count == 0) continue;

            if (free)
            {
                foreach (var l in lines) Add(VersePosition.Single, l);
            }
            else if (g.Band && lines.Count == 1)
            {
                Add(VersePosition.Single, lines[0]); // a one-line refrain between the stanzas
            }
            else if (lines.Count % 2 == 0)
            {
                for (int i = 0; i < lines.Count; i += 2)
                {
                    Add(g.Band ? VersePosition.CenteredVerse1 : VersePosition.Right, lines[i]);
                    Add(g.Band ? VersePosition.CenteredVerse2 : VersePosition.Left, lines[i + 1]);
                }
            }
            else
            {
                // an odd number of lines cannot be paired: keep each as a single line and let a person decide
                foreach (var l in lines) Add(VersePosition.Single, l, "odd-group");
                poem.Flags.Add("odd-group");
            }
        }

        foreach (var note in parsed.Notes)
        {
            string t = Norm(note, cfg);
            if (t.Length > 0) Add(VersePosition.Comment, t);
        }
        return poem.Verses.Count == 0 ? null : poem;
    }

    private static string Norm(string s, AppConfig cfg)
    {
        s = s.Replace(' ', ' ');
        s = ZwnjSpace.Replace(s, " ");
        s = TextNormalizer.Normalize(s, cfg);
        return s.Trim('‌', ' ');
    }

    // ------------------------------------------------------------------ output

    private static void WriteJson(Book book, Dictionary<Poem, WpPost> posts, string xmlPath, string path)
    {
        var doc = new
        {
            schema = 1,
            source = new { file = Path.GetFileName(xmlPath), type = "wordpress-export" },
            poet = new { name = book.PoetName, gdbPoetId = book.PoetId, gdbCatId = book.PoetCatId },
            categories = book.Categories.Select(c => new
            {
                gdbCatId = c.Id,
                title = c.Title,
                parentGdbCatId = c.Parent?.Id ?? book.PoetCatId,
                poems = c.Poems.Select(p => new
                {
                    gdbPoemId = p.Id,
                    title = p.Title,
                    wpPostId = posts.TryGetValue(p, out var wp) ? wp.Id : 0,
                    wpUrl = wp?.Link,
                    date = wp?.Date.ToString("yyyy-MM-dd"),
                    verses = p.Verses.Select(v => new { order = v.Order, position = (int)v.Position, text = v.Text, flags = v.Flags.Count > 0 ? v.Flags : null }),
                    flags = p.Flags.Count > 0 ? p.Flags.ToList() : null
                })
            })
        };
        File.WriteAllText(path, JsonSerializer.Serialize(doc, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }), new UTF8Encoding(false));
    }

    private static string BuildReport(Book book, WpResult r, List<string> skipped)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Poet: {book.PoetName}");
        sb.AppendLine($"{r.Categories} categories, {r.Poems} poems, {r.VerseRows} verse rows");
        sb.AppendLine();
        foreach (var c in book.Categories)
            sb.AppendLine($"{(c.Parent != null ? "    " : "")}{c.Title}: {c.Poems.Count} poem(s)");
        if (skipped.Count > 0)
        {
            sb.AppendLine().AppendLine("Skipped by the sections file:");
            foreach (var s in skipped) sb.AppendLine("  " + s);
        }
        if (r.Issues.Count > 0)
        {
            sb.AppendLine().AppendLine("Items to review:");
            foreach (var i in r.Issues) sb.AppendLine("  " + i);
        }
        return sb.ToString();
    }

    private static string Sanitize(string s)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        s = s.Trim();
        return s.Length == 0 ? "wordpress" : s;
    }
}
