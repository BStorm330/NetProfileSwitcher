using System.Text.Json;
using NetProfileSwitcher.Core;

namespace NetProfileSwitcher.UI;

public sealed class OptionsForm : Form
{
    public AppSettings Result { get; private set; }

    private readonly CheckBox _minToTray = new() { Text = "Minimize to the system tray", AutoSize = true };
    private readonly CheckBox _closeToTray = new() { Text = "Closing the window keeps it running in the tray", AutoSize = true };
    private readonly CheckBox _virtual = new() { Text = "Show virtual adapters (VPN, Hyper-V, VMware, Bluetooth…)", AutoSize = true };
    private readonly CheckBox _confirm = new() { Text = "Ask before applying a profile", AutoSize = true };
    private readonly CheckBox _updates = new() { Text = "Check for updates when the app starts", AutoSize = true };
    private readonly TextBox _folder = new() { Width = 380, Anchor = AnchorStyles.Left | AnchorStyles.Right };
    private readonly RadioButton _csv = new() { Text = "CSV (opens in Excel)", AutoSize = true };
    private readonly RadioButton _json = new() { Text = "JSON", AutoSize = true };

    public OptionsForm(AppSettings current)
    {
        // Work on a copy so Cancel really cancels.
        Result = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(current))!;

        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = "Backup & options";
        Icon = AppIcon.Get();
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MinimizeBox = MaximizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var root = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(12), Dock = DockStyle.Fill };

        // ---- backup ----
        var backup = new GroupBox { Text = "Automatic backup", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10) };
        var b = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Dock = DockStyle.Fill };
        b.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        b.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        b.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var explain = new Label
        {
            AutoSize = true, MaximumSize = new Size(560, 0), Margin = new Padding(3, 3, 3, 8),
            Text = "After every change, a full copy of your profiles is written to this folder. Pick a folder inside " +
                   "OneDrive, Google Drive or Dropbox and it's backed up off this PC automatically.\n" +
                   "To restore on a new PC: File > Import profiles… and pick the backup file.",
        };
        b.Controls.Add(explain, 0, 0);
        b.SetColumnSpan(explain, 3);
        _folder.Text = Result.BackupFolder;
        _folder.PlaceholderText = "Backup is off. Choose a folder to turn it on.";
        var browse = new Button { Text = "Browse…", AutoSize = true };
        var cloud = new Button { Text = "Use OneDrive", AutoSize = true };
        var suggestion = BackupService.SuggestCloudFolder();
        cloud.Enabled = suggestion != null;
        cloud.Click += (_, _) => _folder.Text = suggestion ?? "";
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = "Folder for automatic profile backups", UseDescriptionForTitle = true, ShowNewFolderButton = true };
            if (Directory.Exists(_folder.Text)) dlg.InitialDirectory = _folder.Text;
            if (dlg.ShowDialog(this) == DialogResult.OK) _folder.Text = dlg.SelectedPath;
        };
        b.Controls.Add(_folder, 0, 1);
        b.Controls.Add(browse, 1, 1);
        b.Controls.Add(cloud, 2, 1);

        var fmt = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 6, 0, 0) };
        fmt.Controls.Add(new Label { Text = "Format:", AutoSize = true, Margin = new Padding(3, 5, 8, 3) });
        fmt.Controls.Add(_csv);
        fmt.Controls.Add(_json);
        _csv.Checked = Result.BackupFormat != "json";
        _json.Checked = Result.BackupFormat == "json";
        b.Controls.Add(fmt, 0, 2);
        b.SetColumnSpan(fmt, 3);
        var fileHint = new Label
        {
            AutoSize = true, ForeColor = SystemColors.GrayText, Margin = new Padding(3, 4, 3, 0),
            Text = $"File name: {BackupService.BackupFileName("csv")} (one file per PC, so several PCs can share the folder)",
        };
        b.Controls.Add(fileHint, 0, 3);
        b.SetColumnSpan(fileHint, 3);
        backup.Controls.Add(b);
        root.Controls.Add(backup);

        // ---- general ----
        var general = new GroupBox { Text = "General", AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 10), Margin = new Padding(3, 10, 3, 3) };
        var g = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill, WrapContents = false };
        _minToTray.Checked = Result.MinimizeToTray;
        _closeToTray.Checked = Result.CloseToTray;
        _virtual.Checked = Result.ShowVirtualAdapters;
        _confirm.Checked = Result.ConfirmBeforeApply;
        _updates.Checked = Result.CheckForUpdatesOnStartup;
        g.Controls.AddRange(new Control[] { _minToTray, _closeToTray, _virtual, _confirm, _updates });
        general.Controls.Add(g);
        root.Controls.Add(general);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        var ok = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(80, 0) };
        ok.Click += (_, _) => OnOk();
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        root.Controls.Add(buttons);

        Controls.Add(root);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    private void OnOk()
    {
        var folder = _folder.Text.Trim();
        if (folder.Length > 0)
        {
            try
            {
                folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(folder));
                Directory.CreateDirectory(folder);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, $"That backup folder can't be used:\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
        }
        Result.BackupFolder = folder;
        Result.BackupFormat = _json.Checked ? "json" : "csv";
        Result.MinimizeToTray = _minToTray.Checked;
        Result.CloseToTray = _closeToTray.Checked;
        Result.ShowVirtualAdapters = _virtual.Checked;
        Result.ConfirmBeforeApply = _confirm.Checked;
        Result.CheckForUpdatesOnStartup = _updates.Checked;
        DialogResult = DialogResult.OK;
        Close();
    }
}
