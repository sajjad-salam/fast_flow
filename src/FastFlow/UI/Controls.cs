using System.Drawing.Drawing2D;
using System.Numerics;

namespace FastFlow.UI;

/// <summary>A rounded pane of frosted glass, or a <see cref="Solid"/> field for things to read and type in.</summary>
internal class Card : Panel, IGlassHost
{
    /// <summary>Room around the glass for its shadow, in 96-dpi pixels.</summary>
    public const int ShadowRoom = 8;

    private Surface? _surface;
    private (int Version, Point Offset, Palette? Palette) _drawnFor;

    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        BackColor = Color.Transparent;
        Padding = new Padding(20);
        Margin = Padding.Empty;
    }

    /// <summary>An opaque field without a shadow instead of glass.</summary>
    public bool Solid { get; init; }

    /// <summary>Corner radius in 96-dpi pixels.</summary>
    public int Radius { get; set; } = 26;

    public int SurfaceVersion { get; private set; }

    public Surface GetSurface()
    {
        var host = Glass.FindHost(this, out var offset);
        var behind = host?.GetSurface();
        var key = (host?.SurfaceVersion ?? 0, offset, Theme.Current);
        if (_surface != null && _drawnFor == key && _surface.Width == Width && _surface.Height == Height)
            return _surface;

        Glass.Prepare(ref _surface, Size);
        _drawnFor = key;
        SurfaceVersion++;
        if (behind == null)
        {
            using var g = Graphics.FromImage(_surface!.Bitmap);
            g.Clear(Theme.Field);
            return _surface;
        }

        var scale = DeviceDpi / 96f;
        var palette = Theme.Current;
        var shape = new RectangleF(0, 0, Width, Height);
        if (Solid)
        {
            Glass.Render(_surface!, behind, offset, null, Point.Empty, shape, Radius * scale,
                new GlassStyle(palette.Field, 0.97f) { Bezel = 2 * scale, Rim = palette.Dark ? 0.16f : 0 });
            return _surface!;
        }

        var room = ShadowRoom * scale;
        shape.Inflate(-room, -room);
        var form = FindForm() as GlassForm;
        var position = form == null ? Point.Empty : PositionIn(form);
        Glass.Render(_surface!, behind, offset, form?.Frost, position, shape, Radius * scale,
            PaneStyle(palette, scale) with { ShadowSize = room });
        return _surface!;
    }

    /// <summary>Glass of big panes such as cards and popups.</summary>
    public static GlassStyle PaneStyle(Palette palette, float scale) => new(palette.Glass, palette.Glass.A / 255f)
    {
        Bezel = 16 * scale, Refraction = 34 * scale, Rim = palette.Dark ? 0.42f : 0.95f,
        Shadow = palette.Dark ? 0.4f : 0.13f, ShadowSize = ShadowRoom * scale,
    };

    private Point PositionIn(Form form)
    {
        var position = Point.Empty;
        for (Control? c = this; c != null && c != form; c = c.Parent)
            position.Offset(c.Location);
        return position;
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        Glass.Blit(e.Graphics, GetSurface(), ClientRectangle, Point.Empty);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _surface?.Dispose();
            _surface = null;
        }
        base.Dispose(disposing);
    }
}

/// <summary>A borderless text box on a rounded solid field.</summary>
internal sealed class FieldBox : Card, IThemed
{
    private readonly TextBox _box;

    public FieldBox(TextBox box, int width, int height = 0)
    {
        _box = box;
        Solid = true;
        Radius = 14;
        Padding = new Padding(14, 10, 14, 10);
        Margin = new Padding(0, 0, 0, 4);
        box.BorderStyle = BorderStyle.None;
        box.Dock = box.Multiline ? DockStyle.Fill : DockStyle.Top;
        ApplyTheme();
        Controls.Add(box);
        Size = new Size(width, height > 0 ? height : 40);
        Cursor = Cursors.IBeam;
        MouseDown += (_, _) => box.Focus();
    }

    public void ApplyTheme() => (_box.BackColor, _box.ForeColor) = (Theme.Field, Theme.Ink);

    protected override void OnLayout(LayoutEventArgs e)
    {
        // A single-line box has a fixed height; the field wraps it. (Card's constructor lays out before _box is set.)
        if (_box is { Multiline: false })
            Height = _box.PreferredHeight + Padding.Vertical;
        base.OnLayout(e);
    }
}

/// <summary>
/// A capsule of liquid glass: tinted with the accent colour (primary) or clear (secondary). It swells under the
/// pointer, lights up where it is touched and springs back when released.
/// </summary>
internal sealed class PillButton : Button
{
    /// <summary>Room around the capsule to swell into, in 96-dpi pixels.</summary>
    private const float Room = 4;

    private readonly Func<float, bool> _step;
    private Surface? _surface;
    private Spring _hover = new(0.3f, 0);
    private Spring _press = new(0.38f, 0.5f);
    private PointF _pointer;

    public PillButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Font = Theme.BodyMedium;
        Cursor = Cursors.Hand;
        AutoSize = true;
        Margin = new Padding(0, 0, 2, 2);
        _step = Step;
    }

    public bool Primary { get; init; }

    /// <summary>Corner radius in 96-dpi pixels; 0 makes a full capsule.</summary>
    public int Radius { get; init; }

    private float Px(float value) => value * DeviceDpi / 96f;

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        var padX = (Primary ? 20 : 14) + Room;
        return new Size(text.Width + (int)Math.Ceiling(Px(padX * 2)),
            Math.Max((int)Math.Ceiling(Px((Primary ? 40 : 34) + Room * 2)), text.Height + (int)Px(16 + Room * 2)));
    }

    private bool Step(float dt)
    {
        if (IsDisposed)
            return false;
        var moving = _hover.Step(dt) | _press.Step(dt);
        Invalidate();
        return moving;
    }

    private void Animate(float hover, float press)
    {
        _hover.Target = hover;
        _press.Target = press;
        Animator.Start(_step);
    }

    protected override void OnMouseEnter(EventArgs e) { Animate(1, 0); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Animate(0, 0); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Animate(1, 1); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Animate(_hover.Target, 0); base.OnMouseUp(e); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _pointer = e.Location;
        Invalidate();
        base.OnMouseMove(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space)
        {
            _pointer = new PointF(Width / 2f, Height / 2f);
            Animate(_hover.Target, 1);
        }
        base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e) { Animate(_hover.Target, 0); base.OnKeyUp(e); }

    protected override void OnEnabledChanged(EventArgs e)
    {
        // A disabled control gets no MouseLeave, so it would stay lit.
        if (!Enabled)
            Animate(0, 0);
        base.OnEnabledChanged(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var palette = Theme.Current;
        var hover = _hover.Value;
        var press = _press.Value;

        var inset = Math.Max(0.5f, Px(Room - 0.8f * hover - 2.4f * press));
        var bounds = new RectangleF(inset, inset, Width - inset * 2, Height - inset * 2);
        var radius = Radius > 0 ? Px(Radius) + press * Px(2) : bounds.Height / 2;
        var tint = Primary ? palette.Accent : palette.Dark ? Color.White : Theme.Mix(Color.White, palette.Accent, 0.04f);
        var strength = Primary
            ? Enabled ? 0.94f - 0.06f * hover : 0.4f
            : palette.Dark ? 0.1f + 0.05f * hover : 0.5f + 0.2f * hover;
        Glass.Paint(g, this, ref _surface, bounds, radius, new GlassStyle(tint, Enabled || Primary ? strength : strength * 0.5f)
        {
            Bezel = Px(9), Refraction = Px(12 + 10 * press), Rim = (palette.Dark ? 0.5f : Primary ? 0.55f : 1) * (Enabled ? 1 : 0.4f),
            Shadow = Enabled ? palette.Dark ? 0.35f : 0.16f : 0.05f, ShadowSize = Px(Room),
            GlowAt = new Vector2(_pointer.X, _pointer.Y), GlowRadius = Px(70),
            Glow = Math.Clamp((Primary || palette.Dark ? 0.1f : 0.3f) * hover + 0.14f * press, 0, 1),
        });

        if (Focused && ShowFocusCues)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Theme.RoundedRect(RectangleF.Inflate(bounds, -Px(2.5f), -Px(2.5f)), radius - Px(2.5f));
            using var pen = new Pen(Primary ? palette.OnAccent : palette.Muted, Px(1.5f));
            g.DrawPath(pen, path);
        }
        var text = Primary ? Enabled ? palette.OnAccent : Theme.Mix(palette.Ink, palette.Muted, 0.5f)
            : Enabled ? palette.Ink : Theme.Mix(palette.Muted, palette.Top, 0.35f);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
            | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _surface?.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// A check box drawn as an on/off switch. The knob turns into a drop of clear glass while it is held or moving, and
/// stretches with its speed.
/// </summary>
internal sealed class ToggleSwitch : CheckBox
{
    private readonly Func<float, bool> _step;
    private Surface? _track;
    private Surface? _surface;
    private Spring _position = new(0.42f, 0.28f); // 0 = off, 1 = on
    private Spring _lift = new(0.3f, 0.3f); // 0 = resting white knob, 1 = lifted glass drop
    private bool _held;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Cursor = Cursors.Hand;
        AutoSize = true;
        Margin = new Padding(0, 1, 0, 1);
        _step = Step;
    }

    private float Px(float value) => value * DeviceDpi / 96f;

    private SizeF TrackSize => new(Px(42), Px(22));

    public override Size GetPreferredSize(Size proposedSize)
    {
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding);
        return new Size((int)Math.Ceiling(TrackSize.Width + Px(18)) + text.Width,
            (int)Math.Ceiling(Math.Max(TrackSize.Height, text.Height) + Px(10)));
    }

    private bool Step(float dt)
    {
        if (IsDisposed)
            return false;
        _position.Target = Checked ? 1 : 0;
        var away = Math.Abs(_position.Target - _position.Value);
        _lift.Target = _held || away > 0.12f ? 1 : 0;
        var moving = _position.Step(dt) | _lift.Step(dt);
        Invalidate();
        return moving;
    }

    protected override void OnCheckedChanged(EventArgs e)
    {
        if (IsHandleCreated && Visible)
            Animator.Start(_step);
        else
            _position.Snap(Checked ? 1 : 0);
        base.OnCheckedChanged(e);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        _position.Snap(Checked ? 1 : 0);
        base.OnHandleCreated(e);
    }

    private void Hold(bool held)
    {
        _held = held;
        Animator.Start(_step);
    }

    protected override void OnMouseDown(MouseEventArgs e) { Hold(true); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Hold(false); base.OnMouseUp(e); }
    protected override void OnMouseLeave(EventArgs e) { Hold(false); base.OnMouseLeave(e); }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        if (Width <= 0 || Height <= 0)
            return;
        var palette = Theme.Current;
        var size = TrackSize;
        var track = new RectangleF(Px(4), (Height - size.Height) / 2, size.Width, size.Height);
        var faded = Enabled ? 1 : 0.45f;

        var off = palette.Dark ? Color.FromArgb(120, 122, 132) : Color.FromArgb(150, 152, 162);
        var on = Math.Clamp(_position.Value, 0, 1);
        Glass.Paint(g, this, ref _track, track, size.Height / 2,
            new GlassStyle(Theme.Mix(off, palette.Accent, on), (0.45f + 0.5f * on) * faded)
            {
                Bezel = Px(4), Rim = palette.Dark ? 0.2f : 0.1f,
            });

        // The knob is a lens over the track, so the track is what shows through it.
        if (_track != null)
        {
            Glass.Prepare(ref _surface, Size);
            var lift = Math.Clamp(_lift.Value, 0, 1.3f);
            var stretch = Math.Min(Px(6), Math.Abs(_position.Target - _position.Value) * Px(12));
            var height = size.Height - Px(5) + lift * Px(7);
            var width = (size.Height - Px(5)) * 1.35f + lift * Px(6) + stretch;
            var travel = size.Width - Px(5) - (size.Height - Px(5)) * 1.35f;
            var middle = track.Left + size.Width / 2 + (_position.Value - 0.5f) * travel;
            var left = Math.Clamp(middle - width / 2, 1, Math.Max(1, Px(4) * 2 + size.Width - width - 1));
            var knob = new RectangleF(left, (Height - height) / 2, width, height);
            var white = palette.Dark && palette.Accent.GetBrightness() > 0.85f && on > 0.5f ? palette.OnAccent : Color.White;
            Glass.Render(_surface!, _track, Point.Empty, null, Point.Empty, knob, height / 2,
                new GlassStyle(white, Math.Clamp(1 - 0.78f * lift, 0.15f, 1) * (Enabled ? 1 : 0.7f))
                {
                    Bezel = Px(7), Refraction = Px(12) * lift, Rim = 0.3f + 0.6f * Math.Min(1, lift),
                    Shadow = 0.28f, ShadowSize = Px(3),
                });
            Glass.Blit(g, _surface!, ClientRectangle, Point.Empty);
        }

        var textLeft = (int)Math.Ceiling(track.Right + Px(11));
        TextRenderer.DrawText(g, Text, Font, new Rectangle(textLeft, 0, Width - textLeft, Height),
            Enabled ? palette.Ink : palette.Muted,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        if (Focused && ShowFocusCues)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Theme.RoundedRect(RectangleF.Inflate(track, Px(2.5f), Px(2.5f)), size.Height / 2 + Px(2.5f));
            using var pen = new Pen(palette.Muted, Px(1.5f));
            g.DrawPath(pen, path);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _track?.Dispose();
            _surface?.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>One line of text in two tones, like "Save your workspace, <i>restore it in one click</i>".</summary>
internal sealed class TwoToneLabel : Control
{
    private string _strong = "";
    private string _soft = "";

    public TwoToneLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        AutoSize = true;
        Margin = Padding.Empty;
    }

    public string Strong { get => _strong; set { _strong = value; Changed(); } }
    public string Soft { get => _soft; set { _soft = value; Changed(); } }

    private void Changed()
    {
        if (AutoSize)
            Size = GetPreferredSize(Size.Empty);
        Invalidate();
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); Changed(); }

    private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

    public override Size GetPreferredSize(Size proposedSize)
    {
        var strong = TextRenderer.MeasureText(_strong, Font, Size.Empty, Flags);
        var soft = TextRenderer.MeasureText(_soft, Font, Size.Empty, Flags);
        return new Size(strong.Width + soft.Width + 2, Math.Max(strong.Height, soft.Height));
    }

    protected override void OnPaintBackground(PaintEventArgs e) => Glass.PaintBehind(e.Graphics, this);

    protected override void OnPaint(PaintEventArgs e)
    {
        var strong = TextRenderer.MeasureText(e.Graphics, _strong, Font, Size.Empty, Flags);
        TextRenderer.DrawText(e.Graphics, _strong, Font, Point.Empty, Theme.Ink, Flags);
        TextRenderer.DrawText(e.Graphics, _soft, Font, new Point(strong.Width, 0), Theme.Muted, Flags);
    }
}

/// <summary>The FastFlow logo mark.</summary>
internal sealed class LogoMark : Control
{
    public LogoMark()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(30, 30);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => Glass.PaintBehind(e.Graphics, this);

    protected override void OnPaint(PaintEventArgs e) =>
        Theme.DrawLogo(e.Graphics, new RectangleF(0, 0, Width - 1, Height - 1), Theme.Accent, Theme.OnAccent);
}
