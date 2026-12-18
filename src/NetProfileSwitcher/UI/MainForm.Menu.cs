using System.Net.NetworkInformation;
using NetProfileSwitcher.Core;
using NetProfileSwitcher.Network;
using NetProfileSwitcher.Update;

namespace NetProfileSwitcher.UI;

public sealed partial class MainForm
{
    private ToolStripMenuItem _miShowVirtual = null!, _miMinToTray = null!;

    private void BuildMenu()
    {
        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("&New profile", Keys.Control | Keys.N, (_, _) => NewProfile()),
            Item("&Save profile", Keys.Control | Keys.S, (_, _) => SaveCurrent()),
            Item("Cop&y profile", Keys.Control | Keys.D, (_, _) => DuplicateSelected()),
            Item("&Delete profile", Keys.None, (_, _) => DeleteSelected()),
            new ToolStripSeparator(),
            Item("&Import profiles…", Keys.Control | Keys.I, (_, _) => ImportProfiles()),
            Item("&Export selected profiles…", Keys.None, (_, _) => ExportProfiles(selectedOnly: true)),
            Item("Export &all profiles…", Keys.Control | Keys.E, (_, _) => ExportProfiles(selectedOnly: false)),
            new ToolStripSeparator(),
            Item("&Backup && options…", Keys.Control | Keys.Oemcomma, (_, _) => ShowOptions()),
            Item("Back up &now", Keys.None, (_, _) => BackupNow(showResult: true)),
            Item("Open data &folder", Keys.None, (_, _) => OpenDataFolder()),
            new ToolStripSeparator(),
            Item("E&xit", Keys.Alt | Keys.F4, (_, _) => ExitApp()),
        });

        var tools = new ToolStripMenuItem("&Tools");
        tools.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("&Apply selected profile", Keys.None, (_, _) => _ = ApplyEditorAsync()),
            Item("&Copy settings from adapter", Keys.Control | Keys.P, (_, _) => PullFromAdapter()),
            new ToolStripSeparator(),
            Item("&Release DHCP lease", Keys.None, (_, _) => _ = RunDhcpToolAsync(release: true, renew: false)),
            Item("Re&new DHCP lease", Keys.None, (_, _) => _ = RunDhcpToolAsync(release: false, renew: true)),
            Item("Release && renew (&cycle)", Keys.None, (_, _) => _ = RunDhcpToolAsync(release: true, renew: true)),
            Item("&Flush DNS cache", Keys.None, (_, _) => _ = FlushDnsAsync()),
            new ToolStripSeparator(),
            Item("Create desktop &shortcut for profile", Keys.None, (_, _) => CreateShortcut()),
            Item("Open Windows &Network Connections", Keys.None, (_, _) => NetTools.OpenNetworkConnections()),
        });

        _miShowVirtual = Item("Show &virtual adapters (VPN, Hyper-V…)", Keys.None, (_, _) =>
        {
            _settings.ShowVirtualAdapters = !_settings.ShowVirtualAdapters;
            _miShowVirtual.Checked = _settings.ShowVirtualAdapters;
            SaveSettings();
            RefreshAdapters();
        });
        _miMinToTray = Item("&Minimize to tray", Keys.None, (_, _) =>
        {
            _settings.MinimizeToTray = !_settings.MinimizeToTray;
            _miMinToTray.Checked = _settings.MinimizeToTray;
            SaveSettings();
        });
        var view = new ToolStripMenuItem("&View");
        view.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("&Refresh adapters", Keys.F5, (_, _) => RefreshAdapters()),
            _miShowVirtual,
            new ToolStripSeparator(),
            Item("Sort profiles &A–Z", Keys.None, (_, _) => SortProfiles()),
            Item("Activity &log", Keys.Control | Keys.L, (_, _) => LogForm.ShowLog(this)),
            new ToolStripSeparator(),
            _miMinToTray,
        });

        var help = new ToolStripMenuItem("&Help");
        help.DropDownItems.AddRange(new ToolStripItem[]
        {
            Item("Check for &updates…", Keys.None, (_, _) => _ = CheckForUpdatesAsync(manual: true)),
            Item("&Project page", Keys.None, (_, _) => Updater.OpenUrl(AppInfo.ProjectUrl)),
            Item("Command-line &help", Keys.None, (_, _) => MessageBox.Show(this, CommandLine.Usage, AppPaths.AppName)),
            new ToolStripSeparator(),
            Item("&About", Keys.None, (_, _) => ShowAbout()),
        });

        _menu.Items.AddRange(new ToolStripItem[] { file, tools, view, help });
    }

    private static ToolStripMenuItem Item(string text, Keys keys, EventHandler onClick)
    {
        var mi = new ToolStripMenuItem(text, null, onClick);
        if (keys != Keys.None)
        {
            mi.ShortcutKeys = keys;
            if (keys == (Keys.Control | Keys.Oemcomma)) mi.ShortcutKeyDisplayString = "Ctrl+,";
        }
        return mi;
    }

    private void BuildList_ContextMenu()
    {
        var cm = new ContextMenuStrip();
        cm.Items.AddRange(new ToolStripItem[]
        {
            new ToolStripMenuItem("Apply", null, (_, _) => _ = ApplyEditorAsync()) { Font = new Font(cm.Font, FontStyle.Bold) },
            new ToolStripMenuItem("Copy", null, (_, _) => DuplicateSelected()),
            new ToolStripMenuItem("Delete", null, (_, _) => DeleteSelected()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Export selected…", null, (_, _) => ExportProfiles(selectedOnly: true)),
            new ToolStripMenuItem("Create desktop shortcut", null, (_, _) => CreateShortcut()),
            new ToolStripSeparator(),
            new ToolStripMenuItem("Sort A–Z", null, (_, _) => SortProfiles()),
        });
        _list.ContextMenuStrip = cm;
    }

    private void BuildTray()
    {
        _tray.Icon = AppIcon.Get(16);
        _tray.Text = AppPaths.AppName;
        _tray.ContextMenuStrip = _trayMenu;
        _tray.Visible = true;
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowFromTray(); };
        _trayMenu.Opening += (_, _) => RebuildTrayMenu();
    }

    private void RebuildTrayMenu()
    {
        _trayMenu.Items.Clear();
        var open = new ToolStripMenuItem("Open " + AppPaths.AppName, null, (_, _) => ShowFromTray());
        open.Font = new Font(open.Font, FontStyle.Bold);
        _trayMenu.Items.Add(open);
        _trayMenu.Items.Add(new ToolStripSeparator());
        if (_profiles.Count == 0) _trayMenu.Items.Add(new ToolStripMenuItem("(no profiles yet)") { Enabled = false });
        foreach (var p in _profiles.Take(40))
        {
            var profile = p;
            var target = p.AdapterName.Length > 0 ? p.AdapterName : (SelectedAdapter?.Name ?? "?");
            _trayMenu.Items.Add(new ToolStripMenuItem($"{p.Name}   ({p.Summary} → {target})", null, (_, _) => _ = ApplyFromTrayAsync(profile))
            {
                Enabled = !_busy && Elevation.IsAdministrator,
            });
        }
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => ExitApp()));
    }

    private void WireEvents()
    {
        BuildList_ContextMenu();
        Load += OnLoad;
        Shown += OnShown;
        FormClosing += OnFormClosing;
        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized && _settings.MinimizeToTray) HideToTray();
            ResizeListColumns();
        };
        _list.Resize += (_, _) => ResizeListColumns();
        _split.SplitterMoved += (_, _) => ResizeListColumns();

        _filter.TextChanged += (_, _) => RefreshList(keepSelection: true);
        _list.SelectedIndexChanged += OnListSelectionChanged;
        _list.DoubleClick += (_, _) => _ = ApplyEditorAsync();
        _list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { _ = ApplyEditorAsync(); e.Handled = true; }
            else if (e.KeyCode == Keys.Delete) { DeleteSelected(); e.Handled = true; }
            else if (e.KeyCode == Keys.F2) { _name.Focus(); _name.SelectAll(); e.Handled = true; }
        };
        _btnNew.Click += (_, _) => NewProfile();
        _btnDuplicate.Click += (_, _) => DuplicateSelected();
        _btnDelete.Click += (_, _) => DeleteSelected();
        _btnUp.Click += (_, _) => MoveSelected(-1);
        _btnDown.Click += (_, _) => MoveSelected(+1);

        _adapterCombo.SelectedIndexChanged += (_, _) => { ShowAdapterInfo(); UpdateRememberLabel(); };
        _btnRefresh.Click += (_, _) => RefreshAdapters();

        foreach (var c in new Control[] { _name, _ip, _mask, _gateway, _dns1, _dns2, _notes }) c.TextChanged += (_, _) => MarkDirty();
        foreach (var rb in new[] { _ipDhcp, _ipStatic, _dnsDhcp, _dnsStatic }) rb.CheckedChanged += (_, _) => { UpdateEditorEnabled(); MarkDirty(); };
        _rememberAdapter.CheckedChanged += (_, _) => { UpdateRememberLabel(); MarkDirty(); };
        _ip.Leave += (_, _) => { if (_ip.Text.Trim().Length > 0 && _mask.Text.Trim().Length == 0 && IPv4.TryParse(_ip.Text, out _)) _mask.Text = IPv4.DefaultMask; };
        _mask.Leave += (_, _) => { var n = IPv4.NormalizeMask(_mask.Text); if (n != _mask.Text) _mask.Text = n; };
        foreach (var box in new[] { _ip, _mask, _gateway, _dns1, _dns2 }) box.TextChanged += (_, _) => ValidateBox(box);

        _btnPull.Click += (_, _) => PullFromAdapter();
        _btnSave.Click += (_, _) => SaveCurrent();
        _btnApply.Click += (_, _) => _ = ApplyEditorAsync();
        _updateLink.Click += (_, _) => _ = CheckForUpdatesAsync(manual: true);

        _tips.SetToolTip(_btnPull, "Fill the fields with the adapter's current settings (handy for saving how a PC is set up now).");
        _tips.SetToolTip(_btnApply, "Apply the settings shown on the right to the selected adapter (Enter or double-click a profile does the same).");
        _tips.SetToolTip(_rememberAdapter, "When ticked, choosing this profile also selects its adapter, and tray/shortcut apply goes to that adapter.");
        _tips.SetToolTip(_btnUp, "Move profile up");
        _tips.SetToolTip(_btnDown, "Move profile down");

        _networkChangedTimer.Tick += (_, _) => { _networkChangedTimer.Stop(); if (!_busy) RefreshAdapters(); };
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        NetworkChange.NetworkAvailabilityChanged += OnNetworkChanged;
        _instance.OnShowRequested(() => BeginInvoke(ShowFromTray));
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        if (IsHandleCreated && !IsDisposed)
            BeginInvoke(() => { _networkChangedTimer.Stop(); _networkChangedTimer.Start(); });
    }

    private void ResizeListColumns()
    {
        if (_list.Columns.Count < 2) return;
        int w = _list.ClientSize.Width;
        _list.Columns[1].Width = Math.Max(90, (int)(w * 0.42));
        _list.Columns[0].Width = Math.Max(60, w - _list.Columns[1].Width - 2);
    }
}
