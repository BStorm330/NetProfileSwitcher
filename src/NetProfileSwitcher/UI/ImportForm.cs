using NetProfileSwitcher.Core;

namespace NetProfileSwitcher.UI;

/// <summary>Preview of an import: pick which profiles to bring in and what to do about name clashes.</summary>
public sealed class ImportForm : Form
{
    public enum ConflictMode { Replace, KeepBoth, Skip }

    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill, View = View.Details, CheckBoxes = true, FullRowSelect = true, HeaderStyle = ColumnHeaderStyle.Nonclickable,
    };
    private readonly ComboBox _conflict = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    private readonly Button _ok = new() { Text = "Import", AutoSize = true, DialogResult = DialogResult.OK };

    public ConflictMode Conflict => (ConflictMode)_conflict.SelectedIndex;
    public List<Profile> SelectedProfiles => _list.CheckedItems.Cast<ListViewItem>().Select(i => ((Profile)i.Tag!).Clone()).ToList();

    public ImportForm(ProfileExchange.ImportResult result, IReadOnlyList<Profile> existing)
    {
        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = "Import profiles";
        Icon = AppIcon.Get();
        Size = new Size(760, 520);
        MinimumSize = new Size(560, 380);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = MaximizeBox = false;

        var names = new HashSet<string>(existing.Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
        int clashes = result.Profiles.Count(p => names.Contains(p.Name));

        var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(10) };
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        t.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        t.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(700, 0), Margin = new Padding(3, 0, 3, 8),
            Text = $"Found {result.Profiles.Count} profile(s) in this {result.FormatDescription} file. Untick any you don't want." +
                   (clashes > 0 ? $"  {clashes} have the same name as a profile you already have." : ""),
        }, 0, 0);

        _list.Columns.Add("Name", 200);
        _list.Columns.Add("Settings", 150);
        _list.Columns.Add("Adapter", 130);
        _list.Columns.Add("", 180);
        foreach (var p in result.Profiles)
        {
            bool clash = names.Contains(p.Name);
            var (errors, _) = p.Validate();
            var note = errors.Count > 0 ? "⚠ " + errors[0] : clash ? "same name exists" : "new";
            var item = new ListViewItem(new[] { p.Name, p.Summary, p.AdapterName, note }) { Tag = p, Checked = true };
            if (errors.Count > 0) item.ForeColor = Color.DarkRed;
            else if (clash) item.ForeColor = Color.DarkOrange;
            _list.Items.Add(item);
        }
        t.Controls.Add(_list, 0, 1);

        var selRow = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 4, 0, 4) };
        var all = new LinkLabel { Text = "Select all", AutoSize = true, Margin = new Padding(3, 3, 12, 3) };
        var none = new LinkLabel { Text = "Select none", AutoSize = true, Margin = new Padding(3) };
        all.LinkClicked += (_, _) => { foreach (ListViewItem i in _list.Items) i.Checked = true; };
        none.LinkClicked += (_, _) => { foreach (ListViewItem i in _list.Items) i.Checked = false; };
        selRow.Controls.AddRange(new Control[] { all, none });
        t.Controls.Add(selRow, 0, 2);

        var conflictRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        conflictRow.Controls.Add(new Label { Text = "When a profile with the same name exists:", AutoSize = true, Margin = new Padding(3, 7, 6, 3) });
        _conflict.Items.AddRange(new object[] { "Replace mine with the imported one", "Keep both (imported one gets a new name)", "Skip it (keep mine)" });
        _conflict.SelectedIndex = 1;
        conflictRow.Controls.Add(_conflict);
        t.Controls.Add(conflictRow, 0, 3);

        if (result.Warnings.Count > 0)
        {
            var warn = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Height = 60, Dock = DockStyle.Fill,
                Text = string.Join(Environment.NewLine, result.Warnings),
            };
            t.RowCount++;
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.Controls.Add(warn, 0, 4);
            t.Controls.Add(Buttons(), 0, 5);
        }
        else t.Controls.Add(Buttons(), 0, 4);

        Controls.Add(t);
        AcceptButton = _ok;
        _list.ItemChecked += (_, _) => _ok.Enabled = _list.CheckedItems.Count > 0;
        Resize += (_, _) => _list.Columns[3].Width = Math.Max(120, _list.ClientSize.Width - 200 - 150 - 130 - 4);
    }

    private FlowLayoutPanel Buttons()
    {
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 8, 0, 0) };
        var cancel = new Button { Text = "Cancel", AutoSize = true, DialogResult = DialogResult.Cancel };
        f.Controls.Add(cancel);
        f.Controls.Add(_ok);
        CancelButton = cancel;
        return f;
    }
}
