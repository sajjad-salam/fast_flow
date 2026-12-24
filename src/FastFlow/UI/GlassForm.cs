using System.Reflection;

namespace FastFlow.UI;

/// <summary>A control whose colours have to be set again when the theme changes.</summary>
internal interface IThemed
{
    void ApplyTheme();
}

/// <summary>
/// Base of FastFlow's windows: paints the theme's backdrop, lets the controls on it show through to it, follows
/// theme changes, and makes dialogs spring into view.
/// </summary>
internal class GlassForm : Form, IGlassHost
{
    private Surface? _surface;
    private SoftImage? _frost;
    private bool _dirty = true;
    private Spring _pop = new(0.36f, 0.22f);
    private int _restingTop;

    public GlassForm()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Theme.Apply(this);
        Theme.Changed += OnThemeChanged;
    }

    public int SurfaceVersion { get; private set; }

    /// <summary>The backdrop as seen through frosted glass.</summary>
    public SoftImage Frost
    {
        get
        {
            GetSurface();
            return _frost!;
        }
    }

    public Surface GetSurface()
    {
        var size = new Size(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height));
        if (_dirty || _surface == null || _surface.Width != size.Width || _surface.Height != size.Height)
        {
            Glass.Prepare(ref _surface, size);
            _frost = RenderSurface(_surface!);
            _dirty = false;
            SurfaceVersion++;
        }
        return _surface!;
    }

    /// <summary>Draws the window's background and returns a blurred version of it.</summary>
    protected virtual SoftImage RenderSurface(Surface surface)
    {
        var backdrop = SoftImage.Backdrop(Theme.Current, surface.Width, surface.Height);
        backdrop.DrawTo(surface);
        return backdrop.Blur(28 * DeviceDpi / 96f);
    }

    /// <summary>Redraws the background and everything on it.</summary>
    protected void InvalidateSurface()
    {
        _dirty = true;
        Invalidate(true);
    }

    protected override void OnPaintBackground(PaintEventArgs e) =>
        Glass.Blit(e.Graphics, GetSurface(), ClientRectangle, Point.Empty);

    protected override void OnClientSizeChanged(EventArgs e)
    {
        base.OnClientSizeChanged(e);
        // The backdrop stretches with the window, so everything that shows it has to follow.
        Invalidate(true);
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        // Panels on the window, and the labels in them, inherit this and so show the backdrop.
        if (e.Control is Panel and not Card)
            e.Control.BackColor = Color.Transparent;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        BufferPanels(this);
        ApplyTheme();
        if (FormBorderStyle == FormBorderStyle.FixedDialog && Animator.Enabled)
        {
            Opacity = 0;
            _restingTop = Top;
            _pop.Target = 1;
            Animator.Start(Pop);
        }
    }

    private bool Pop(float dt)
    {
        if (IsDisposed)
            return false;
        var moving = _pop.Step(dt);
        Opacity = Math.Clamp(_pop.Value * 1.4f, 0, 1);
        Top = _restingTop + (int)MathF.Round((1 - _pop.Value) * 26 * DeviceDpi / 96f);
        return moving;
    }

    private void OnThemeChanged()
    {
        if (IsDisposed)
            return;
        ApplyTheme();
        InvalidateSurface();
    }

    /// <summary>Sets the colours of the window and its controls from the current theme.</summary>
    protected virtual void ApplyTheme()
    {
        BackColor = Theme.Background;
        ForeColor = Theme.Ink;
        if (IsHandleCreated)
            Theme.StyleTitleBar(this);
        Theme.StyleControls(this);
        _dirty = true;
    }

    /// <summary>Layout panels aren't double buffered by default, which shows as flicker over the backdrop.</summary>
    private static void BufferPanels(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            if (control is Panel or DataGridView)
                typeof(Control).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(control, true);
            BufferPanels(control);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Theme.Changed -= OnThemeChanged;
            _surface?.Dispose();
            _surface = null;
        }
        base.Dispose(disposing);
    }
}

/// <summary>Cross-fades from one theme to the next by fading out a picture of the old one.</summary>
internal sealed class ThemeTransition : Form
{
    private readonly Bitmap _before;
    private Spring _fade = new(0.55f, 0);

    private ThemeTransition(Rectangle area, Bitmap before)
    {
        _before = before;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Bounds = area;
        _fade.Snap(1);
    }

    /// <param name="windows">The windows that change; they are repainted before the fade starts.</param>
    public static void Run(IReadOnlyList<Form> windows, Action change)
    {
        var visible = windows.Where(w => w.Visible && w.WindowState != FormWindowState.Minimized).ToList();
        ThemeTransition? overlay = null;
        if (visible.Count > 0 && Animator.Enabled)
        {
            try
            {
                var area = visible.Select(w => w.Bounds).Aggregate(Rectangle.Union);
                area.Intersect(SystemInformation.VirtualScreen);
                var before = new Bitmap(area.Width, area.Height);
                using (var g = Graphics.FromImage(before))
                    g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                overlay = new ThemeTransition(area, before);
                overlay.Show();
                overlay.Update();
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException)
            {
                // The screen can't be read (e.g. it is locked): switch without the fade.
                overlay?.Dispose();
                overlay = null;
            }
        }

        change();
        foreach (var window in visible)
            window.Refresh();
        if (overlay != null)
        {
            overlay.FadeOut();
        }
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int WS_EX_TRANSPARENT = 0x20;
            var cp = base.CreateParams;
            cp.ExStyle |= Native.NativeMethods.WS_EX_LAYERED | Native.NativeMethods.WS_EX_TOPMOST | WS_EX_TRANSPARENT
                          | (int)Native.NativeMethods.WS_EX_TOOLWINDOW | (int)Native.NativeMethods.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnPaint(PaintEventArgs e) => e.Graphics.DrawImage(_before, ClientRectangle);

    private void FadeOut()
    {
        _fade.Target = 0;
        Animator.Start(Fade);
    }

    private bool Fade(float dt)
    {
        if (IsDisposed)
            return false;
        var moving = _fade.Step(dt);
        Opacity = Math.Clamp(_fade.Value, 0, 1);
        if (!moving)
            Close();
        return moving;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            _before.Dispose();
        base.Dispose(disposing);
    }
}
