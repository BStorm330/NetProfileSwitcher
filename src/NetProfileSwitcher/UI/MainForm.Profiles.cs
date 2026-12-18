using NetProfileSwitcher.Core;
using NetProfileSwitcher.Update;

namespace NetProfileSwitcher.UI;

public sealed partial class MainForm
{
    private void OnLoad(object? sender, EventArgs e)
    {
        _settings = ProfileStore.LoadSettings();
        try
        {
            _profiles = ProfileStore.LoadProfiles();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this,
                $"profiles.json couldn't be read, so the list starts empty. The file has not been changed.\n\n{ex.Message}\n\n" +
                $"A previous copy may be in {AppPaths.ProfilesFile}.bak",
                AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _profiles = new List<Profile>();
            _readOnlyBecauseBroken = true;
        }

        _miShowVirtual.Checked = _settings.ShowVirtualAdapters;
        _miMinToTray.Checked = _settings.MinimizeToTray;
        RestoreWindowBounds();
        _adminBanner.Visible = !Elevation.IsAdministrator;

        RefreshAdapters(preferName: _settings.LastAdapterName);
        RefreshList(keepSelection: false);
        var last = _profiles.FirstOrDefault(p => p.Name == _settings.LastProfileName) ?? _profiles.FirstOrDefault();
        if (last != null) SelectProfile(last);
        else NewProfile(askToSave: false);

        SetStatus(_profiles.Count == 0
            ? "No profiles yet. Fill in the fields and click Save profile, or File > Import to bring profiles over."
            : $"{_profiles.Count} profile(s) loaded from {AppPaths.DataDirectory}");
    }

    private bool _readOnlyBecauseBroken;

    private void OnShown(object? sender, EventArgs e)
    {
        // Start in the list so Enter applies the selected profile straight away.
        if (_current != null) ActiveControl = _list;
        if (_startInTray) HideToTray();
        if (_justUpdated) SetStatus($"Updated to version {AppInfo.VersionString}.");
        if (_settings.CheckForUpdatesOnStartup && DateTime.UtcNow - _settings.LastUpdateCheckUtc > TimeSpan.FromHours(20))
            _ = CheckForUpdatesAsync(manual: false);
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && !_exiting && _settings.CloseToTray)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }
        if (_busy && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            SetStatus("Please wait until the current change finishes.");
            _exiting = false;
            return;
        }
        if (!ConfirmLeaveEditor()) { e.Cancel = true; _exiting = false; return; }

        NetworkChange_Unsubscribe();
        _settings.LastProfileName = _current?.Name ?? "";
        _settings.LastAdapterName = SelectedAdapter?.Name ?? _settings.LastAdapterName;
        SaveWindowBounds();
        SaveSettings();
        _tray.Visible = false;
        _tray.Dispose();
    }

    private void NetworkChange_Unsubscribe()
    {
        System.Net.NetworkInformation.NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= OnNetworkChanged;
    }

    // ---------------- list ----------------

    private IEnumerable<Profile> SelectedProfiles() => _list.SelectedItems.Cast<ListViewItem>().Select(i => (Profile)i.Tag!);

    private void RefreshList(bool keepSelection)
    {
        var selected = keepSelection ? SelectedProfiles().ToHashSet() : new HashSet<Profile>();
        if (keepSelection && _current != null) selected.Add(_current);
        var filter = _filter.Text.Trim();

        _suppressListEvents = true;
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var p in _profiles)
        {
            if (filter.Length > 0 &&
                !(p.Name.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
                  p.IpAddress.Contains(filter) || p.Notes.Contains(filter, StringComparison.CurrentCultureIgnoreCase) ||
                  p.AdapterName.Contains(filter, StringComparison.CurrentCultureIgnoreCase)))
                continue;
            var item = new ListViewItem(new[] { p.Name, p.Summary }) { Tag = p, ToolTipText = p.Notes };
            if (selected.Contains(p)) item.Selected = true;
            _list.Items.Add(item);
        }
        _list.ShowItemToolTips = true;
        _list.EndUpdate();
        _suppressListEvents = false;
        _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.EnsureVisible();
        UpdateListButtons();
    }

    private void SelectProfile(Profile p)
    {
        _suppressListEvents = true;
        foreach (ListViewItem item in _list.Items) item.Selected = item.Tag == p;
        _suppressListEvents = false;
        _list.SelectedItems.Cast<ListViewItem>().FirstOrDefault()?.EnsureVisible();
        LoadEditor(p);
        UpdateListButtons();
    }

    private void OnListSelectionChanged(object? sender, EventArgs e)
    {
        if (_suppressListEvents) return;
        UpdateListButtons();
        var first = SelectedProfiles().FirstOrDefault();
        if (first == null || first == _current) return;
        // Defer: SelectedIndexChanged fires mid-click; a dialog here would confuse the ListView.
        BeginInvoke(() =>
        {
            var now = SelectedProfiles().FirstOrDefault();
            if (now == null || now == _current) return;
            if (!ConfirmLeaveEditor())
            {
                if (_current != null) SelectProfile(_current);
                else { _suppressListEvents = true; _list.SelectedItems.Clear(); _suppressListEvents = false; }
                return;
            }
            LoadEditor(now);
        });
    }

    private void UpdateListButtons()
    {
        int n = _list.SelectedItems.Count;
        bool filtered = _filter.Text.Trim().Length > 0;
        _btnDuplicate.Enabled = n == 1;
        _btnDelete.Enabled = n >= 1;
        _btnUp.Enabled = n == 1 && !filtered && _profiles.IndexOf(SelectedProfiles().First()) > 0;
        _btnDown.Enabled = n == 1 && !filtered && _profiles.IndexOf(SelectedProfiles().First()) < _profiles.Count - 1;
    }

    // ---------------- editor ----------------

    private void LoadEditor(Profile? p, bool isNewDraft = false)
    {
        _loadingEditor = true;
        _current = isNewDraft ? null : p;
        var src = p ?? new Profile();
        _name.Text = src.Name;
        _ipDhcp.Checked = src.IpDhcp;
        _ipStatic.Checked = !src.IpDhcp;
        _ip.Text = src.IpAddress;
        _mask.Text = src.SubnetMask;
        _gateway.Text = src.Gateway;
        _dnsDhcp.Checked = src.DnsDhcp;
        _dnsStatic.Checked = !src.DnsDhcp;
        _dns1.Text = src.DnsPrimary;
        _dns2.Text = src.DnsSecondary;
        _notes.Text = src.Notes;
        _editorAdapterName = src.AdapterName;
        _rememberAdapter.Checked = src.AdapterName.Length > 0;
        _loadingEditor = false;

        if (!isNewDraft && src.AdapterName.Length > 0) SelectAdapterByName(src.AdapterName, quietIfMissing: false);
        UpdateEditorEnabled();
        UpdateRememberLabel();
        foreach (var box in new[] { _ip, _mask, _gateway, _dns1, _dns2 }) ValidateBox(box);
        SetDirty(isNewDraft);
    }

    private string _editorAdapterName = "";

    private Profile ReadEditor()
    {
        var p = new Profile
        {
            Name = _name.Text,
            IpDhcp = _ipDhcp.Checked,
            IpAddress = _ip.Text,
            SubnetMask = _mask.Text,
            Gateway = _gateway.Text,
            DnsDhcp = _dnsDhcp.Checked,
            DnsPrimary = _dns1.Text,
            DnsSecondary = _dns2.Text,
            Notes = _notes.Text,
            AdapterName = _rememberAdapter.Checked ? (SelectedAdapter?.Name ?? _editorAdapterName) : "",
        };
        p.Normalize();
        return p;
    }

    private void UpdateEditorEnabled()
    {
        bool stat = _ipStatic.Checked;
        _ip.Enabled = _mask.Enabled = _gateway.Enabled = stat;
        // Windows can't take DNS from DHCP while the IP is static.
        if (stat && _dnsDhcp.Checked) _dnsStatic.Checked = true;
        _dnsDhcp.Enabled = !stat;
        _dns1.Enabled = _dns2.Enabled = _dnsStatic.Checked;
    }

    private void UpdateRememberLabel()
    {
        if (!_rememberAdapter.Checked) { _rememberedAdapterLabel.Text = "(applies to whichever adapter is selected above)"; return; }
        var sel = SelectedAdapter?.Name;
        if (_editorAdapterName.Length > 0 && sel != null && !_editorAdapterName.Equals(sel, StringComparison.OrdinalIgnoreCase))
            _rememberedAdapterLabel.Text = $"saved: {_editorAdapterName} (saving will change it to {sel})";
        else
            _rememberedAdapterLabel.Text = (sel ?? _editorAdapterName) is { Length: > 0 } n ? $"({n})" : "";
    }

    private void ValidateBox(TextBox box)
    {
        var t = box.Text.Trim();
        bool ok = t.Length == 0 || (box == _mask ? IPv4.TryParseMask(t, out _) : IPv4.TryParse(t, out _));
        box.BackColor = ok || !box.Enabled ? SystemColors.Window : Color.FromArgb(255, 228, 225);
    }

    private void MarkDirty()
    {
        if (_loadingEditor) return;
        SetDirty(true);
    }

    private void SetDirty(bool dirty)
    {
        _dirty = dirty;
        _btnSave.Font = new Font(Font, dirty ? FontStyle.Bold : FontStyle.Regular);
        _btnSave.Text = dirty ? "&Save profile *" : "&Save profile";
        Text = (dirty ? "* " : "") + AppPaths.AppName;
    }

    /// <summary>Asks to save unsaved edits. Returns false if the user cancels.</summary>
    private bool ConfirmLeaveEditor()
    {
        if (!_dirty) return true;
        var name = _name.Text.Trim().Length > 0 ? _name.Text.Trim() : "this profile";
        var r = MessageBox.Show(this, $"Save changes to \"{name}\"?", AppPaths.AppName, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        if (r == DialogResult.Cancel) return false;
        if (r == DialogResult.Yes) return SaveCurrent();
        SetDirty(false);
        return true;
    }

    // ---------------- profile commands ----------------

    private void NewProfile(bool askToSave = true)
    {
        if (askToSave && !ConfirmLeaveEditor()) return;
        _suppressListEvents = true;
        _list.SelectedItems.Clear();
        _suppressListEvents = false;
        var draft = new Profile
        {
            Name = ProfileStore.UniqueName("New profile", _profiles.Select(p => p.Name)),
            IpDhcp = false,
            SubnetMask = IPv4.DefaultMask,
        };
        LoadEditor(draft, isNewDraft: true);
        SetDirty(false);
        _name.Focus();
        _name.SelectAll();
        UpdateListButtons();
    }

    private bool SaveCurrent()
    {
        if (_readOnlyBecauseBroken && !ConfirmOverwriteBroken()) return false;
        var edited = ReadEditor();
        var (errors, warnings) = edited.Validate();
        if (errors.Count > 0)
        {
            MessageBox.Show(this, "Please fix these first:\n\n• " + string.Join("\n• ", errors), AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        if (_profiles.Any(p => p != _current && p.Name.Equals(edited.Name, StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, $"There's already a profile named \"{edited.Name}\". Pick another name.", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _name.Focus();
            return false;
        }

        Profile target;
        if (_current == null)
        {
            target = edited;
            _profiles.Add(target);
        }
        else
        {
            target = _current;
            CopyInto(edited, target);
        }
        if (!Persist()) return false;
        _editorAdapterName = target.AdapterName;
        SetDirty(false);
        _current = target;
        RefreshList(keepSelection: false);
        SelectProfile(target);
        SetStatus($"Saved \"{target.Name}\"." + (warnings.Count > 0 ? "  Note: " + string.Join(" ", warnings) : ""));
        return true;
    }

    private bool ConfirmOverwriteBroken()
    {
        var r = MessageBox.Show(this,
            "profiles.json couldn't be read when the app started. Saving now will replace it with the profiles shown here " +
            "(the unreadable file is kept as profiles.json.bak).\n\nContinue?",
            AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (r != DialogResult.Yes) return false;
        _readOnlyBecauseBroken = false;
        return true;
    }

    private static void CopyInto(Profile from, Profile to)
    {
        to.Name = from.Name; to.IpDhcp = from.IpDhcp; to.IpAddress = from.IpAddress; to.SubnetMask = from.SubnetMask;
        to.Gateway = from.Gateway; to.DnsDhcp = from.DnsDhcp; to.DnsPrimary = from.DnsPrimary; to.DnsSecondary = from.DnsSecondary;
        to.AdapterName = from.AdapterName; to.Notes = from.Notes;
    }

    private void DuplicateSelected()
    {
        var src = SelectedProfiles().FirstOrDefault() ?? _current;
        if (src == null || !ConfirmLeaveEditor()) return;
        var copy = src.Clone();
        copy.Name = ProfileStore.UniqueName(src.Name + " (copy)", _profiles.Select(p => p.Name));
        _profiles.Insert(_profiles.IndexOf(src) + 1, copy);
        if (!Persist()) return;
        RefreshList(keepSelection: false);
        SelectProfile(copy);
        _name.Focus();
        _name.SelectAll();
        SetStatus($"Copied \"{src.Name}\". Rename it and click Save profile.");
    }

    private void DeleteSelected()
    {
        var victims = SelectedProfiles().ToList();
        if (victims.Count == 0) return;
        var what = victims.Count == 1 ? $"\"{victims[0].Name}\"" : $"these {victims.Count} profiles";
        if (MessageBox.Show(this, $"Delete {what}?", AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        int firstIndex = victims.Select(v => _profiles.IndexOf(v)).Min();
        foreach (var v in victims) _profiles.Remove(v);
        if (!Persist()) return;
        SetDirty(false);
        RefreshList(keepSelection: false);
        var next = _profiles.Count == 0 ? null : _profiles[Math.Min(firstIndex, _profiles.Count - 1)];
        if (next != null) SelectProfile(next); else NewProfile(askToSave: false);
        SetStatus($"Deleted {what}.");
    }

    private void MoveSelected(int delta)
    {
        var p = SelectedProfiles().FirstOrDefault();
        if (p == null) return;
        int i = _profiles.IndexOf(p), j = i + delta;
        if (j < 0 || j >= _profiles.Count) return;
        (_profiles[i], _profiles[j]) = (_profiles[j], _profiles[i]);
        Persist();
        RefreshList(keepSelection: true);
    }

    private void SortProfiles()
    {
        _profiles = _profiles.OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        Persist();
        RefreshList(keepSelection: true);
        SetStatus("Profiles sorted A–Z.");
    }

    /// <summary>Saves profiles.json and refreshes the cloud/folder backup.</summary>
    private bool Persist()
    {
        try
        {
            ProfileStore.SaveProfiles(_profiles);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't save {AppPaths.ProfilesFile}:\n\n{ex.Message}", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return false;
        }
        BackupNow(showResult: false);
        return true;
    }

    private void SaveSettings()
    {
        try { ProfileStore.SaveSettings(_settings); }
        catch (Exception ex) { SetStatus("Couldn't save settings: " + ex.Message); }
    }

    private void SetStatus(string text)
    {
        _status.Text = text;
        LogForm.Append(text);
    }
}
