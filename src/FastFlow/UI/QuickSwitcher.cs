namespace FastFlow.UI;

/// <summary>
/// A keyboard-first popup, opened from anywhere with the quick switcher shortcut: type a few letters of a
/// workflow (or an action), press Enter. The workflow you came from is listed first, so the shortcut followed
/// by Enter switches back to it. Closes on Esc, on a second press of the shortcut, or when it loses focus.
/// </summary>
internal sealed class QuickSwitcher : GlassForm
{
    /// <summary>One row: <paramref name="Badge"/> is shown as a key cap on the right (e.g. the workflow's shortcut).</summary>
    public sealed record Item(string Title, string Detail, string Badge, Action Run)
    {
        public override string ToString() => Title;
    }

    private const int PanelWidth = 560;
    private const int RowHeight = 56;
    private const int MaxRows = 8;
    private const int Gutter = 18;

    /// <summary>Room around the glass for its shadow.</summary>
    private const int Margins = 26;

    private static QuickSwitcher? _open;

    private readonly IReadOnlyList<Item> _items;
    private readonly TextBox _search = new() { Font = Theme.Heading, PlaceholderText = "Type a workflow name..." };
    private readonly FieldBox _field;
    private readonly GlassList _list = new() { TabStop = false, HoverSelects = true };
    private readonly Label _empty = new()
    {
        Text = "Nothing matches – press Esc to close.", BackColor = Color.Transparent, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(16, 0, 0, 0), Visible = false,
    };
    private readonly Label _footer = new()
    {
        Text = "↑ ↓  choose   ·   Enter  run   ·   Esc  close", BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.Small,
        TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(4, 0, 0, 0),
    };
    private readonly Rectangle _workArea;
    private readonly Func<float, bool> _step;
    private Spring _height = new(0.34f, 0.2f, 0.3f);
    private Spring _fade = new(0.22f, 0);
    private Surface? _screen;
    private SoftImage? _screenBlur;
    private bool _done;

    /// <summary>Opens the switcher, or closes it if it is already open (pressing the shortcut again).</summary>
    public static void Toggle(IReadOnlyList<Item> items)
    {
        if (_open is { IsDisposed: false })
        {
            _open.Close();
            return;
        }
        _open = new QuickSwitcher(items);
        _open.Show();
        _open.Activate();
        _open._search.Focus();
    }

    private QuickSwitcher(IReadOnlyList<Item> items)
    {
        _items = items;
        _step = Step;
        Text = "FastFlow";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;
        StartPosition = FormStartPosition.Manual;

        // Open on the monitor with the mouse, so the window is created at that monitor's DPI.
        _workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(_workArea.Left + _workArea.Width / 4, _workArea.Top + _workArea.Height / 5);
        Size = new Size(PanelWidth + 2 * Margins, 200);
        Opacity = 0;

        _field = new FieldBox(_search, PanelWidth - 2 * Gutter);
        _search.TextChanged += (_, _) => Filter();
        _list.DrawItem = DrawItem;
        _list.ItemClick += _ => RunSelected();
        Controls.AddRange(new Control[] { _field, _list, _empty, _footer });

        Load += (_, _) =>
        {
            _list.ItemHeight = LogicalToDeviceUnits(RowHeight);
            CaptureScreen();
            Filter();
            _height.Snap(_height.Target);
            _fade.Target = 1;
            LayoutPanel();
            Animator.Start(_step);
        };
        MouseDown += (_, _) => Close(); // only the margin around the panel is not covered by something else
        Deactivate += (_, _) => { if (!_done) Close(); };
        FormClosed += (_, _) => { if (_open == this) _open = null; };
    }

    /// <summary>
    /// Takes a picture of the screen where the panel will be. That is what the glass blurs and bends, and what is
    /// shown around its rounded corners; it is only kept while the switcher is open.
    /// </summary>
    private void CaptureScreen()
    {
        var size = new Size(LogicalToDeviceUnits(PanelWidth + 2 * Margins), PanelHeight(MaxRows) + LogicalToDeviceUnits(2 * Margins));
        Location = new Point(_workArea.Left + (_workArea.Width - size.Width) / 2,
            _workArea.Top + _workArea.Height / 5 - LogicalToDeviceUnits(Margins));
        _screen = new Surface(size.Width, size.Height);
        try
        {
            using var g = Graphics.FromImage(_screen.Bitmap);
            g.CopyFromScreen(Location, Point.Empty, size);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            SoftImage.Backdrop(Theme.Current, size.Width, size.Height).DrawTo(_screen);
        }
        for (var i = 0; i < _screen.Pixels.Length; i++)
            _screen.Pixels[i] |= unchecked((int)0xFF000000); // screen copies have no alpha
        _screenBlur = SoftImage.From(_screen, 8).Blur(LogicalToDeviceUnits(26));
    }

    protected override SoftImage RenderSurface(Surface surface)
    {
        if (_screen == null || _screenBlur == null)
            return base.RenderSurface(surface);
        var scale = DeviceDpi / 96f;
        var margin = Margins * scale;
        var palette = Theme.Current;
        // Anything can be behind the panel, so its glass is milkier than a card's to keep the text readable.
        Glass.Render(surface, _screen, Point.Empty, _screenBlur, Point.Empty,
            new RectangleF(margin, margin, surface.Width - 2 * margin, surface.Height - 2 * margin), 30 * scale,
            Card.PaneStyle(palette, scale) with
            {
                Tint = Theme.Mix(palette.Top, palette.Field, 0.5f), TintAlpha = palette.Dark ? 0.84f : 0.87f,
                Bezel = 20 * scale, Refraction = 46 * scale, Shadow = palette.Dark ? 0.5f : 0.28f, ShadowSize = margin,
            });
        return _screenBlur;
    }

    private bool Step(float dt)
    {
        if (IsDisposed)
            return false;
        var growing = _height.Step(dt);
        var fading = _fade.Step(dt);
        Opacity = Math.Clamp(_fade.Value, 0, 1);
        LayoutPanel();
        return growing || fading;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _screen?.Dispose();
        base.Dispose(disposing);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                Close();
                return true;
            case Keys.Enter:
                RunSelected();
                return true;
            case Keys.Down:
            case Keys.Tab:
                MoveSelection(+1);
                return true;
            case Keys.Up:
            case Keys.Shift | Keys.Tab:
                MoveSelection(-1);
                return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void MoveSelection(int step)
    {
        if (_list.Items.Count == 0)
            return;
        _list.SelectedIndex = (_list.SelectedIndex + step + _list.Items.Count) % _list.Items.Count;
    }

    private void RunSelected()
    {
        if (_list.SelectedItem is not Item item)
            return;
        _done = true;
        Close();
        item.Run();
    }

    private void Filter()
    {
        var query = _search.Text.Trim();
        var matches = query.Length == 0
            ? _items
            : _items.Select(item => (Item: item, Score: Score(item.Title, query)))
                .Where(m => m.Score > 0)
                .OrderByDescending(m => m.Score) // stable: equal matches keep their order (most recent first)
                .Select(m => m.Item)
                .ToList();

        _list.Items = matches.ToList();
        _list.SelectedIndex = _list.Items.Count > 0 ? 0 : -1;
        _height.Target = PanelHeight(_list.Items.Count);
        Animator.Start(_step);
    }

    private int PanelHeight(int items) =>
        LogicalToDeviceUnits(Gutter + 10 + 6 + 26 + 10) + _field.Height + Math.Clamp(items, 1, MaxRows) * _list.ItemHeight;

    /// <summary>How well <paramref name="query"/> matches a title: prefix, word start, anywhere, or letters in order.</summary>
    private static int Score(string title, string query)
    {
        if (title.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            return 4;
        var words = title.Split(new[] { ' ', '-', '_', '.', '(', '“' }, StringSplitOptions.RemoveEmptyEntries);
        if (words.Any(w => w.StartsWith(query, StringComparison.OrdinalIgnoreCase)))
            return 3;
        if (title.Contains(query, StringComparison.OrdinalIgnoreCase))
            return 2;

        var position = 0;
        foreach (var c in query)
        {
            if (char.IsWhiteSpace(c))
                continue;
            position = title.IndexOf(c.ToString(), position, StringComparison.OrdinalIgnoreCase);
            if (position < 0)
                return 0;
            position++;
        }
        return 1;
    }

    /// <summary>Lays the panel out in device pixels at its current height, which springs as rows come and go.</summary>
    private void LayoutPanel()
    {
        int Px(int value) => LogicalToDeviceUnits(value);
        var margin = Px(Margins);
        var gutter = margin + Px(Gutter);
        var width = Px(PanelWidth + 2 * Margins);
        var height = (int)MathF.Round(_height.Value);

        ClientSize = new Size(width, height + 2 * margin);
        _field.SetBounds(gutter, gutter, width - 2 * gutter, _field.Height);
        _footer.SetBounds(gutter, margin + height - Px(36), width - 2 * gutter, Px(26));
        var listTop = _field.Bottom + Px(10);
        var listBounds = new Rectangle(gutter - Px(6), listTop, width - 2 * gutter + Px(12), Math.Max(1, _footer.Top - Px(6) - listTop));
        _list.Bounds = listBounds;
        _empty.Bounds = listBounds with { Height = Math.Min(listBounds.Height, _list.ItemHeight) };
        _list.Visible = _list.Items.Count > 0;
        _empty.Visible = !_list.Visible;
    }

    private void DrawItem(Graphics g, Rectangle bounds, object entry)
    {
        var item = (Item)entry;
        int Px(int value) => LogicalToDeviceUnits(value);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var row = Rectangle.Inflate(bounds, -Px(4), -Px(2));

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine
                                      | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        var left = row.Left + Px(14);
        var right = row.Right - Px(12);

        if (item.Badge.Length > 0)
        {
            var size = TextRenderer.MeasureText(g, item.Badge, Theme.SmallMedium, Size.Empty, TextFormatFlags.NoPadding);
            var cap = new Rectangle(right - size.Width - Px(16), row.Top + (row.Height - Px(24)) / 2, size.Width + Px(16), Px(24));
            Theme.FillRounded(g, Theme.Chip, cap, Px(7));
            TextRenderer.DrawText(g, item.Badge, Theme.SmallMedium, cap, Theme.Ink,
                flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            right = cap.Left - Px(10);
        }

        var titleHeight = TextRenderer.MeasureText(g, "Ag", Theme.BodyMedium, Size.Empty, flags).Height;
        var detailHeight = TextRenderer.MeasureText(g, "Ag", Theme.Small, Size.Empty, flags).Height;
        var top = row.Top + (row.Height - titleHeight - Px(3) - detailHeight) / 2;
        TextRenderer.DrawText(g, item.Title, Theme.BodyMedium, new Rectangle(left, top, right - left, titleHeight), Theme.Ink, flags);
        TextRenderer.DrawText(g, item.Detail, Theme.Small,
            new Rectangle(left, top + titleHeight + Px(3), right - left, detailHeight), Theme.Muted, flags);
    }
}
