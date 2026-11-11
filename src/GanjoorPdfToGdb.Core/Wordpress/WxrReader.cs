using System.Net;
using System.Xml.Linq;

namespace GanjoorPdfToGdb.Wordpress;

public sealed class WpPost
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Link { get; set; } = "";
    public DateTime Date { get; set; }
    public string Status { get; set; } = "";
    public string Html { get; set; } = "";
    /// <summary>Categories of the post: (url-decoded slug, display name), in the order they appear in the export.</summary>
    public List<(string Slug, string Name)> Categories { get; } = new();
    public List<string> Tags { get; } = new();
}

/// <summary>Reads the posts of a WordPress export (WXR 1.x) file: Tools → Export in the WordPress admin.</summary>
public static class WxrReader
{
    private static readonly XNamespace Wp = "http://wordpress.org/export/1.2/";
    private static readonly XNamespace Content = "http://purl.org/rss/1.0/modules/content/";

    public static List<WpPost> Read(string path, bool publishedOnly = true)
    {
        XDocument doc;
        try { doc = XDocument.Load(path); }
        catch (System.Xml.XmlException ex) { throw new InvalidDataException("The file is not a valid WordPress export (XML): " + ex.Message); }

        var channel = doc.Root?.Element("channel") ?? throw new InvalidDataException("Not a WordPress export: no <channel> element.");
        var posts = new List<WpPost>();
        foreach (var item in channel.Elements("item"))
        {
            string type = (string?)item.Element(Wp + "post_type") ?? "";
            if (type != "post") continue;
            string status = (string?)item.Element(Wp + "status") ?? "";
            if (publishedOnly && status != "publish") continue;

            var p = new WpPost
            {
                Id = int.TryParse((string?)item.Element(Wp + "post_id"), out int id) ? id : 0,
                Title = WebUtility.HtmlDecode(((string?)item.Element("title") ?? "").Trim()),
                Link = ((string?)item.Element("link") ?? "").Trim(),
                Status = status,
                Html = (string?)item.Element(Content + "encoded") ?? ""
            };
            DateTime.TryParse((string?)item.Element(Wp + "post_date"), System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var dt);
            p.Date = dt;

            foreach (var c in item.Elements("category"))
            {
                string domain = (string?)c.Attribute("domain") ?? "";
                string slug = Uri.UnescapeDataString((string?)c.Attribute("nicename") ?? "");
                string name = ((string?)c ?? "").Trim();
                if (domain == "category") p.Categories.Add((slug, name));
                else if (domain == "post_tag") p.Tags.Add(name);
            }
            posts.Add(p);
        }
        return posts;
    }
}
