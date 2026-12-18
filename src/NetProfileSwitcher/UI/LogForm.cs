using NetProfileSwitcher.Core;

namespace NetProfileSwitcher.UI;

/// <summary>Shows the commands that were run and what Windows answered, for troubleshooting.</summary>
public sealed class LogForm : Form
{
    private static readonly List<string> Lines = new();
    private static readonly object Gate = new();
    private static LogForm? _open;

    private readonly TextBox _box = new()
    {
        Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill,
        Font = new Font("Consolas", 9F), BackColor = SystemColors.Window,
    };

    public static void Append(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        var line = $"{DateTime.Now:HH:mm:ss}  {text}";
        lock (Gate)
        {
            Lines.Add(line);
            if (Lines.Count > 2000) Lines.RemoveRange(0, 500);
        }
        var f = _open;
        if (f != null && f.IsHandleCreated && !f.IsDisposed)
            f.BeginInvoke(() => f._box.AppendText(line.Replace("\n", Environment.NewLine) + Environment.NewLine));
    }

    public static void ShowLog(IWin32Window owner)
    {
        if (_open != null && !_open.IsDisposed) { _open.Activate(); return; }
        _open = new LogForm();
        _open.Show(owner);
    }

    private LogForm()
    {
        Font = new Font("Segoe UI", 9F);
        AutoScaleDimensions = new SizeF(7F, 15F);
        AutoScaleMode = AutoScaleMode.Font;
        Text = "Activity log";
        Icon = AppIcon.Get();
        Size = new Size(820, 420);
        StartPosition = FormStartPosition.CenterParent;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        var close = new Button { Text = "Close", AutoSize = true };
        var copy = new Button { Text = "Copy all", AutoSize = true };
        var clear = new Button { Text = "Clear", AutoSize = true };
        close.Click += (_, _) => Close();
        copy.Click += (_, _) => { if (_box.TextLength > 0) Clipboard.SetText(_box.Text); };
        clear.Click += (_, _) => { lock (Gate) Lines.Clear(); _box.Clear(); };
        bar.Controls.AddRange(new Control[] { close, copy, clear });
        Controls.Add(_box);
        Controls.Add(bar);

        lock (Gate) _box.Text = string.Join(Environment.NewLine, Lines.Select(l => l.Replace("\n", Environment.NewLine))) + Environment.NewLine;
        Shown += (_, _) => { _box.SelectionStart = _box.TextLength; _box.ScrollToCaret(); };
        FormClosed += (_, _) => _open = null;
    }
}
