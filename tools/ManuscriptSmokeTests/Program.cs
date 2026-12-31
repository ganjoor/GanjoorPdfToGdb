using GanjoorPdfToGdb;

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

static void TestConfig()
{
    var config = new AppConfig();

    Require(!config.ManuscriptMode, "Manuscript mode must be opt-in.");
    Require(PagePrompts.For(config) == PagePrompts.System, "Legacy poetry prompt changed.");

    config.IncludeProse = true;
    Require(PagePrompts.For(config) == PagePrompts.SystemProse, "Legacy prose prompt changed.");

    config.ManuscriptMode = true;
    config.ManuscriptImageMaxSide = 2400;
    config.ManuscriptJpegQuality = 0;
    string prompt = PagePrompts.For(config);

    Require(prompt.Contains("ENTIRE right page"), "Missing reading-order rule.");
    Require(prompt.Contains("[ناخوانا]"), "Missing illegibility rule.");
    Require(prompt.Contains("Transcribe both prose and verse"), "Missing prose rule.");

    string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
    try
    {
        config.Save(path, includeApiKey: false);
        AppConfig loaded = AppConfig.Load(path);
        Require(loaded.ManuscriptMode, "ManuscriptMode did not round-trip.");
        Require(loaded.ManuscriptImageMaxSide == 2400, "Image size did not round-trip.");
        Require(loaded.ManuscriptJpegQuality == 0, "JPEG quality did not round-trip.");
    }
    finally
    {
        File.Delete(path);
    }
}

static PageResult FirstPage() => new()
{
    PageKind = "prose",
    PdfPage = 4,
    Blocks = new()
    {
        new() { Type = "category_heading", Text = "قسم دوم", Level = 1 },
        new() { Type = "category_heading", Text = "باب اول", Level = 2 },
        new() { Type = "poem_heading", Text = "حکایت" },
        new() { Type = "prose", Text = "آغاز حکایت" },
        new() { Type = "footnote", Text = "یادداشت حاشیه‌ای" },
        new() { Type = "prose", Text = "ادامهٔ متن [ناخوانا]" }
    }
};

static PageResult SecondPage() => new()
{
    PageKind = "prose",
    PdfPage = 5,
    Blocks = new()
    {
        new() { Type = "prose", Text = "پایان حکایت", ContinuesPreviousPage = true },
        new() { Type = "category_heading", Text = "باب دوم", Level = 2 },
        new() { Type = "prose", Text = "متن باب دوم" }
    }
};

static void TestManuscriptAssembly()
{
    var config = new AppConfig
    {
        IncludeProse = true,
        ManuscriptMode = true,
        StrictFootnoteBoundary = true
    };
    var assembler = new BookAssembler(config, "آزمایش");
    assembler.AddPage(FirstPage());
    Require(assembler.Snapshot().CurrentMainCategory == "قسم دوم", "Lost major division.");
    assembler.AddPage(SecondPage());
    Book book = assembler.Finish();

    Category parent = book.Categories.Single(c => c.Title == "قسم دوم");
    Category first = book.Categories.Single(c => c.Title == "باب اول");
    Category second = book.Categories.Single(c => c.Title == "باب دوم");
    Require(first.Parent == parent && second.Parent == parent, "Chapter nesting failed.");

    Poem poem = first.Poems.Single();
    Require(poem.Verses.Count == 3, "Main text after marginal note or page break was lost.");
    Require(poem.Verses[1].Text.Contains("[ناخوانا]"), "Illegible marker was lost.");
    Require(poem.Verses[1].Flags.Any(f => f.Contains("[ناخوانا]")), "Missing uncertainty flag.");
    Require(poem.Verses[2].PdfPage == 5, "Continuation lost original page number.");
    Require(book.Footnotes.Single().Text == "یادداشت حاشیه‌ای", "Margin note handling changed.");
    Require(book.Issues.Any(i => i.Contains("1 illegible span(s)")), "Missing review count.");
}

static void TestPrintedAssembly()
{
    var config = new AppConfig { IncludeProse = true, StrictFootnoteBoundary = true };
    var assembler = new BookAssembler(config, "آزمایش");
    assembler.AddPage(FirstPage());
    assembler.AddPage(SecondPage());
    Book book = assembler.Finish();

    Require(book.Footnotes.Count == 2, "Legacy strict boundary behavior changed.");
    Poem poem = book.Categories.Single(c => c.Title == "باب اول").Poems.Single();
    Require(poem.Verses.Count == 1, "Legacy paragraph joining behavior changed.");
    Require(poem.Verses[0].Text == "آغاز حکایت پایان حکایت", "Legacy main text changed.");
}

TestConfig();
TestManuscriptAssembly();
TestPrintedAssembly();
Console.WriteLine("All manuscript smoke tests passed.");
