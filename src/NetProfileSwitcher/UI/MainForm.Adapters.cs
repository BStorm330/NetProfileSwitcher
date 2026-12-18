using System.Diagnostics;
using NetProfileSwitcher.Core;
using NetProfileSwitcher.Network;

namespace NetProfileSwitcher.UI;

public sealed partial class MainForm
{
    private AdapterInfo? SelectedAdapter => _adapterCombo.SelectedItem as AdapterInfo;

    private void RefreshAdapters(string? preferName = null)
    {
        var keep = preferName ?? SelectedAdapter?.Name;
        try
        {
            _adapters = AdapterService.GetAdapters(_settings.ShowVirtualAdapters);
        }
        catch (Exception ex)
        {
            _adapters = new List<AdapterInfo>();
            SetStatus("Couldn't list network adapters: " + ex.Message);
        }

        _adapterCombo.BeginUpdate();
        _adapterCombo.Items.Clear();
        foreach (var a in _adapters) _adapterCombo.Items.Add(a);
        _adapterCombo.EndUpdate();

        var match = _adapters.FirstOrDefault(a => a.Name.Equals(keep, StringComparison.OrdinalIgnoreCase))
                    ?? _adapters.FirstOrDefault(a => a.IsUp && !a.IsVirtual)
                    ?? _adapters.FirstOrDefault();
        if (match != null) _adapterCombo.SelectedItem = match;
        if (_adapters.Count == 0) ShowAdapterInfo();
        _btnApply.Enabled = _adapters.Count > 0 && !_busy;
    }

    private bool SelectAdapterByName(string name, bool quietIfMissing)
    {
        var a = _adapters.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (a != null)
        {
            _adapterCombo.SelectedItem = a;
            return true;
        }
        if (!quietIfMissing)
            SetStatus($"This profile's adapter \"{name}\" isn't on this PC right now (unplugged or renamed?). Apply will use the adapter selected above.");
        return false;
    }

    private void ShowAdapterInfo()
    {
        var a = SelectedAdapter;
        if (a == null)
        {
            foreach (var box in new[] { _infoStatus, _infoMac, _infoMode, _infoDhcp, _infoIp, _infoGateway, _infoDns, _infoHardware }) box.Text = "";
            _infoStatus.Text = "No network adapters found. Try View > Show virtual adapters, or plug the adapter in and press F5.";
            return;
        }
        _infoStatus.Text = a.StatusText;
        _infoMac.Text = a.Mac;
        _infoMode.Text = (a.IpDhcp ? "DHCP (automatic)" : "Static IP") + (a.IpDhcp ? "" : a.DnsDhcp ? "" : "") +
                         (a.FromSavedConfig ? "   · saved settings (adapter not connected)" : "");
        _infoDhcp.Text = a.IpDhcp ? (a.DhcpServer.Length > 0 ? a.DhcpServer : "—") : "—";
        _infoIp.Text = a.Addresses.Count == 0
            ? (a.IpDhcp ? "none yet (waiting for DHCP)" : "none")
            : string.Join(",  ", a.Addresses.Select(x => IPv4.TryMaskToPrefix(x.Mask, out int p) ? $"{x.Ip} /{p}  ({x.Mask})" : x.Ip));
        _infoGateway.Text = a.Gateways.Count == 0 ? "none" : string.Join(", ", a.Gateways);
        _infoDns.Text = (a.DnsServers.Count == 0 ? "none" : string.Join(", ", a.DnsServers)) + (a.DnsDhcp ? "   (automatic)" : "   (static)");
        _infoHardware.Text = $"{a.Description}   ·   interface #{a.Index}" + (a.IsVirtual ? "   ·   virtual" : "");
    }

    private void PullFromAdapter()
    {
        var a = SelectedAdapter;
        if (a == null) return;
        _loadingEditor = true;
        _ipDhcp.Checked = a.IpDhcp;
        _ipStatic.Checked = !a.IpDhcp;
        var first = a.Addresses.FirstOrDefault();
        _ip.Text = a.IpDhcp ? "" : first.Ip ?? "";
        _mask.Text = a.IpDhcp ? "" : first.Mask ?? "";
        _gateway.Text = a.IpDhcp ? "" : a.Gateways.FirstOrDefault() ?? "";
        bool dnsAuto = a.IpDhcp && a.DnsDhcp;
        _dnsDhcp.Checked = dnsAuto;
        _dnsStatic.Checked = !dnsAuto;
        _dns1.Text = dnsAuto ? "" : a.DnsServers.ElementAtOrDefault(0) ?? "";
        _dns2.Text = dnsAuto ? "" : a.DnsServers.ElementAtOrDefault(1) ?? "";
        _loadingEditor = false;
        UpdateEditorEnabled();
        SetDirty(true);
        SetStatus($"Copied the current settings of \"{a.Name}\" into the fields. Click Save profile to keep them.");
    }

    // ---------------- apply ----------------

    private async Task ApplyEditorAsync()
    {
        var adapter = SelectedAdapter;
        if (adapter == null) { SetStatus("Select a network adapter first."); return; }
        var p = ReadEditor();
        await ApplyAsync(p, adapter, interactive: true);
    }

    private async Task ApplyFromTrayAsync(Profile p)
    {
        var adapter = (p.AdapterName.Length > 0 ? _adapters.FirstOrDefault(a => a.Name.Equals(p.AdapterName, StringComparison.OrdinalIgnoreCase)) : null)
                      ?? (p.AdapterName.Length == 0 ? SelectedAdapter : null);
        if (adapter == null)
        {
            _tray.ShowBalloonTip(5000, AppPaths.AppName, $"Adapter \"{p.AdapterName}\" for \"{p.Name}\" isn't on this PC right now.", ToolTipIcon.Warning);
            return;
        }
        await ApplyAsync(p, adapter, interactive: Visible);
    }

    private async Task ApplyAsync(Profile p, AdapterInfo adapter, bool interactive)
    {
        if (_busy) return;
        if (!Elevation.IsAdministrator)
        {
            MessageBox.Show(this, "Changing IP settings needs administrator rights. Use \"Restart as administrator\" at the top of the window.",
                AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var (errors, warnings) = p.Validate();
        if (errors.Count > 0)
        {
            MessageBox.Show(this, "Can't apply yet:\n\n• " + string.Join("\n• ", errors), AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (interactive && warnings.Count > 0 &&
            MessageBox.Show(this, string.Join("\n", warnings) + "\n\nApply anyway?", AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        if (interactive && _settings.ConfirmBeforeApply &&
            MessageBox.Show(this, $"Apply \"{p.Name}\" ({p.Summary}) to {adapter.Name}?", AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        SetBusy(true, $"Applying \"{p.Name}\" to {adapter.Name}…");
        ApplyResult result;
        try
        {
            result = await Task.Run(() => NetshApplier.Apply(p, adapter, LogForm.Append));
        }
        catch (Exception ex)
        {
            result = new ApplyResult(false, ex.Message, ex.ToString());
        }
        SetBusy(false, result.Success ? "✔ " + result.Message : "✖ Apply failed. See View > Activity log for details.");
        _settings.LastAdapterName = adapter.Name;

        if (!Visible || WindowState == FormWindowState.Minimized)
            _tray.ShowBalloonTip(4000, AppPaths.AppName, result.Success ? result.Message : "Apply failed: " + result.Message,
                result.Success ? ToolTipIcon.Info : ToolTipIcon.Error);
        else if (!result.Success)
            MessageBox.Show(this, result.Message, AppPaths.AppName + ": apply failed", MessageBoxButtons.OK, MessageBoxIcon.Error);

        await Task.Delay(800); // give Windows a moment before re-reading
        RefreshAdapters();
    }

    private async Task RunDhcpToolAsync(bool release, bool renew)
    {
        var a = SelectedAdapter;
        if (a == null || _busy) return;
        if (!a.IpDhcp)
        {
            SetStatus($"{a.Name} uses a static IP; release/renew only works with DHCP.");
            return;
        }
        var verb = release && renew ? "Releasing and renewing" : release ? "Releasing" : "Renewing";
        SetBusy(true, $"{verb} the DHCP lease on {a.Name}…");
        var output = await Task.Run(() =>
        {
            var log = new List<string>();
            if (release) { var r = NetTools.Release(a.Name); log.Add(r.Succeeded ? "Released." : "Release: " + r.Output); }
            if (renew) { var r = NetTools.Renew(a.Name); log.Add(r.Succeeded ? "Renewed." : "Renew: " + (r.TimedOut ? "no answer from a DHCP server (timed out)" : r.Output)); }
            return string.Join(" ", log);
        });
        LogForm.Append(output);
        SetBusy(false, $"{a.Name}: {Shorten(output)}");
        RefreshAdapters();
    }

    private async Task FlushDnsAsync()
    {
        SetBusy(true, "Flushing the DNS cache…");
        var r = await Task.Run(NetTools.FlushDns);
        SetBusy(false, r.Succeeded ? "DNS cache flushed." : "Flush DNS failed: " + Shorten(r.Output));
    }

    private static string Shorten(string s)
    {
        var one = string.Join(" ", s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        return one.Length > 160 ? one[..160] + "…" : one;
    }

    private void SetBusy(bool busy, string status)
    {
        _busy = busy;
        UseWaitCursor = busy;
        _btnApply.Enabled = !busy && _adapters.Count > 0;
        _btnApply.Text = busy ? "  Applying…  " : "  &Apply to adapter  ";
        _btnPull.Enabled = _btnRefresh.Enabled = _adapterCombo.Enabled = !busy;
        SetStatus(status);
    }

    private void RestartElevated()
    {
        if (!ConfirmLeaveEditor()) return;
        try
        {
            Process.Start(new ProcessStartInfo(AppPaths.ExePath) { UseShellExecute = true, Verb = "runas" });
            ExitApp();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            SetStatus("Restart as administrator was cancelled.");
        }
    }

    // ---------------- window / tray ----------------

    private void HideToTray()
    {
        Hide();
        _tray.Visible = true;
    }

    private void ShowFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
        RefreshAdapters();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    private void RestoreWindowBounds()
    {
        if (_settings.WindowWidth < MinimumSize.Width || _settings.WindowHeight < MinimumSize.Height) { ApplySplitter(); return; }
        var rect = new Rectangle(_settings.WindowX, _settings.WindowY, _settings.WindowWidth, _settings.WindowHeight);
        if (Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(rect) && s.WorkingArea.Contains(rect.Location + new Size(40, 10))))
        {
            StartPosition = FormStartPosition.Manual;
            Bounds = rect;
        }
        ApplySplitter();
    }

    private void ApplySplitter()
    {
        try { _split.SplitterDistance = _settings.SplitterDistance > 150 ? _settings.SplitterDistance : LogicalToDeviceUnits(300); }
        catch { /* out of range on tiny windows */ }
        ResizeListColumns();
    }

    private void SaveWindowBounds()
    {
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _settings.WindowX = b.X; _settings.WindowY = b.Y; _settings.WindowWidth = b.Width; _settings.WindowHeight = b.Height;
        _settings.SplitterDistance = _split.SplitterDistance;
    }
}
