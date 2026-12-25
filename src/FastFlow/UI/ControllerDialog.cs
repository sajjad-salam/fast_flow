using FastFlow.Core;
using FastFlow.Models;

namespace FastFlow.UI;

/// <summary>Picks the app that opens together with Steam Big Picture when a controller is connected, and how it opens.</summary>
internal sealed class ControllerDialog : GlassForm
{
    /// <param name="App">Null for Steam only.</param>
    public sealed record Result(WindowEntry? App);

    /// <summary>One choice: nothing, an app that was set up before (or browsed to), or a window that is open now.</summary>
    private sealed record AppItem(string Text, WindowEntry? Entry = null, WindowInfo? Window = null)
    {
        public override string ToString() => Text;
    }

    private readonly ComboBox _app;
    private readonly ComboBox _state;

    private ControllerDialog(WindowEntry? current)
    {
        Text = "When a controller connects";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(24, 20, 24, 20);

        var layout = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Fill };
        void AddRow(Control control, int span = 2)
        {
            layout.Controls.Add(control, 0, layout.RowCount++);
            layout.SetColumnSpan(control, span);
        }
        Label Heading(string text) =>
            new() { Text = text, AutoSize = true, Font = Theme.BodyMedium, Margin = new Padding(0, 14, 0, 8) };

        AddRow(new Label
        {
            Text = "Steam opens in Big Picture Mode. This app opens and closes along with it.\n"
                   + "Open the app first to find it in the list, or browse for its .exe.",
            AutoSize = true, Margin = Padding.Empty,
        });

        AddRow(Heading("App to open:"));
        _app = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = 320, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0),
        };
        _app.Items.Add(new AppItem("None (only Steam)"));
        _app.SelectedIndex = 0;
        if (current != null)
            _app.SelectedIndex = _app.Items.Add(new AppItem(current.ProcessName, Entry: current));
        foreach (var window in WindowEnumerator.GetAppWindows()
                     .Where(w => !string.Equals(w.ExecutablePath, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)
                                 && !w.ProcessName.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase))
                     .DistinctBy(w => w.ClassName == "CabinetWClass" ? w.Title : w.ExecutablePath, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(w => w.ProcessName, StringComparer.OrdinalIgnoreCase))
        {
            _app.Items.Add(new AppItem(
                window.ClassName == "CabinetWClass" ? $"Folder: {window.Title}" : $"{window.ProcessName}  (open now)", Window: window));
        }
        var browse = new PillButton { Text = "Browse...", Margin = Padding.Empty, Anchor = AnchorStyles.Left };
        browse.Click += (_, _) => Browse();
        AddRow(_app, span: 1);
        layout.Controls.Add(browse, 1, layout.GetRow(_app));

        AddRow(Heading("Open it:"));
        _state = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 320, Margin = Padding.Empty };
        _state.Items.Add("Maximized (behind Big Picture)");
        _state.Items.Add("Minimized");
        _state.SelectedIndex = current?.State == Models.WindowState.Minimized ? 1 : 0;
        AddRow(_state);

        void ShowState() => _state.Enabled = _app.SelectedIndex > 0;
        _app.SelectedIndexChanged += (_, _) => ShowState();
        ShowState();

        var ok = new PillButton { Text = "OK", Primary = true, DialogResult = DialogResult.OK };
        var cancel = new PillButton { Text = "Cancel", DialogResult = DialogResult.Cancel };
        AddRow(Theme.ButtonRow(ok, cancel));

        Controls.Add(layout);
        AcceptButton = ok;
        CancelButton = cancel;
    }

    private void Browse()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choose an app", Filter = "Apps (*.exe)|*.exe",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        var name = Path.GetFileNameWithoutExtension(dialog.FileName);
        _app.SelectedIndex = _app.Items.Add(new AppItem(name,
            Entry: new WindowEntry { ProcessName = name, ExecutablePath = dialog.FileName }));
    }

    private Result GetResult()
    {
        var item = (AppItem)_app.SelectedItem!;
        var entry = item.Window != null ? WorkflowCapturer.DescribeApp(item.Window) : item.Entry;
        if (entry != null)
            entry.State = _state.SelectedIndex == 1 ? Models.WindowState.Minimized : Models.WindowState.Maximized;
        return new Result(entry);
    }

    /// <summary>Returns the choice, or null if cancelled.</summary>
    public static Result? Show(IWin32Window owner, WindowEntry? current)
    {
        using var dialog = new ControllerDialog(current);
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.GetResult() : null;
    }
}
