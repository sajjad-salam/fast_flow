using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Microsoft.Win32;
using static FastFlow.Native.NativeMethods;

namespace FastFlow.UI;

/// <summary>
/// FastFlow's look: the colours of the current <see cref="Palette"/>, Inter type, and helpers to draw in that style.
/// </summary>
internal static class Theme
{
    /// <summary>Setting that follows the Windows light / dark mode instead of naming a theme.</summary>
    public const string Automatic = "Automatic";

    public static Palette Current { get; private set; } = Palette.Pearl;

    /// <summary>Raised after <see cref="Current"/> changed.</summary>
    public static event Action? Changed;

    public static Color Background => Current.Top;
    public static Color Ink => Current.Ink;
    public static Color Muted => Current.Muted;
    public static Color Accent => Current.Accent;
    public static Color OnAccent => Current.OnAccent;
    public static Color Warning => Current.Warning;
    public static Color Line => Current.Line;

    /// <summary>Solid background of text boxes, tables and other places to read or type.</summary>
    public static Color Field => Current.Field;

    /// <summary>Translucent key caps, readable on glass and on fields.</summary>
    public static Color Chip => Color.FromArgb(Current.Dark ? 34 : 20, Ink);

    /// <summary>The theme a setting stands for; unknown names count as <see cref="Automatic"/>.</summary>
    public static Palette Resolve(string setting) =>
        Palette.All.FirstOrDefault(p => string.Equals(p.Name, setting, StringComparison.OrdinalIgnoreCase))
        ?? (WindowsUsesDarkMode() ? Palette.Midnight : Palette.Pearl);

    public static void Use(Palette palette)
    {
        if (Current == palette)
            return;
        Current = palette;
        Changed?.Invoke();
    }

    private static bool WindowsUsesDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
        catch
        {
            return false;
        }
    }

    public static Color Mix(Color a, Color b, float t) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    private static readonly string Family = Installed("Inter") ? "Inter" : "Segoe UI";
    private static readonly string MediumFamily = Installed("Inter Medium") ? "Inter Medium" : "Segoe UI Semibold";
    private static readonly string SemiboldFamily = Installed("Inter SemiBold") ? "Inter SemiBold" : "Segoe UI Semibold";

    public static readonly Font Body = new(Family, 9.75f);
    public static readonly Font BodyMedium = new(MediumFamily, 9.75f);
    public static readonly Font Small = new(Family, 8.75f);
    public static readonly Font SmallMedium = new(MediumFamily, 8.75f);
    public static readonly Font Heading = new(SemiboldFamily, 11.5f);
    public static readonly Font Title = new(SemiboldFamily, 19f);
    public static readonly Font Hero = new(SemiboldFamily, 22f);
    public static readonly Font Brand = new(Family, 15f, FontStyle.Bold);
    public static readonly Font Mono = new(Installed("Cascadia Mono") ? "Cascadia Mono" : "Consolas", 8.75f);

    private static Icon? _appIcon;

    /// <summary>The FastFlow mark as a window / tray icon.</summary>
    public static Icon AppIcon => _appIcon ??= CreateAppIcon();

    private static bool Installed(string family)
    {
        using var fonts = new InstalledFontCollection();
        return fonts.Families.Any(f => string.Equals(f.Name, family, StringComparison.OrdinalIgnoreCase));
    }

    public static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        var path = new GraphicsPath();
        if (d <= 0)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRounded(Graphics g, Color color, RectangleF r, float radius)
    {
        using var path = RoundedRect(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    /// <summary>The FastFlow mark: two forward chevrons on a rounded square.</summary>
    public static void DrawLogo(Graphics g, RectangleF r, Color square, Color chevrons)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        FillRounded(g, square, r, r.Width * 0.3f);
        using var pen = new Pen(chevrons, r.Width * 0.12f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round,
        };
        foreach (var x in new[] { 0.28f, 0.5f })
        {
            g.DrawLines(pen, new[]
            {
                new PointF(r.Left + r.Width * x, r.Top + r.Height * 0.3f),
                new PointF(r.Left + r.Width * (x + 0.2f), r.Top + r.Height * 0.5f),
                new PointF(r.Left + r.Width * x, r.Top + r.Height * 0.7f),
            });
        }
    }

    private static Icon CreateAppIcon()
    {
        using var bitmap = new Bitmap(64, 64);
        using (var g = Graphics.FromImage(bitmap))
            DrawLogo(g, new RectangleF(2, 2, 60, 60), Palette.Pearl.Accent, Palette.Pearl.OnAccent);
        var handle = bitmap.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    /// <summary>What every FastFlow window has in common; <see cref="GlassForm"/> does the rest.</summary>
    public static void Apply(Form form)
    {
        form.AutoScaleDimensions = new SizeF(96, 96);
        form.AutoScaleMode = AutoScaleMode.Dpi;
        form.BackColor = Background;
        form.ForeColor = Ink;
        form.Font = Body;
        form.Icon = AppIcon;
        form.HandleCreated += (_, _) => StyleTitleBar(form);
    }

    /// <summary>On Windows 11, gives the title bar the colour of the window so they blend.</summary>
    public static void StyleTitleBar(Form form)
    {
        // Attributes a Windows version doesn't know are ignored.
        void Set(int attribute, int value) => DwmSetWindowAttribute(form.Handle, attribute, ref value, sizeof(int));
        Set(DWMWA_USE_IMMERSIVE_DARK_MODE, Current.Dark ? 1 : 0);
        Set(DWMWA_CAPTION_COLOR, ColorTranslator.ToWin32(Background));
        Set(DWMWA_TEXT_COLOR, ColorTranslator.ToWin32(Ink));
        Set(DWMWA_BORDER_COLOR, form.FormBorderStyle == FormBorderStyle.None
            ? DWMWA_COLOR_NONE : ColorTranslator.ToWin32(Mix(Background, Ink, 0.16f)));
        Set(DWMWA_WINDOW_CORNER_PREFERENCE, form.FormBorderStyle == FormBorderStyle.None ? DWMWCP_DONOTROUND : DWMWCP_ROUND);
    }

    /// <summary>Colours the controls below <paramref name="parent"/>, including the standard ones that can't be glass.</summary>
    public static void StyleControls(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            switch (control)
            {
                case IThemed themed:
                    themed.ApplyTheme();
                    break;
                case ComboBox combo:
                    combo.FlatStyle = FlatStyle.Flat;
                    (combo.BackColor, combo.ForeColor) = (Field, Ink);
                    break;
                case NumericUpDown number:
                    number.BorderStyle = BorderStyle.FixedSingle;
                    (number.BackColor, number.ForeColor) = (Field, Ink);
                    break;
                case ListBox or TextBoxBase:
                    (control.BackColor, control.ForeColor) = (Field, Ink);
                    break;
            }
            if (control is ComboBox or ListBox or TextBoxBase or ScrollBar)
            {
                // Gives the control a dark or light scroll bar.
                if (control.IsHandleCreated)
                    SetWindowTheme(control.Handle, Current.Dark ? "DarkMode_Explorer" : "Explorer", null);
            }
            StyleControls(control);
        }
    }

    /// <summary>Right-aligned row of dialog buttons, shown left to right in the order given.</summary>
    public static FlowLayoutPanel ButtonRow(params Button[] buttons)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill,
            WrapContents = false, Margin = new Padding(0, 20, 0, 0),
        };
        for (var i = buttons.Length - 1; i >= 0; i--)
        {
            buttons[i].Margin = new Padding(i == 0 ? 0 : 2, 0, 0, 0);
            row.Controls.Add(buttons[i]);
        }
        return row;
    }

    /// <summary>Tray menu in the same style: hairline border, rounded highlight.</summary>
    public static void Apply(ContextMenuStrip menu)
    {
        menu.Renderer = new MenuRenderer();
        menu.Font = Body;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;
        menu.Padding = new Padding(4);
    }

    private sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) => RoundedEdges = true;

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled)
                return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var scale = e.Item.Owner?.DeviceDpi / 96f ?? 1;
            FillRounded(e.Graphics, Current.Selection, new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2), 6 * scale);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var r = e.ImageRectangle;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Ink, Math.Max(1.5f, r.Width / 8f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            e.Graphics.DrawLines(pen, new[]
            {
                new PointF(r.Left + r.Width * 0.22f, r.Top + r.Height * 0.52f),
                new PointF(r.Left + r.Width * 0.42f, r.Top + r.Height * 0.72f),
                new PointF(r.Left + r.Width * 0.8f, r.Top + r.Height * 0.32f),
            });
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Ink : Muted;
            base.OnRenderItemText(e);
        }
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Field;
        public override Color ImageMarginGradientBegin => Field;
        public override Color ImageMarginGradientMiddle => Field;
        public override Color ImageMarginGradientEnd => Field;
        public override Color MenuBorder => Mix(Field, Ink, 0.16f);
        public override Color MenuItemBorder => Current.Selection;
        public override Color MenuItemSelected => Current.Selection;
        public override Color SeparatorDark => Line;
        public override Color SeparatorLight => Field;
    }
}
