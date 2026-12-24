using System.Drawing.Drawing2D;

namespace FastFlow.UI;

/// <summary>Picks the colour theme. Every choice is applied right away, so the whole app is the preview.</summary>
internal sealed class ThemePicker : GlassForm
{
    private const int Columns = 4;

    /// <param name="setting">The current theme setting; <paramref name="apply"/> receives each new one.</param>
    private ThemePicker(string setting, Action<string> apply)
    {
        Text = "Theme";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = MaximizeBox = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(24, 20, 24, 20);

        var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill };
        var automatic = new ToggleSwitch
        {
            Text = "Match Windows (Pearl in light mode, Midnight in dark mode)",
            Checked = Palette.All.All(p => p.Name != setting), Margin = new Padding(0, 0, 0, 12),
        };
        layout.Controls.Add(automatic);

        var grid = new TableLayoutPanel { ColumnCount = Columns, AutoSize = true, Margin = Padding.Empty };
        var tiles = Palette.All.Select(p => new ThemeTile(p)).ToList();
        void Choose(string name)
        {
            apply(name);
            foreach (var tile in tiles)
                tile.Chosen = tile.Palette == Theme.Current;
        }
        foreach (var tile in tiles)
        {
            tile.Chosen = tile.Palette == Theme.Current;
            tile.Click += (_, _) =>
            {
                if (automatic.Checked)
                    automatic.Checked = false;
                Choose(tile.Palette.Name);
            };
            grid.Controls.Add(tile);
        }
        // Turning the switch off keeps the colours that are showing.
        automatic.Click += (_, _) => Choose(automatic.Checked ? Theme.Automatic : Theme.Current.Name);
        layout.Controls.Add(grid);

        var done = new PillButton { Text = "Done", Primary = true, DialogResult = DialogResult.OK };
        layout.Controls.Add(Theme.ButtonRow(done));
        Controls.Add(layout);
        AcceptButton = done;
        CancelButton = done;
    }

    public static void Show(IWin32Window owner, string setting, Action<string> apply)
    {
        using var dialog = new ThemePicker(setting, apply);
        dialog.ShowDialog(owner);
    }
}

/// <summary>A small window in the colours of a theme, with its name underneath.</summary>
internal sealed class ThemeTile : RadioButton
{
    private readonly Func<float, bool> _step;
    private Spring _hover = new(0.35f, 0.4f);
    private Spring _ring = new(0.4f, 0.35f);
    private Surface? _backdrop;
    private Surface? _picture;

    public ThemeTile(Palette palette)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Palette = palette;
        Text = palette.Name;
        AutoCheck = false;
        AutoSize = false;
        Size = new Size(138, 118);
        Margin = new Padding(0, 0, 6, 6);
        Cursor = Cursors.Hand;
        _step = Step;
    }

    public Palette Palette { get; }

    public bool Chosen
    {
        get => Checked;
        set
        {
            Checked = value;
            _ring.Target = value ? 1 : 0;
            Animator.Start(_step);
        }
    }

    private bool Step(float dt)
    {
        if (IsDisposed)
            return false;
        var moving = _hover.Step(dt) | _ring.Step(dt);
        Invalidate();
        return moving;
    }

    private void Hover(bool over)
    {
        _hover.Target = over ? 1 : 0;
        Animator.Start(_step);
    }

    protected override void OnMouseEnter(EventArgs e) { Hover(true); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover(false); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Glass.PaintBehind(g, this); // buttons don't get OnPaintBackground calls
        var scale = DeviceDpi / 96f;
        float Px(float value) => value * scale;

        var labelHeight = Px(26);
        var picture = new Size(Width, Math.Max(1, Height - (int)labelHeight));
        if (_picture == null || _picture.Width != picture.Width || _picture.Height != picture.Height)
            DrawPicture(picture, scale);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var inset = Px(6 - 2 * _hover.Value);
        var bounds = new RectangleF(inset, inset, picture.Width - inset * 2, picture.Height - inset * 2);
        using (var path = Theme.RoundedRect(bounds, Px(18)))
        using (var brush = new TextureBrush(_picture!.Bitmap))
        using (var edge = new Pen(Color.FromArgb(40, Theme.Ink), Px(1)))
        {
            g.FillPath(brush, path);
            g.DrawPath(edge, path);
        }
        if (_ring.Value > 0.01f || Focused && ShowFocusCues)
        {
            var strength = Focused && ShowFocusCues ? 1 : Math.Clamp(_ring.Value, 0, 1);
            var gap = Px(1 + 2 * Math.Max(0, _ring.Value));
            using var path = Theme.RoundedRect(RectangleF.Inflate(bounds, gap, gap), Px(18) + gap);
            using var pen = new Pen(Color.FromArgb((int)(255 * strength), Checked ? Theme.Accent : Theme.Muted), Px(2.2f));
            g.DrawPath(pen, path);
        }
        TextRenderer.DrawText(g, Text, Checked ? Theme.SmallMedium : Theme.Small,
            new Rectangle(0, picture.Height, Width, Height - picture.Height), Checked ? Theme.Ink : Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    private void DrawPicture(Size size, float scale)
    {
        Glass.Prepare(ref _backdrop, size);
        Glass.Prepare(ref _picture, size);
        var backdrop = SoftImage.Backdrop(Palette, size.Width, size.Height, 2);
        backdrop.DrawTo(_backdrop!);
        var pane = new RectangleF(18 * scale, 20 * scale, size.Width - 36 * scale, 34 * scale);
        Glass.Render(_picture!, _backdrop!, Point.Empty, backdrop.Blur(6 * scale), Point.Empty, pane, 12 * scale,
            Card.PaneStyle(Palette, scale) with { Bezel = 7 * scale, Refraction = 12 * scale, ShadowSize = 5 * scale });
        using var g = Graphics.FromImage(_picture!.Bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRounded(g, Palette.Ink, new RectangleF(pane.Left + 11 * scale, pane.Top + 10 * scale, 34 * scale, 4 * scale), 2 * scale);
        Theme.FillRounded(g, Palette.Muted, new RectangleF(pane.Left + 11 * scale, pane.Top + 20 * scale, 24 * scale, 4 * scale), 2 * scale);
        Theme.FillRounded(g, Palette.Accent, new RectangleF(pane.Right - 36 * scale, pane.Top + 11 * scale, 26 * scale, 12 * scale), 6 * scale);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _backdrop?.Dispose();
            _picture?.Dispose();
        }
        base.Dispose(disposing);
    }
}
