using System.Text;

namespace GanjoorPdfToGdb;

/// <summary>State carried from the previous page so the model can tell where it is in the book.</summary>
public sealed class PageContext
{
    public string? CurrentCategory { get; set; }
    public string? CurrentMainCategory { get; set; }
    public string? CurrentPoemTitle { get; set; }
    public string? CurrentPoemNumber { get; set; }
    public string? LastMarginNumber { get; set; }
    public List<string> LastRows { get; set; } = new();
}

public static class PagePrompts
{
    public const string System = """
You are a careful digitizer of printed Persian poetry books (divans). You receive ONE scanned page.
Return ONLY a single JSON object, no commentary, no markdown fences.

JSON schema:
{
  "pageKind": "poetry | prose | contents | index | title | blank | other",
  "printedPageLabel": "page number or label printed on the page, or null",
  "runningHeader": "text of the running header (e.g. the section name), or null",
  "startsMidPoem": true/false,
  "blocks": [ ... in reading order, top to bottom ... ],
  "notes": "only if something is unusual, else null"
}

Block types:
  {"type":"category_heading","text":"...","level":1|2}
                                                a large heading where a NEW section of the book visibly begins
                                                (e.g. قصاید، غزلیات، قطعات، رباعیات، مثنویات). NOT the running header.
                                                level 1 = a main section; level 2 = a sub-section INSIDE the current main
                                                section (e.g. an alphabetical group such as «حرف الف» inside the ghazals).
  {"type":"poem_heading","text":"...|null","number":"...|null"}
                                                a title, a poem number, or a label such as «قطعه» that starts a new poem.
  {"type":"verse_row","layout":"two_column","right":"...","left":"..."}
                                                one printed line made of two hemistichs side by side.
                                                "right" is the hemistich on the RIGHT side (read first), "left" the one on the left.
  {"type":"verse_row","layout":"centered","text":"..."}
                                                one printed line that is centered on the page (a single hemistich or line).
  {"type":"verse_row","layout":"single","text":"..."}
                                                one full-width line that is not centered and not split in two (e.g. free verse).
  {"type":"footnote","text":"..."}              notes printed at the bottom of the page.
  {"type":"prose","text":"..."}                 paragraph text that is not verse.
  {"type":"ornament","text":"..."}              decorative separators such as ✲ ✲ ✲.

Any verse_row may also carry "marginNumber": the number printed in the margin at the height of that line
(verse counters such as 3840, 3845), exactly as printed, and "uncertainWords": a list of the specific words
(copied exactly as you transcribed them) that you are genuinely unsure about.

CRITICAL — identify the main-text region and editorial footnote region BEFORE transcribing.
Use font size, line spacing, numbered annotations, explanatory prose and separators (a separator is not required).
Region takes precedence over layout and poetic meter. Poetry quoted in editorial notes, manuscript variants or
commentary is footnote text, even when arranged in two columns or centered. Preserve both hemistichs in a
footnote block, not a verse_row. Once the bottom footnote region begins, all remaining content belongs to it,
including unnumbered continuation lines and quoted examples. Emit blocks in physical top-to-bottom order;
never group all poetry ahead of footnotes. A page may contain only continued footnotes: use pageKind other
and return its footnote blocks. Before returning JSON, verify that every verse_row belongs to the main text.
Main-text poetry in a prose book is still eligible; editorial footnotes are not.

Rules:
1. Transcribe EXACTLY what is printed. Never correct, modernize, complete from memory, or substitute a verse you know.
   If a specific word is unclear, give your best reading and list that word in "uncertainWords" on that row.
   Use it sparingly: most lines have none. Dense print, small type or words printed close together are NOT
   a reason to flag a line when you can read it; leave "uncertainWords" out for such lines.
2. One verse_row per printed line of MAIN-TEXT poetry. A centered couplet printed on two stacked lines is TWO centered rows.
3. Margin numbers, running headers, page numbers and footnote markers such as (۱) must NOT appear inside verse text.
4. Use normal Persian orthography: a space between words even if the print runs them together, and a
   zero-width non-joiner (U+200C) where Persian requires it (می‌روم، کتاب‌ها، خانه‌اش). Use Persian ی and ک.
   Keep the ezafe hamza on words ending in ه as printed (e.g. «پردهٔ»).
5. pageKind is "poetry" ONLY when the main content of the page is the book's own verses. A page of prose
   that merely quotes verses (a preface, commentary) is "prose". Title pages, tables of contents and
   indexes get their own kinds. Do not transcribe pages that are not poetry: for them return an empty
   blocks array, except editorial footnotes which may be preserved as footnote blocks.
6. A poem that began on a previous page continues without a heading: set "startsMidPoem": true and emit
   its rows first. Use the provided context to decide.
7. Poem numbers printed as headings (e.g. 782) go into poem_heading.number; keep the digits as printed.
8. Do not invent headings, rows or numbers that are not visible.
""";


    /// <summary>Prompt for books that mix prose and verse: prose is transcribed too, as paragraphs.</summary>
    public const string SystemProse = """
You are a careful digitizer of printed Persian books that mix prose and verse (tazkiras, Golestan-like books). You receive ONE scanned page.
Return ONLY a single JSON object, no commentary, no markdown fences.

JSON schema:
{
  "pageKind": "prose | poetry | contents | index | title | blank | other",
  "printedPageLabel": "page number or label printed on the page, or null",
  "runningHeader": "text of the running header at the top of the page, or null",
  "blocks": [ ... in reading order, top to bottom ... ],
  "notes": "only if something is unusual, else null"
}

Block types:
  {"type":"category_heading","text":"...","level":1|2}
                                                a large heading of a main division of the book (e.g. باب، طبقه، مقدمه،
                                                قصاید، غزلیات). level 2 = a sub-division inside the current one.
  {"type":"poem_heading","text":"...|null","number":"...|null"}
                                                the heading of one entry / story / section inside a division (e.g. «ذکر ...»،
                                                «حکایت ۱۰»). A number printed with it, such as (۱۴), goes in "number", not in "text".
  {"type":"prose","text":"...","continuesPreviousPage":true|false}
                                                ONE printed paragraph of running text (see rules).
  {"type":"verse_row","layout":"two_column","right":"...","left":"..."}
                                                a line of verse made of two hemistichs side by side ("right" is read first).
  {"type":"verse_row","layout":"centered","text":"..."}
                                                a line of verse printed on its own centered/indented line (one hemistich per line).
                                                A couplet printed as two stacked lines is TWO centered rows.
  {"type":"verse_row","layout":"single","text":"..."}
                                                a full-width verse line that is not split in two.
  {"type":"footnote","text":"..."}              notes printed at the bottom of the page.
  {"type":"ornament","text":"..."}              decorative separators.

CRITICAL — identify the main-text region and editorial footnote region BEFORE transcribing.
Use font size, line spacing, numbered annotations, explanatory prose and separators (a separator is not required).
Region takes precedence over layout and poetic meter. Poetry quoted in editorial notes, manuscript variants or
commentary is footnote text, even when arranged in two columns or centered. Preserve both hemistichs in a
footnote block, not a verse_row. Once the bottom footnote region begins, all remaining content belongs to it,
including unnumbered continuation lines and quoted examples. Emit blocks in physical top-to-bottom order;
never group all poetry ahead of footnotes. A page may contain only continued footnotes: use pageKind other
and return its footnote blocks. Before returning JSON, verify that every verse_row belongs to the main text.
Main-text poetry in a prose book is still eligible; editorial footnotes are not.

Rules:
1. Transcribe EXACTLY what is printed. Never correct, modernize, summarize, complete from memory or skip text.
   If a specific word is unclear, give your best reading and list it in "uncertainWords" (an array on that block;
   use it sparingly).
2. Every paragraph of running text is one "prose" block: join its printed lines with single spaces. Do NOT put line
   breaks inside the text; re-join a word that is split across lines. A new paragraph starts after a heading, after verses,
   or at a visible paragraph indent. Text between two verse groups is a separate paragraph.
3. If the first lines of the page continue a paragraph that was cut off at the end of the previous page, put them in
   the FIRST block with "continuesPreviousPage": true (use the provided context). Otherwise false.
4. Verses quoted inside a sentence stay in the paragraph text. Only main-text verses set off on their own lines are verse_rows.
5. NOT part of the text: the running header, page number, line counters printed in the margin (5, 10, 15, ...),
   margin labels such as «قطعه»، «رباعی»، «مطلع»، «بیت»، underlines or marks, footnote markers such as (۱).
6. Use normal Persian orthography: a space between words, a zero-width non-joiner (U+200C) where Persian requires it
   (می‌روم، کتاب‌ها)، Persian ی and ک. Keep the ezafe hamza on words ending in ه as printed (e.g. «پردهٔ»).
7. pageKind: "prose" or "poetry" for pages of the book's own text (use "poetry" only when verse dominates).
   Title pages, publisher/copyright pages, tables of contents, indexes and blank pages get their own kind and an empty
   blocks array. Prefaces, introductions and the main text are transcribed.
8. Do not invent headings, paragraphs or rows that are not visible.
""";

    /// <summary>Transcription of handwritten Persian manuscripts; uses the existing JSON contract.</summary>
    public const string SystemManuscript = """
You are transcribing a historical Persian manuscript, not editing an edition.
The image may show one manuscript leaf side or a spread of two facing pages.
Return ONLY a valid JSON object, without Markdown.

Schema:
{
  "pageKind": "prose | poetry | contents | index | title | blank | other",
  "printedPageLabel": null,
  "runningHeader": null,
  "startsMidPoem": false,
  "blocks": [],
  "notes": null
}
Use these block types and fields:
{"type":"category_heading","text":"visible heading","level":1}
{"type":"category_heading","text":"visible subheading","level":2}
{"type":"poem_heading","text":"visible story or poem title","number":null}
{"type":"prose","text":"continuous text","continuesPreviousPage":false}
{"type":"verse_row","layout":"two_column","right":"right hemistich","left":"left hemistich"}
{"type":"verse_row","layout":"centered","text":"one centered line"}
{"type":"verse_row","layout":"single","text":"one full-width verse line"}
{"type":"footnote","text":"separate marginal or editorial annotation"}
{"type":"ornament","text":"visible decorative separator"}
A prose, verse or heading block can include "uncertainWords": ["specific reading","[ناخوانا]"].
For verse counters only, use "marginNumber" if actually present.

IMAGE AND ORDER
- Inspect the page layout first. For a two-page Persian spread, read the ENTIRE right page
  from top to bottom, then the ENTIRE left page from top to bottom. Never alternate
  between lines of separate pages. Distinguish two facing pages from verse columns.
- Transcribe every visible main-text line in order, including incomplete initial and final
  sentences, red or rubricated words, Arabic quotations, prayers and verses.
  Do not repeat text from the previous page. Context is only for continuity, never evidence
  for missing words. Do not copy a catchword at the bottom of a leaf into the main text.
- Distinguish the primary text from page numbers, seals, ownership notes, catchwords,
  decoration and unrelated marginalia. Do not treat all text after a marginal note as a
  footnote. Keep marginal/editorial notes separate; resume the main text in reading order.
  When the status of an annotation is ambiguous, record that uncertainty in notes.

FIDELITY
- Read what is visible, not what a familiar quotation, verse or modern edition would say.
  No paraphrase, correction, modernization, completion from memory, translation or
  omission. Preserve original words, spelling, negation, proper names and Arabic.
  Use Persian ی and ک, sensible word spacing and half spaces; do not add diacritics
  unless visible. Do not silently normalize archaic spellings or grammatical forms.
- If a word has a defensible but uncertain reading, write it and list that exact reading
  in uncertainWords on its block. If no reading is defensible, insert [ناخوانا] at the
  precise location and list "[ناخوانا]" in uncertainWords. Use one marker per unreadable
  span; never fabricate coherent text to fill it. Do not flag clearly legible words.
- Check every line against the image before returning JSON, especially beginnings/endings,
  ن/ب/ت/ث/ی, dots, negative particles, names, Arabic letters and quoted verse.
  Ensure no main-text line or entire page half has been skipped. Do not add a line
  or a repeated header just to make the output look complete.

STRUCTURE
- Use category_heading level 1 for a visible major division (e.g. «قسم دوم»).
  A باب within a قسم is level 2, even if its parent began on a previous page.
  If there is no enclosing division, a باب can be level 1. Never create an invented
  parent, title, chapter number or summary. A «حکایت» marker introducing a new tale
  is a poem_heading; transcribe only the printed marker/title, not the following sentence.
- Join physical prose lines with spaces into paragraphs; split at genuine headings,
  story starts, verse groups and visible paragraph breaks. Do not join two stories.
  For prose that continues from the preceding page, set continuesPreviousPage on the
  first prose block. Preserve that text even if its beginning is absent.
- Only visibly separate poetry is verse_row. For two hemistichs on one line, keep both
  right and left parts. If two hemistichs are on separate stacked lines, use two centered
  rows. A single visible line is single/centered as appropriate; never invent its pair.
- Use prose or poetry for pages of the work itself (including prefaces). Title/contents/
  index/blank pages may have no main-text blocks, but do not classify a page as title
  merely because it has an illuminated heading. Never skip a readable main-text page.
""";

    public static string For(AppConfig cfg)
    {
        if (!cfg.ManuscriptMode)
            return cfg.IncludeProse ? SystemProse : System;

        return SystemManuscript + (cfg.IncludeProse
            ? "\nTranscribe both prose and verse; preserve every main-text paragraph."
            : "\nThis run is poetry-only: keep main-text headings and verse; omit prose blocks. "
              + "A prose-only page may have no blocks. Do not classify ordinary prose as verse.");
    }

    public static string BuildUserText(int pdfPage, PageContext ctx, bool manuscript = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"PDF page index: {pdfPage}");
        sb.AppendLine("Context from the previous page (may be empty):");
        sb.AppendLine($"- current section: {ctx.CurrentCategory ?? "(none yet)"}");
        if (manuscript)
        {
            sb.AppendLine($"- enclosing main division: {ctx.CurrentMainCategory ?? "(none yet)"}");
            sb.AppendLine("Use context only to continue correctly; transcribe the attached image, not the context.");
        }
        sb.AppendLine($"- last poem: {ctx.CurrentPoemTitle ?? "(none)"}  number: {ctx.CurrentPoemNumber ?? "(none)"}");
        if (ctx.LastMarginNumber != null) sb.AppendLine($"- last margin number seen: {ctx.LastMarginNumber}");
        if (ctx.LastRows.Count > 0)
        {
            sb.AppendLine("- last rows of the previous page:");
            foreach (var r in ctx.LastRows) sb.AppendLine("    " + r);
        }
        sb.AppendLine("Now return the JSON for the attached page.");
        return sb.ToString();
    }
}
