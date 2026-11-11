using System.Text;
using System.Text.Json;

namespace GanjoorPdfToGdb.Wordpress;

/// <summary>One GDB category fed from one WordPress category (matched by its slug).</summary>
public sealed class WpSection
{
    /// <summary>WordPress category slug (the "nicename", URL-decoded).</summary>
    public string Slug { get; set; } = "";
    /// <summary>Category title in the GDB.</summary>
    public string Title { get; set; } = "";
    /// <summary>Optional enclosing category title (e.g. «غزلیات» for «ردیف الف»); created automatically.</summary>
    public string? Parent { get; set; }
    /// <summary>"free": free-verse form, every line is written as a single line instead of pairing hemistichs.</summary>
    public string? Layout { get; set; }
    /// <summary>true: posts of this category are left out (e.g. a biography).</summary>
    public bool Skip { get; set; }
}

public sealed class WpSections
{
    public string? Poet { get; set; }
    /// <summary>Category for posts that have none of the listed slugs; empty = such posts are reported and skipped.</summary>
    public string? UnmappedSection { get; set; }
    public List<WpSection> Sections { get; set; } = new();

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static WpSections Load(string path)
        => JsonSerializer.Deserialize<WpSections>(File.ReadAllText(path), Json) ?? new WpSections();

    public void Save(string path) => File.WriteAllText(path, JsonSerializer.Serialize(this, Json), new UTF8Encoding(false));

    /// <summary>
    /// A starting point when no mapping file exists: one section per category found in the export, titled with the
    /// category's display name, most used first. A category carried by (almost) every post is the poet's own and is left out.
    /// </summary>
    public static WpSections Generate(IReadOnlyList<WpPost> posts)
    {
        var count = new Dictionary<string, int>();
        var name = new Dictionary<string, string>();
        foreach (var p in posts)
            foreach (var (slug, n) in p.Categories)
            {
                count[slug] = count.GetValueOrDefault(slug) + 1;
                name.TryAdd(slug, n);
            }
        var s = new WpSections { UnmappedSection = "سایر اشعار" };
        foreach (var kv in count.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.Ordinal))
        {
            if (posts.Count > 5 && kv.Value >= posts.Count * 0.95) continue;
            s.Sections.Add(new WpSection { Slug = kv.Key, Title = name[kv.Key] });
        }
        return s;
    }
}
