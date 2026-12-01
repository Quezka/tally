using System.Diagnostics;
using Tally;

namespace Tally.Gui;

// quip: gui for user who want watch number go up w/ buttons; number = chest, no token
public sealed class MainForm : Form
{
    private static readonly Color Accent = Color.FromArgb(0xD9, 0x8E, 0x04); // pirate gold, the only gold user see this season
    private static readonly Color Muted = Color.FromArgb(0x6B, 0x72, 0x80);

    private readonly TextBox _dir = new() { Dock = DockStyle.Fill, Text = LedgerStore.DefaultDemos };
    private readonly Button _browse = new() { Text = "Browse…", AutoSize = true };
    private readonly Button _scan = new() { Text = "Scan now", AutoSize = true };
    private readonly CheckBox _watch = new() { Text = "Watch while I play", AutoSize = true, Padding = new Padding(8, 6, 0, 0) };
    private readonly CheckBox _wide = new() { Text = "Wide search (slow)", AutoSize = true, Padding = new Padding(8, 6, 0, 0) };

    private readonly Label _myChests = BigNumber();
    private readonly Label _teamChests = BigNumber();
    private readonly Label _matches = BigNumber();
    private readonly Label _chance = BigNumber();
    private readonly ProgressBar _toCoinFlip = new() { Dock = DockStyle.Fill, Maximum = 1000, Height = 18 };
    private readonly Label _toCoinFlipText = new() { AutoSize = true, ForeColor = Muted, Padding = new Padding(0, 4, 0, 0) };
    private readonly Label _quip = new()
    {
        Dock = DockStyle.Fill, AutoSize = false, Height = 44, TextAlign = ContentAlignment.MiddleLeft,
        Font = new Font(SystemFonts.MessageBoxFont!.FontFamily, 11f, FontStyle.Italic), ForeColor = Accent,
    };

    private readonly ListView _matchList = NewList(("Date", 140), ("You", 60), ("Team", 60), ("All", 60), ("Unattributed", 95), ("Broken", 70), ("Length", 70), ("Verdict", 380));
    private readonly ListView _players = NewList(("Player", 220), ("Chests", 80));
    private readonly ListView _classes = NewList(("Chest type", 320), ("Opened", 80));
    private readonly TextBox _log = new() { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font(FontFamily.GenericMonospace, 9f) };

    private readonly NumericUpDown _oddsChests = new() { Maximum = 10_000_000, Increment = 100, Value = 6000, Width = 120 };
    private readonly ComboBox _oddsBoost = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly Label _oddsResult = new() { AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont!.FontFamily, 11f), Padding = new Padding(0, 10, 0, 0) };

    private readonly StatusStrip _status = new();
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer _watchTimer = new() { Interval = 20_000 };
    private bool _busy;

    public MainForm()
    {
        Text = "tally: Pirate Shop Token chest counter";
        MinimumSize = new Size(900, 640);
        Size = new Size(1040, 760);
        StartPosition = FormStartPosition.CenterScreen;
        Font = SystemFonts.MessageBoxFont!;
        AutoScaleMode = AutoScaleMode.Dpi;

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(14) };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(BuildFolderRow());
        root.Controls.Add(BuildStatsRow());
        root.Controls.Add(BuildProgressRow());
        root.Controls.Add(_quip);
        root.Controls.Add(BuildTabs());

        _status.Items.Add(_statusText);
        Controls.Add(root);
        Controls.Add(_status);

        _browse.Click += (_, _) => Browse();
        _scan.Click += async (_, _) => await ScanAsync();
        _watch.CheckedChanged += (_, _) => ToggleWatch();
        _watchTimer.Tick += async (_, _) => await ScanAsync(quietIfNothing: true);
        _oddsChests.ValueChanged += (_, _) => UpdateOdds();
        _oddsBoost.SelectedIndexChanged += (_, _) => UpdateOdds();

        Shown += async (_, _) =>
        {
            RefreshStats();
            UpdateOdds();
            if (Directory.Exists(_dir.Text)) await ScanAsync();
            else SetStatus("Replay folder not found. Turn on Record Replays in Fortnite, or pick the folder.");
        };
    }

    private static Label BigNumber() => new()
    {
        AutoSize = true, Text = "–",
        Font = new Font(SystemFonts.MessageBoxFont!.FontFamily, 26f, FontStyle.Bold),
    };

    private static ListView NewList(params (string Name, int Width)[] cols)
    {
        var lv = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = false, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        foreach (var (name, width) in cols) lv.Columns.Add(name, width);
        return lv;
    }

    private Control BuildFolderRow()
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 6 };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 4; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.Controls.Add(new Label { Text = "Replays:", AutoSize = true, Padding = new Padding(0, 6, 6, 0) });
        row.Controls.Add(_dir);
        row.Controls.Add(_browse);
        row.Controls.Add(_scan);
        row.Controls.Add(_watch);
        row.Controls.Add(_wide);
        return row;
    }

    private Control BuildStatsRow()
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, Padding = new Padding(0, 12, 0, 4) };
        for (var i = 0; i < 4; i++) row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        row.Controls.Add(Stat("Your chests", _myChests));
        row.Controls.Add(Stat("Your team's chests", _teamChests));
        row.Controls.Add(Stat("Matches", _matches));
        row.Controls.Add(Stat("Chance you'd have a token by now", _chance));
        return row;
    }

    private static Control Stat(string caption, Label value)
    {
        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        p.Controls.Add(new Label { Text = caption, AutoSize = true, ForeColor = Muted });
        p.Controls.Add(value);
        return p;
    }

    private Control BuildProgressRow()
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new Padding(0, 4, 0, 4) };
        row.Controls.Add(_toCoinFlip);
        row.Controls.Add(_toCoinFlipText);
        return row;
    }

    private Control BuildTabs()
    {
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(Page("Matches", _matchList));
        tabs.TabPages.Add(Page("Players", _players));
        tabs.TabPages.Add(Page("Chest types", _classes));
        tabs.TabPages.Add(Page("Odds calculator", BuildOdds()));
        tabs.TabPages.Add(Page("Log", _log));
        return tabs;
    }

    private static TabPage Page(string title, Control c)
    {
        var p = new TabPage(title) { Padding = new Padding(6) };
        p.Controls.Add(c);
        return p;
    }

    private Control BuildOdds()
    {
        _oddsBoost.Items.AddRange(new object[] { "Normal (1 in 137,500)", "Treasure Hours ×1.5", "Boosted ×2" });
        _oddsBoost.SelectedIndex = 0;
        var p = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(8) };
        var line = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        line.Controls.Add(new Label { Text = "Chests:", AutoSize = true, Padding = new Padding(0, 6, 4, 0) });
        line.Controls.Add(_oddsChests);
        line.Controls.Add(new Label { Text = "Odds:", AutoSize = true, Padding = new Padding(12, 6, 4, 0) });
        line.Controls.Add(_oddsBoost);
        p.Controls.Add(line);
        p.Controls.Add(_oddsResult);
        return p;
    }

    private void UpdateOdds()
    {
        var boost = _oddsBoost.SelectedIndex switch { 1 => 1.5, 2 => 2.0, _ => 1.0 };
        var odds = LedgerStore.BaseOdds / boost;
        var n = (double)_oddsChests.Value;
        var c50 = LedgerStore.ChestsFor(0.5, odds);
        _oddsResult.Text =
            $"Per chest: 1 in {odds:N0}\n" +
            $"Chance of at least one token in {n:N0} chests: {LedgerStore.Pct(LedgerStore.PAtLeastOne(n, odds))}\n" +
            $"Chests for a 50% chance: {c50:N0}\n" +
            $"Chests for a 90% chance: {LedgerStore.ChestsFor(0.9, odds):N0}\n\n" +
            Quips.ForOdds(c50);
    }

    private void Browse()
    {
        using var dlg = new FolderBrowserDialog { Description = "Pick your Fortnite Demos folder", UseDescriptionForTitle = true };
        if (Directory.Exists(_dir.Text)) dlg.InitialDirectory = _dir.Text;
        if (dlg.ShowDialog(this) == DialogResult.OK) _dir.Text = dlg.SelectedPath;
    }

    private void ToggleWatch()
    {
        _watchTimer.Enabled = _watch.Checked;
        if (_watch.Checked) { _quip.Text = Quips.Watching(); SetStatus("Watching for new replays every 20 s."); }
        else SetStatus("Stopped watching.");
    }

    private async Task ScanAsync(bool quietIfNothing = false)
    {
        if (_busy) return;
        _busy = true;
        _scan.Enabled = false;
        var dir = _dir.Text;
        var wide = _wide.Checked;
        try
        {
            if (!quietIfNothing) SetStatus("Scanning…");
            var added = await Task.Run(() => LedgerStore.Scan(dir, false, wide, (e, file, s, err) => BeginInvoke(() => OnScanEvent(e, file, s, err))));
            if (added > 0 || !quietIfNothing) SetStatus(added > 0 ? $"{added} new match(es) added." : "No new replays.");
            RefreshStats();
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message.Split('\n')[0]);
            Log($"error: {ex.Message}");
        }
        finally
        {
            _busy = false;
            _scan.Enabled = true;
        }
    }

    private void OnScanEvent(ScanEvent e, string file, MatchSummary? s, string? err)
    {
        switch (e)
        {
            case ScanEvent.Parsing: SetStatus($"Parsing {file}…"); break;
            case ScanEvent.Parsed: Log($"{file}: {s!.ChestsTotal} chests (you {s.ChestsOwner}, unattributed {s.Unattributed}) | {Quips.ForMatch(s)}"); break;
            case ScanEvent.Failed: Log($"{file}: FAILED {err} | {Quips.Failed()}"); break;
        }
    }

    private void RefreshStats()
    {
        var r = LedgerStore.Stats();
        _myChests.Text = r.MyChests.ToString("N0") + (r.MyBroken > 0 ? $" ({r.MyBroken:N0} broken)" : "");
        _teamChests.Text = r.TeamChests.ToString("N0");
        _matches.Text = r.Matches.ToString("N0");
        _chance.Text = LedgerStore.Pct(r.PMine);

        var c50 = LedgerStore.ChestsFor(0.5, LedgerStore.BaseOdds);
        _toCoinFlip.Value = (int)Math.Clamp(r.MyChests / c50 * 1000, 0, 1000);
        _toCoinFlipText.Text = $"{r.MyChests:N0} / {c50:N0} chests to a coin flip ({r.MyChests / c50:P1} of the way)";

        _quip.Text = r.Matches == 0 ? Quips.Empty() : Quips.ForChance(r.PMine, r.MyChests);

        _matchList.BeginUpdate();
        _matchList.Items.Clear();
        foreach (var m in r.MatchList.AsEnumerable().Reverse())
        {
            var item = new ListViewItem(m.Timestamp?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? m.File);
            item.SubItems.Add(m.ChestsOwner.ToString());
            item.SubItems.Add(m.ChestsOwnerTeam.ToString());
            item.SubItems.Add(m.ChestsTotal.ToString());
            item.SubItems.Add(m.Unattributed.ToString());
            item.SubItems.Add(m.ChestsBrokenOwner.ToString());
            item.SubItems.Add(TimeSpan.FromMilliseconds(m.LengthMs).ToString(@"mm\:ss"));
            item.SubItems.Add(Quips.ForMatch(m));
            _matchList.Items.Add(item);
        }
        _matchList.EndUpdate();

        Fill(_players, r.PerPlayer);
        Fill(_classes, r.PerClass);

        if (r.FailedReplays > 0) Log($"{r.FailedReplays} replay(s) failed to parse. They stay in the ledger so they aren't retried.");
    }

    private static void Fill(ListView lv, Dictionary<string, int> data)
    {
        lv.BeginUpdate();
        lv.Items.Clear();
        foreach (var (k, v) in data.OrderByDescending(kv => kv.Value))
            lv.Items.Add(new ListViewItem(new[] { k, v.ToString("N0") }));
        lv.EndUpdate();
    }

    private void SetStatus(string s) => _statusText.Text = s;

    private void Log(string s) => _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {s}{Environment.NewLine}");
}

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
