using NetProfileSwitcher.Core;
using NetProfileSwitcher.Network;

namespace NetProfileSwitcher.UI;

public sealed partial class MainForm : Form
{
    private readonly SingleInstance _instance;
    private readonly bool _startInTray;
    private readonly bool _justUpdated;

    private List<Profile> _profiles = new();
    private AppSettings _settings = new();
    private List<AdapterInfo> _adapters = new();
    private Profile? _current;          // profile shown in the editor (null when editing a new, unsaved one)
    private bool _loadingEditor, _dirty, _busy, _exiting, _suppressListEvents;

    // ----- controls -----
    private readonly MenuStrip _menu = new();
    private readonly Panel _adminBanner = new();
    private readonly StatusStrip _statusStrip = new();
    private readonly ToolStripStatusLabel _status = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _updateLink = new() { IsLink = true, Visible = false };
    private readonly ToolStripStatusLabel _versionLabel = new();
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };

    private readonly TextBox _filter = new() { PlaceholderText = "Filter profiles…", Dock = DockStyle.Fill };
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false,
        MultiSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
    };
    private readonly Button _btnNew = new() { Text = "&New", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };
    private readonly Button _btnDuplicate = new() { Text = "Cop&y", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };
    private readonly Button _btnDelete = new() { Text = "Delete", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2) };
    private readonly Button _btnUp = new() { Text = "▲", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2), MinimumSize = new Size(30, 0) };
    private readonly Button _btnDown = new() { Text = "▼", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(8, 2, 8, 2), MinimumSize = new Size(30, 0) };

    private readonly ComboBox _adapterCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Button _btnRefresh = new() { Text = "Refresh", AutoSize = true };
    private readonly TextBox _infoStatus = InfoBox(), _infoMac = InfoBox(), _infoMode = InfoBox(), _infoDhcp = InfoBox(),
        _infoIp = InfoBox(), _infoGateway = InfoBox(), _infoDns = InfoBox(), _infoHardware = InfoBox();

    private readonly TextBox _name = new() { Dock = DockStyle.Fill, MaxLength = 100 };
    private readonly RadioButton _ipDhcp = new() { Text = "Obtain automatically (DHCP)", AutoSize = true };
    private readonly RadioButton _ipStatic = new() { Text = "Use static IP", AutoSize = true };
    private readonly TextBox _ip = IpBox(), _mask = IpBox(), _gateway = IpBox();
    private readonly RadioButton _dnsDhcp = new() { Text = "Obtain automatically", AutoSize = true };
    private readonly RadioButton _dnsStatic = new() { Text = "Use these DNS servers", AutoSize = true };
    private readonly TextBox _dns1 = IpBox(), _dns2 = IpBox();
    private readonly CheckBox _rememberAdapter = new() { Text = "Remember adapter", AutoSize = true };
    private readonly Label _rememberedAdapterLabel = new() { AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left };
    private readonly TextBox _notes = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, AcceptsReturn = true };
    private readonly Button _btnPull = new() { Text = "Copy from adapter", AutoSize = true };
    private readonly Button _btnSave = new() { Text = "&Save profile", AutoSize = true };
    private readonly Button _btnApply = new() { Text = "  &Apply to adapter  ", AutoSize = true };
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000 };

    private readonly NotifyIcon _tray = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly System.Windows.Forms.Timer _networkChangedTimer = new() { Interval = 1500 };

    private static TextBox InfoBox() => new()
    {
        ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = SystemColors.Control, Dock = DockStyle.Fill,
        TabStop = false, Margin = new Padding(3, 4, 3, 2),
    };

    private static TextBox IpBox() => new() { Width = 170, Anchor = AnchorStyles.Left, MaxLength = 18 };

    public MainForm(SingleInstance instance, bool startInTray, bool justUpdated)
    {
        _instance = instance;
        _startInTray = startInTray;
        _justUpdated = justUpdated;

        SuspendLayout();
        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = AppPaths.AppName;
        Icon = AppIcon.Get();
        MinimumSize = new Size(880, 700);
        Size = new Size(1000, 760);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        BuildMenu();
        BuildAdminBanner();
        BuildStatusStrip();
        BuildProfilePanel();
        BuildDetailsPanel();

        Controls.Add(_split);
        Controls.Add(_adminBanner);
        Controls.Add(_menu);
        Controls.Add(_statusStrip);
        MainMenuStrip = _menu;
        ResumeLayout(false);
        PerformLayout();

        BuildTray();
        WireEvents();
    }

    private void BuildAdminBanner()
    {
        _adminBanner.Dock = DockStyle.Top;
        _adminBanner.Height = 38;
        _adminBanner.BackColor = Color.FromArgb(255, 244, 206);
        _adminBanner.Padding = new Padding(8, 6, 8, 6);
        _adminBanner.Visible = false;
        var label = new Label
        {
            Text = "⚠  Not running as administrator: you can edit profiles, but applying settings is turned off.",
            AutoSize = true, Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(0, 4, 0, 0),
        };
        var btn = new Button { Text = "Restart as administrator", AutoSize = true, Dock = DockStyle.Right };
        btn.Click += (_, _) => RestartElevated();
        _adminBanner.Controls.Add(label);
        _adminBanner.Controls.Add(btn);
    }

    private void BuildStatusStrip()
    {
        _versionLabel.Text = "v" + AppInfo.VersionString;
        _versionLabel.ForeColor = SystemColors.GrayText;
        _statusStrip.Items.AddRange(new ToolStripItem[] { _status, _updateLink, _versionLabel });
        _statusStrip.SizingGrip = true;
    }

    private void BuildProfilePanel()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(8, 6, 4, 8) };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.Controls.Add(new Label { Text = "Profiles", AutoSize = true, Font = new Font(Font.FontFamily, 10.5F, FontStyle.Bold), Margin = new Padding(3, 0, 3, 4) }, 0, 0);
        t.Controls.Add(_filter, 0, 1);

        _list.Columns.Add("Name", 150);
        _list.Columns.Add("Settings", 110);
        t.Controls.Add(_list, 0, 2);

        var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 4, 0, 0) };
        buttons.Controls.AddRange(new Control[] { _btnNew, _btnDuplicate, _btnDelete, _btnUp, _btnDown });
        t.Controls.Add(buttons, 0, 3);
        _split.Panel1.Controls.Add(t);
    }

    private void BuildDetailsPanel()
    {
        var outer = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(4, 6, 8, 8) };
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        outer.Controls.Add(BuildAdapterGroup(), 0, 0);
        outer.Controls.Add(BuildEditorGroup(), 0, 1);
        outer.Controls.Add(BuildActionRow(), 0, 2);
        _split.Panel2.Controls.Add(outer);
    }

    private GroupBox BuildAdapterGroup()
    {
        var g = new GroupBox { Text = "Network adapter", Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(8, 6, 8, 6) };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, AutoSize = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45));

        var pick = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true, Margin = new Padding(0, 0, 0, 4) };
        pick.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pick.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _adapterCombo.Margin = new Padding(3, 4, 3, 3);
        pick.Controls.Add(_adapterCombo, 0, 0);
        pick.Controls.Add(_btnRefresh, 1, 0);
        t.Controls.Add(pick, 0, 0);
        t.SetColumnSpan(pick, 4);

        AddInfoRow(t, 1, "Status", _infoStatus, "MAC", _infoMac);
        AddInfoRow(t, 2, "Mode", _infoMode, "DHCP server", _infoDhcp);
        AddInfoRow(t, 3, "IP address", _infoIp, "Gateway", _infoGateway);
        AddInfoRow(t, 4, "DNS servers", _infoDns, null, null);
        AddInfoRow(t, 5, "Hardware", _infoHardware, null, null);
        g.Controls.Add(t);
        return g;
    }

    private static void AddInfoRow(TableLayoutPanel t, int row, string k1, TextBox v1, string? k2, TextBox? v2)
    {
        t.Controls.Add(Key(k1), 0, row);
        t.Controls.Add(v1, 1, row);
        if (k2 != null && v2 != null)
        {
            t.Controls.Add(Key(k2), 2, row);
            t.Controls.Add(v2, 3, row);
        }
        else t.SetColumnSpan(v1, 3);
    }

    private static Label Key(string text) => new()
    {
        Text = text, AutoSize = true, ForeColor = SystemColors.GrayText, Anchor = AnchorStyles.Left, Margin = new Padding(3, 4, 8, 2),
    };

    private GroupBox BuildEditorGroup()
    {
        var g = new GroupBox { Text = "Profile", Dock = DockStyle.Fill, Padding = new Padding(8, 6, 8, 6), Margin = new Padding(3, 8, 3, 3) };
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 11, AutoScroll = true };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 10; i++) t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        int r = 0;
        t.Controls.Add(Field("Profile name"), 0, r);
        t.Controls.Add(_name, 1, r);
        t.SetColumnSpan(_name, 2);
        r++;

        t.Controls.Add(Section("IP address"), 0, r);
        t.Controls.Add(Flow(_ipStatic, _ipDhcp), 1, r);
        t.SetColumnSpan(t.GetControlFromPosition(1, r)!, 2);
        r++;
        t.Controls.Add(Field("IP address"), 0, r); t.Controls.Add(_ip, 1, r); r++;
        t.Controls.Add(Field("Subnet mask"), 0, r); t.Controls.Add(_mask, 1, r);
        t.Controls.Add(Hint("e.g. 255.255.255.0 or /24"), 2, r); r++;
        t.Controls.Add(Field("Gateway"), 0, r); t.Controls.Add(_gateway, 1, r);
        t.Controls.Add(Hint("optional; leave blank for a direct cable"), 2, r); r++;

        t.Controls.Add(Section("DNS"), 0, r);
        t.Controls.Add(Flow(_dnsStatic, _dnsDhcp), 1, r);
        t.SetColumnSpan(t.GetControlFromPosition(1, r)!, 2);
        r++;
        t.Controls.Add(Field("Preferred DNS"), 0, r); t.Controls.Add(_dns1, 1, r);
        t.Controls.Add(Hint("optional"), 2, r); r++;
        t.Controls.Add(Field("Alternate DNS"), 0, r); t.Controls.Add(_dns2, 1, r);
        t.Controls.Add(Hint("optional"), 2, r); r++;

        t.Controls.Add(Field("Adapter"), 0, r);
        t.Controls.Add(Flow(_rememberAdapter, _rememberedAdapterLabel), 1, r);
        t.SetColumnSpan(t.GetControlFromPosition(1, r)!, 2);
        r++;
        var notesLabel = Field("Notes");
        notesLabel.Anchor = AnchorStyles.Left | AnchorStyles.Top;
        t.Controls.Add(notesLabel, 0, r);
        _notes.MinimumSize = new Size(0, 54);
        t.Controls.Add(_notes, 1, r);
        t.SetColumnSpan(_notes, 2);

        g.Controls.Add(t);
        return g;
    }

    private Control BuildActionRow()
    {
        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _btnApply.Font = new Font(Font.FontFamily, 10F, FontStyle.Bold);
        _btnApply.BackColor = Color.FromArgb(0, 103, 192);
        _btnApply.ForeColor = Color.White;
        _btnApply.FlatStyle = FlatStyle.Flat;
        _btnApply.FlatAppearance.BorderColor = Color.FromArgb(0, 84, 166);
        _btnApply.Padding = new Padding(6, 3, 6, 3);
        t.Controls.Add(_btnPull, 0, 0);
        t.Controls.Add(_btnSave, 1, 0);
        t.Controls.Add(_btnApply, 3, 0);
        return t;
    }

    private static Label Field(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 6, 10, 3) };

    private static Label Section(string text) => new()
    {
        Text = text, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 12, 10, 3),
        Font = new Font("Segoe UI", 9F, FontStyle.Bold),
    };

    private static Label Hint(string text) => new() { Text = text, AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 6, 3, 3) };

    private static FlowLayoutPanel Flow(params Control[] controls)
    {
        var f = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0), Anchor = AnchorStyles.Left };
        f.Controls.AddRange(controls);
        return f;
    }
}
