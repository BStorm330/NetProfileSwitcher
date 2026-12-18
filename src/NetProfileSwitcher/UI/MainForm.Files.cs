using System.Diagnostics;
using NetProfileSwitcher.Core;
using NetProfileSwitcher.Update;

namespace NetProfileSwitcher.UI;

public sealed partial class MainForm
{
    private void ImportProfiles()
    {
        if (!ConfirmLeaveEditor()) return;
        using var dlg = new OpenFileDialog
        {
            Title = "Import profiles (CSV, JSON, or Simple IP Config profiles.ini)",
            Filter = ProfileExchange.OpenFilter,
        };
        if (_settings.BackupFolder.Length > 0 && Directory.Exists(_settings.BackupFolder)) dlg.InitialDirectory = _settings.BackupFolder;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        ProfileExchange.ImportResult result;
        try { result = ProfileExchange.Import(dlg.FileName); }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't read that file:\n\n{ex.Message}", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        if (result.Profiles.Count == 0)
        {
            MessageBox.Show(this, "No profiles were found in that file." + (result.Warnings.Count > 0 ? "\n\n" + string.Join("\n", result.Warnings) : ""),
                AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new ImportForm(result, _profiles);
        if (form.ShowDialog(this) != DialogResult.OK) return;

        int added = 0, replaced = 0, skipped = 0;
        Profile? lastTouched = null;
        foreach (var incoming in form.SelectedProfiles)
        {
            var existing = _profiles.FirstOrDefault(p => p.Name.Equals(incoming.Name, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                _profiles.Add(incoming); added++; lastTouched = incoming;
            }
            else switch (form.Conflict)
            {
                case ImportForm.ConflictMode.Replace:
                    CopyInto(incoming, existing); replaced++; lastTouched = existing; break;
                case ImportForm.ConflictMode.KeepBoth:
                    incoming.Name = ProfileStore.UniqueName(incoming.Name, _profiles.Select(p => p.Name));
                    _profiles.Add(incoming); added++; lastTouched = incoming; break;
                default:
                    skipped++; break;
            }
        }
        if (!Persist()) return;
        RefreshList(keepSelection: false);
        if (lastTouched != null) SelectProfile(lastTouched);
        SetStatus($"Import finished: {added} added, {replaced} replaced, {skipped} skipped.");
    }

    private void ExportProfiles(bool selectedOnly)
    {
        var items = selectedOnly ? SelectedProfiles().ToList() : _profiles.ToList();
        if (selectedOnly && items.Count == 0 && _current != null) items.Add(_current);
        if (items.Count == 0)
        {
            SetStatus(selectedOnly ? "Select one or more profiles to export (Ctrl+click or Shift+click to pick several)." : "There are no profiles to export.");
            return;
        }
        using var dlg = new SaveFileDialog
        {
            Title = items.Count == 1 ? $"Export \"{items[0].Name}\"" : $"Export {items.Count} profiles",
            Filter = ProfileExchange.SaveFilter,
            FileName = items.Count == 1 ? AppPaths.SafeFileName(items[0].Name) : $"NetProfileSwitcher-profiles-{DateTime.Now:yyyy-MM-dd}",
            AddExtension = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            ProfileExchange.Export(dlg.FileName, items);
            SetStatus($"Exported {items.Count} profile(s) to {dlg.FileName}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Export failed:\n\n{ex.Message}", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void BackupNow(bool showResult)
    {
        if (string.IsNullOrWhiteSpace(_settings.BackupFolder))
        {
            if (showResult) ShowOptions();
            return;
        }
        try
        {
            var path = BackupService.Write(_settings, _profiles);
            if (showResult) SetStatus($"Backed up {_profiles.Count} profile(s) to {path}");
        }
        catch (Exception ex)
        {
            SetStatus($"⚠ Backup to {_settings.BackupFolder} failed: {ex.Message}");
        }
    }

    private void ShowOptions()
    {
        using var form = new OptionsForm(_settings);
        if (form.ShowDialog(this) != DialogResult.OK) return;
        bool virtualChanged = form.Result.ShowVirtualAdapters != _settings.ShowVirtualAdapters;
        bool backupChanged = form.Result.BackupFolder != _settings.BackupFolder || form.Result.BackupFormat != _settings.BackupFormat;
        _settings = form.Result;
        _miShowVirtual.Checked = _settings.ShowVirtualAdapters;
        _miMinToTray.Checked = _settings.MinimizeToTray;
        SaveSettings();
        if (virtualChanged) RefreshAdapters();
        if (backupChanged && _settings.BackupFolder.Length > 0) BackupNow(showResult: true);
    }

    private void OpenDataFolder() =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{AppPaths.DataDirectory}\"") { UseShellExecute = true });

    private void CreateShortcut()
    {
        var p = SelectedProfiles().FirstOrDefault() ?? _current;
        if (p == null) { SetStatus("Save the profile first, then create a shortcut for it."); return; }
        var adapter = p.AdapterName.Length > 0 ? p.AdapterName : SelectedAdapter?.Name;
        if (string.IsNullOrEmpty(adapter)) { SetStatus("Select an adapter first."); return; }

        var args = $"--apply \"{p.Name}\"" + (p.AdapterName.Length == 0 ? $" --adapter \"{adapter}\"" : "");
        var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppPaths.SafeFileName($"{p.Name} (IP profile)") + ".lnk");
        try
        {
            var shellType = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("Windows Script Host is not available.");
            dynamic shell = Activator.CreateInstance(shellType)!;
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = AppPaths.ExePath;
            sc.Arguments = args;
            sc.WorkingDirectory = AppPaths.ExeDirectory;
            sc.IconLocation = AppPaths.ExePath + ",0";
            sc.Description = $"Apply IP profile \"{p.Name}\" to {adapter}";
            sc.Save();
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(sc);
            System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            SetStatus($"Desktop shortcut created: {Path.GetFileName(lnk)}. If you move the .exe, make the shortcut again.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't create the shortcut:\n\n{ex.Message}\n\nYou can make one by hand with target:\n\"{AppPaths.ExePath}\" {args}",
                AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        ReleaseInfo? latest;
        try
        {
            latest = await Updater.GetLatestAsync();
            _settings.LastUpdateCheckUtc = DateTime.UtcNow;
            SaveSettings();
        }
        catch (Exception ex)
        {
            if (manual) MessageBox.Show(this, $"Couldn't check for updates:\n\n{ex.Message}", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (latest == null || !Updater.IsNewer(latest))
        {
            _updateLink.Visible = false;
            if (manual) MessageBox.Show(this, $"You have the latest version ({AppInfo.VersionString}).", AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!manual)
        {
            _updateLink.Text = $"Update available: {latest.Tag}";
            _updateLink.Visible = true;
            return;
        }

        var notes = latest.Notes.Length > 600 ? latest.Notes[..600] + "…" : latest.Notes;
        var ask = MessageBox.Show(this,
            $"Version {latest.Tag} is available (you have {AppInfo.VersionString}).\n\n{notes}\n\n" +
            (latest.ExeUrl != null ? "Download and install it now? The app restarts; your profiles are kept." : "Open the download page?"),
            AppPaths.AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (ask != DialogResult.Yes) return;
        if (latest.ExeUrl == null) { Updater.OpenUrl(latest.PageUrl); return; }
        if (!ConfirmLeaveEditor()) return;

        SetBusy(true, $"Downloading {latest.Tag}…");
        try
        {
            var progress = new Progress<int>(pct => _status.Text = $"Downloading {latest.Tag}… {pct}%");
            if (await Updater.DownloadAndSwapAsync(latest, progress))
            {
                SetBusy(false, "Restarting…");
                _dirty = false;
                _exiting = true;
                // Release the single-instance lock before the new copy starts.
                Close();
                _instance.Dispose();
                Updater.RestartUpdated();
                return;
            }
            SetBusy(false, "");
            Updater.OpenUrl(latest.PageUrl);
        }
        catch (Exception ex)
        {
            SetBusy(false, "Update failed.");
            MessageBox.Show(this, $"The update didn't install:\n\n{ex.Message}\n\nYou can download it from the release page instead.",
                AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Updater.OpenUrl(latest.PageUrl);
        }
    }

    private void ShowAbout()
    {
        MessageBox.Show(this,
            $"{AppPaths.AppName}  {AppInfo.VersionString}\n\n" +
            "Save IPv4 settings as profiles and switch adapters between them in one click.\n\n" +
            $"Profiles file:\n{AppPaths.ProfilesFile}\n\n" +
            (_settings.BackupFolder.Length > 0 ? $"Backup folder:\n{_settings.BackupFolder}\n\n" : "Backup: off (File > Backup & options)\n\n") +
            $"Project: {AppInfo.ProjectUrl}",
            "About " + AppPaths.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
    }
}
