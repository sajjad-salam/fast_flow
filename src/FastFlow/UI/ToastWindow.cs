using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using static FastFlow.Native.NativeMethods;

namespace FastFlow.UI;

/// <summary>
/// A small notification that rises from the bottom of the screen as a drop with a check mark, springs open into a
/// card with the text, and after a few seconds closes up and sinks away again. It never takes focus; clicking it
/// dismisses it early.
///
/// Drawn as a per-pixel-alpha layered window, so the rounded corners and the soft shadow are
/// real transparency rather than a rectangular window behind them.
/// </summary>
internal sealed class ToastWindow : Form
{
    private const int CardWidth = 360;
    private const int CardHeight = 72;
    private const int CornerRadius = 28;
    private const int ShadowSize = 10;
    private const int ScreenMargin = 20;
    private const int SlideDistance = 44;

    private static readonly TimeSpan HoldDuration = TimeSpan.FromMilliseconds(3700);

    private static ToastWindow? _current;

    private readonly string _title;
    private readonly string _message;
    private readonly Rectangle _workArea;
    private Spring _rise = new(0.42f, 0.25f); // 0 = below its place and invisible, 1 = in place
    private Spring _open = new(0.5f, 0.27f); // 0 = a drop, 1 = the full card
    private readonly Stopwatch _clock = new();
    private readonly TaskCompletionSource _closed = new();

    private IntPtr _memDc;
    private IntPtr _bitmap;
    private IntPtr _oldBitmap;
    private Size _size;
    private Point _restingPos;
    private float _drawnOpen = -1;
    private bool _leaving;

    private ToastWindow(string title, string message)
    {
        _title = title;
        _message = message;
        _workArea = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;

        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        // Created on the target screen so DeviceDpi is that monitor's DPI.
        Bounds = new Rectangle(_workArea.Left + _workArea.Width / 2, _workArea.Bottom - 1, 1, 1);

        MouseClick += (_, _) => Dismiss();
    }

    /// <summary>Shows a toast (replacing one that is still visible); the task completes once it has gone.</summary>
    public static Task ShowAsync(string title, string message)
    {
        _current?.Close();
        var toast = new ToastWindow(title, message);
        _current = toast;
        toast.Show();
        return toast._closed.Task;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOPMOST | (int)WS_EX_TOOLWINDOW | (int)WS_EX_NOACTIVATE;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        var scale = DeviceDpi / 96f;
        var screenDc = GetDC(IntPtr.Zero);
        _memDc = CreateCompatibleDC(screenDc);
        ReleaseDC(IntPtr.Zero, screenDc);
        Draw();

        // The card sits ScreenMargin above the bottom of the work area; the shadow hangs around it.
        var shadow = (int)Math.Round(ShadowSize * scale);
        _restingPos = new Point(
            _workArea.Left + (_workArea.Width - _size.Width) / 2,
            _workArea.Bottom - _size.Height + shadow - (int)Math.Round(ScreenMargin * scale));
        Present();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        PlayNotificationSound();
        _clock.Start();
        _rise.Target = 1;
        Animator.Start(Animate);
    }

    /// <summary>
    /// Plays the Windows notification sound (the one chosen in Sound settings), falling back to the
    /// stock one if the user's scheme has none. Asynchronous, so the slide-in isn't held up.
    /// </summary>
    private static void PlayNotificationSound()
    {
        if (PlaySound("Notification.Default", IntPtr.Zero, SND_ALIAS | SND_ASYNC | SND_NODEFAULT | SND_SYSTEM))
            return;
        var wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Media", "Windows Notify System Generic.wav");
        PlaySound(wav, IntPtr.Zero, SND_FILENAME | SND_ASYNC | SND_NODEFAULT | SND_SYSTEM);
    }

    private void Dismiss()
    {
        _leaving = true;
        _open.Target = 0;
    }

    private bool Animate(float dt)
    {
        if (IsDisposed)
            return false;
        if (!_leaving && _clock.Elapsed >= HoldDuration)
            Dismiss();

        // The drop first rises, then opens; on the way out it closes first, then sinks.
        if (!_leaving && _rise.Value > 0.55f)
            _open.Target = 1;
        if (_leaving && _open.Value < 0.45f)
            _rise.Target = 0;
        var moving = _rise.Step(dt) | _open.Step(dt);
        if (Math.Abs(_open.Value - _drawnOpen) > 0.001f)
            Draw();
        Present();

        if (!_leaving || moving || _rise.Value > 0)
            return true;
        Close();
        return false;
    }

    /// <summary>Draws the card at its current width into the memory DC that the window is presented from.</summary>
    private void Draw()
    {
        _drawnOpen = _open.Value;
        using var image = Render(DeviceDpi / 96f, _drawnOpen);
        _size = image.Size;
        var bitmap = image.GetHbitmap(Color.FromArgb(0));
        var previous = SelectObject(_memDc, bitmap);
        if (_bitmap == IntPtr.Zero)
            _oldBitmap = previous;
        else
            DeleteObject(previous);
        _bitmap = bitmap;
    }

    private void Present()
    {
        var offsetY = SlideDistance * DeviceDpi / 96f * (1 - _rise.Value);
        var opacity = _rise.Value * 1.5f;
        var dst = new POINT { X = _restingPos.X, Y = _restingPos.Y + (int)Math.Round(offsetY) };
        var size = new SIZE { Width = _size.Width, Height = _size.Height };
        var src = new POINT();
        var blend = new BLENDFUNCTION
        {
            BlendOp = AC_SRC_OVER,
            SourceConstantAlpha = (byte)Math.Clamp((int)Math.Round(opacity * 255), 0, 255),
            AlphaFormat = AC_SRC_ALPHA,
        };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, _memDc, ref src, 0, ref blend, ULW_ALPHA);
    }

    private Bitmap Render(float scale, float open)
    {
        var palette = Theme.Current;
        var dark = palette.Dark;
        float Px(float v) => v * scale;

        var shadow = (int)Math.Round(Px(ShadowSize));
        var width = (int)Math.Round(Px(CardWidth)) + shadow * 2;
        var height = (int)Math.Round(Px(CardHeight)) + shadow * 2;
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);

        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

        // The bitmap has the size of the open card (which may overshoot a little); the drop sits in its middle.
        var full = new RectangleF(shadow, shadow, width - shadow * 2, height - shadow * 2);
        var cardWidth = Math.Min(full.Width + shadow, full.Height + (full.Width - full.Height) * Math.Max(0, open));
        var card = new RectangleF(full.Left + (full.Width - cardWidth) / 2, full.Top, cardWidth, full.Height);
        var radius = Px(CornerRadius) + (full.Height / 2 - Px(CornerRadius)) * Math.Clamp(1 - open, 0, 1);

        // Soft shadow: faint rounded rings that build up towards the card, nudged slightly down.
        using (var ring = new SolidBrush(Color.FromArgb(dark ? 9 : 5, 0, 0, 0)))
        {
            for (var i = shadow; i >= 1; i--)
            {
                var r = card;
                r.Inflate(i, i);
                r.Offset(0, Px(2));
                using var path = Theme.RoundedRect(r, radius + i);
                g.FillPath(ring, path);
            }
        }

        using (var path = Theme.RoundedRect(card, radius))
        {
            // Slightly see-through, with light caught along the upper edge and a glint on the lower one.
            using var fill = new LinearGradientBrush(RectangleF.Inflate(card, 0, 1),
                Color.FromArgb(dark ? 236 : 242, Theme.Mix(palette.Field, palette.Orbs[0], dark ? 0.3f : 0.14f)),
                Color.FromArgb(dark ? 246 : 250, palette.Field), LinearGradientMode.Vertical);
            g.FillPath(fill, path);
            using var rim = new LinearGradientBrush(RectangleF.Inflate(card, 2, 2), Color.White, Color.White, 60f)
            {
                InterpolationColors = new ColorBlend
                {
                    Positions = new[] { 0f, 0.5f, 1f },
                    Colors = new[]
                    {
                        Color.FromArgb(dark ? 120 : 255, 255, 255, 255), Color.FromArgb(dark ? 24 : 90, 255, 255, 255),
                        Color.FromArgb(dark ? 80 : 220, 255, 255, 255),
                    },
                },
            };
            using var border = new Pen(rim, Math.Max(1, Px(1.4f)));
            g.DrawPath(border, path);
        }

        // Check mark badge, in the accent colour of FastFlow's buttons. Centred in the drop, on the left of the card.
        var badgeSize = Px(32);
        var badge = new RectangleF(card.Left + (card.Height - badgeSize) / 2, card.Top + (card.Height - badgeSize) / 2, badgeSize, badgeSize);
        using (var fill = new SolidBrush(palette.Accent))
            g.FillEllipse(fill, badge);
        using (var tick = new Pen(palette.OnAccent, Px(2.4f))
               { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            g.DrawLines(tick, new[]
            {
                new PointF(badge.Left + badge.Width * 0.29f, badge.Top + badge.Height * 0.52f),
                new PointF(badge.Left + badge.Width * 0.44f, badge.Top + badge.Height * 0.66f),
                new PointF(badge.Left + badge.Width * 0.72f, badge.Top + badge.Height * 0.37f),
            });
        }

        // The text appears once the card is wide enough to hold it.
        var textAlpha = (int)(255 * Glass.SmoothStep(0.55f, 0.95f, open));
        if (textAlpha == 0)
            return bitmap;
        using var titleFont = new Font(Theme.BodyMedium.FontFamily, Px(14), GraphicsUnit.Pixel);
        using var messageFont = new Font(Theme.Body.FontFamily, Px(12.5f), GraphicsUnit.Pixel);
        using var format = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter };

        var textLeft = badge.Right + Px(14);
        var textWidth = card.Right - Px(18) - textLeft;
        var titleHeight = titleFont.GetHeight(g);
        var messageHeight = messageFont.GetHeight(g);
        var gap = Px(1);
        var top = card.Top + (card.Height - titleHeight - gap - messageHeight) / 2;

        using (var brush = new SolidBrush(Color.FromArgb(textAlpha, palette.Ink)))
            g.DrawString(_title, titleFont, brush, new RectangleF(textLeft, top, textWidth, titleHeight), format);
        using (var brush = new SolidBrush(Color.FromArgb(textAlpha, palette.Muted)))
            g.DrawString(_message, messageFont, brush,
                new RectangleF(textLeft, top + titleHeight + gap, textWidth, messageHeight), format);

        return bitmap;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        if (_current == this)
            _current = null;
        base.OnFormClosed(e);
        _closed.TrySetResult();
    }

    protected override void Dispose(bool disposing)
    {
        if (_memDc != IntPtr.Zero)
        {
            SelectObject(_memDc, _oldBitmap);
            DeleteDC(_memDc);
            _memDc = IntPtr.Zero;
        }
        if (_bitmap != IntPtr.Zero)
        {
            DeleteObject(_bitmap);
            _bitmap = IntPtr.Zero;
        }
        base.Dispose(disposing);
    }
}
