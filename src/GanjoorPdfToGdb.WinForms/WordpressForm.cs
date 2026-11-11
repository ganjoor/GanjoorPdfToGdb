using GanjoorPdfToGdb.Wordpress;

namespace GanjoorPdfToGdb.WinForms;

/// <summary>Converts the poems of a WordPress export (a poet's blog) into a Desktop Ganjoor .gdb. No AI service is involved.</summary>
public sealed class WordpressForm : Form
{
    private readonly TextBox _xml = new();
    private readonly TextBox _sections = new();
    private readonly TextBox _poet = new();
    private readonly TextBox _out = new();
    private readonly CheckBox _byId = new();
    private readonly Button _btnRun = new();
    private readonly Button _btnOpen = new();
    private readonly TextBox _log = new();
    private bool _running;
    private string? _lastDir;

    public WordpressForm(string? initialOutDir = null)
    {
        Icon = AppIcon.Get();
        Text = "تبدیل نوشته‌های وردپرس به GDB";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(820, 640);
        MinimumSize = new Size(640, 420);
        RightToLeft = RightToLeft.Yes;
        RightToLeftLayout = true;
        Font = new Font("Segoe UI", 10f);
        if (!string.IsNullOrWhiteSpace(initialOutDir)) _out.Text = initialOutDir;
        BuildLayout();
        FormClosing += (_, e) =>
        {
            if (!_running) return;
            e.Cancel = true;
            MessageBox.Show(this, "ابتدا صبر کنید تا تبدیل تمام شود.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        };
    }

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Padding = new Padding(6) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        var browseXml = Btn("انتخاب…");
        browseXml.Click += (_, _) => PickFile(_xml, "فایل خروجی وردپرس (XML)", "XML (*.xml)|*.xml|همهٔ فایل‌ها (*.*)|*.*");
        var browseSections = Btn("انتخاب…");
        browseSections.Click += (_, _) => PickFile(_sections, "فایل نگاشت دسته‌ها (JSON)", "JSON (*.json)|*.json|همهٔ فایل‌ها (*.*)|*.*");
        var browseOut = Btn("انتخاب…");
        browseOut.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = "پوشهٔ خروجی را انتخاب کنید", UseDescriptionForTitle = true };
            if (dlg.ShowDialog(this) == DialogResult.OK) _out.Text = dlg.SelectedPath;
        };
        foreach (var t in new[] { _xml, _sections, _out }) { t.RightToLeft = RightToLeft.No; t.Dock = DockStyle.Fill; }
        _poet.Dock = DockStyle.Fill;

        Row(grid, "فایل خروجی وردپرس (XML)", _xml, browseXml);
        Row(grid, "فایل نگاشت دسته‌ها (اختیاری)", _sections, browseSections);
        Row(grid, "نام شاعر", _poet, null);
        Row(grid, "پوشهٔ خروجی", _out, browseOut);
        _byId.Text = "ترتیب شعرها در هر بخش بر پایهٔ شمارهٔ نوشته (به‌جای تاریخ انتشار)";
        _byId.AutoSize = true;
        Wide(grid, _byId);
        Wide(grid, Hint("فایل XML را از «ابزارها ← برون‌بری» وردپرس بگیرید. اگر فایل نگاشت ندهید، از دسته‌های همان فایل یکی ساخته و در پوشهٔ خروجی ذخیره می‌شود؛ آن را ویرایش کنید (نام فارسی بخش‌ها، ترتیب، زیرشاخه‌ها) و دوباره با همان اجرا کنید."));
        var group = new GroupBox { Text = "ورودی", Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(6) };
        group.Controls.Add(grid);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 6, 0, 6) };
        _btnRun.Text = "شروع تبدیل";
        _btnRun.Font = new Font(Font, FontStyle.Bold);
        _btnRun.AutoSize = true;
        _btnRun.Padding = new Padding(10, 3, 10, 3);
        _btnRun.Click += async (_, _) => await RunAsync();
        _btnOpen.Text = "باز کردن پوشهٔ خروجی";
        _btnOpen.AutoSize = true;
        _btnOpen.Padding = new Padding(10, 3, 10, 3);
        _btnOpen.Click += (_, _) => { if (!string.IsNullOrWhiteSpace(_lastDir) || !string.IsNullOrWhiteSpace(_out.Text)) TipsDialog.OpenLink(_lastDir ?? _out.Text); };
        buttons.Controls.Add(_btnRun);
        buttons.Controls.Add(_btnOpen);

        _log.Multiline = true;
        _log.ReadOnly = true;
        _log.ScrollBars = ScrollBars.Vertical;
        _log.WordWrap = true;
        _log.Dock = DockStyle.Fill;
        _log.RightToLeft = RightToLeft.No;
        _log.Font = new Font("Consolas", 9.5f);
        _log.BackColor = SystemColors.Window;

        root.Controls.Add(group, 0, 0);
        root.Controls.Add(buttons, 0, 1);
        root.Controls.Add(new Label { Text = "گزارش", AutoSize = true, Anchor = AnchorStyles.Right }, 0, 2);
        root.Controls.Add(_log, 0, 3);
        Controls.Add(root);
        FormFit.Attach(this, root, _log);
    }

    private async Task RunAsync()
    {
        var problems = new List<string>();
        if (string.IsNullOrWhiteSpace(_xml.Text) || !File.Exists(_xml.Text)) problems.Add("فایل XML وردپرس را انتخاب کنید.");
        if (!string.IsNullOrWhiteSpace(_sections.Text) && !File.Exists(_sections.Text)) problems.Add("فایل نگاشت پیدا نشد.");
        if (string.IsNullOrWhiteSpace(_out.Text)) problems.Add("پوشهٔ خروجی را مشخص کنید.");
        if (problems.Count > 0) { ErrorDialog.ShowError(this, "ورودی‌ها کامل نیستند", string.Join(Environment.NewLine, problems)); return; }

        var opt = new WpOptions
        {
            XmlPath = _xml.Text.Trim(),
            OutDir = _out.Text.Trim(),
            SectionsPath = string.IsNullOrWhiteSpace(_sections.Text) ? null : _sections.Text.Trim(),
            PoetName = string.IsNullOrWhiteSpace(_poet.Text) ? null : _poet.Text.Trim(),
            OrderById = _byId.Checked
        };

        _log.Clear();
        SetRunning(true);
        try
        {
            WpResult r = await Task.Run(() => WpConverter.Run(opt, new AppConfig(), line => BeginInvoke(new Action(() => _log.AppendText(line + Environment.NewLine)))));
            _lastDir = Path.GetDirectoryName(r.GdbPath);
            _log.AppendText(Environment.NewLine + r.GdbPath + Environment.NewLine + r.JsonPath + Environment.NewLine + r.ReportPath + Environment.NewLine);
            TipsDialog.ShowFor(this, "تبدیل انجام شد", _lastDir);
        }
        catch (Exception ex)
        {
            ErrorDialog.ShowError(this, "تبدیل با خطا متوقف شد", ex is ArgumentException or IOException or InvalidDataException or System.Text.Json.JsonException ? ex.Message : ex.ToString());
        }
        finally { SetRunning(false); }
    }

    private void SetRunning(bool on)
    {
        _running = on;
        _btnRun.Enabled = !on;
        foreach (var c in new Control[] { _xml, _sections, _poet, _out, _byId }) c.Enabled = !on;
    }

    private void PickFile(TextBox target, string title, string filter)
    {
        using var dlg = new OpenFileDialog { Title = title, Filter = filter };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        target.Text = dlg.FileName;
        if (string.IsNullOrWhiteSpace(_out.Text) && target == _xml) _out.Text = Path.GetDirectoryName(dlg.FileName) ?? "";
    }

    private static Button Btn(string text) => new() { Text = text, AutoSize = true, Padding = new Padding(8, 2, 8, 2) };

    private static void Row(TableLayoutPanel t, string label, Control input, Control? button)
    {
        int r = t.RowStyles.Count;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowCount = r + 1;
        t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3, 6, 3, 6) }, 0, r);
        t.Controls.Add(input, 1, r);
        if (button != null) t.Controls.Add(button, 2, r);
    }

    private static void Wide(TableLayoutPanel t, Control c)
    {
        int r = t.RowStyles.Count;
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowCount = r + 1;
        c.Anchor = AnchorStyles.Right;
        t.Controls.Add(c, 0, r);
        t.SetColumnSpan(c, 3);
    }

    private static Label Hint(string text) => new()
    {
        Text = text,
        AutoSize = true,
        MaximumSize = new Size(740, 0),
        ForeColor = SystemColors.GrayText,
        Margin = new Padding(3, 0, 3, 6)
    };
}
