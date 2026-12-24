using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Numerics;
using System.Runtime.InteropServices;

namespace FastFlow.UI;

/// <summary>An opaque image whose pixels can be read and written directly as well as drawn.</summary>
internal sealed class Surface : IDisposable
{
    public Surface(int width, int height)
    {
        Width = Math.Max(1, width);
        Height = Math.Max(1, height);
        // Pinned, because the bitmap below points straight at the array.
        Pixels = GC.AllocateArray<int>(Width * Height, pinned: true);
        Bitmap = new Bitmap(Width, Height, Width * 4, PixelFormat.Format32bppPArgb,
            Marshal.UnsafeAddrOfPinnedArrayElement(Pixels, 0));
    }

    public int Width { get; }
    public int Height { get; }
    public int[] Pixels { get; }
    public Bitmap Bitmap { get; }

    public Vector3 Sample(float x, float y)
    {
        x = Math.Clamp(x, 0, Width - 1);
        y = Math.Clamp(y, 0, Height - 1);
        int x0 = (int)x, y0 = (int)y;
        int x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
        return Vector3.Lerp(
            Vector3.Lerp(Glass.ToVector(Pixels[y0 * Width + x0]), Glass.ToVector(Pixels[y0 * Width + x1]), x - x0),
            Vector3.Lerp(Glass.ToVector(Pixels[y1 * Width + x0]), Glass.ToVector(Pixels[y1 * Width + x1]), x - x0), y - y0);
    }

    public void Dispose() => Bitmap.Dispose();
}

/// <summary>A small, smooth image that stands for a larger one: the window backdrop, or the blur seen through glass.</summary>
internal sealed class SoftImage
{
    private readonly int _width;
    private readonly int _height;
    private readonly float _scale;
    private Vector3[] _pixels;

    private SoftImage(int fullWidth, int fullHeight, int scale)
    {
        _scale = scale;
        _width = Math.Max(2, fullWidth / scale + 2);
        _height = Math.Max(2, fullHeight / scale + 2);
        _pixels = new Vector3[_width * _height];
    }

    /// <summary>The backdrop of a window: a gradient with big soft drops of colour.</summary>
    public static SoftImage Backdrop(Palette palette, int width, int height, int scale = 4)
    {
        var image = new SoftImage(width, height, scale);
        Vector3 top = Glass.ToVector(palette.Top), bottom = Glass.ToVector(palette.Bottom);
        var orbs = new (Vector2 Center, float Radius)[]
        {
            (new(0.08f, 0.62f), 0.36f), (new(0.86f, 0.26f), 0.34f), (new(0.52f, 1.02f), 0.38f), (new(0.38f, 0.2f), 0.2f),
        };
        // Drops keep their shape in wide and tall windows alike.
        var unit = MathF.Sqrt((float)width * height);
        for (var y = 0; y < image._height; y++)
        {
            for (var x = 0; x < image._width; x++)
            {
                var p = new Vector2(x, y) * scale;
                var v = Math.Clamp(p.Y / height, 0, 1);
                var color = Vector3.Lerp(top, bottom, v);
                // Fades out at the top, where the window meets its single-coloured title bar.
                var strength = Glass.SmoothStep(0, 0.14f, v);
                for (var i = 0; i < orbs.Length; i++)
                {
                    var center = orbs[i].Center * new Vector2(width, height);
                    var distance = Vector2.Distance(p, center) / (orbs[i].Radius * unit * 1.25f);
                    color = Vector3.Lerp(color, Glass.ToVector(palette.Orbs[i % palette.Orbs.Length]),
                        Glass.SmoothStep(1, 0.3f, distance) * strength * 0.85f);
                }
                image._pixels[y * image._width + x] = color;
            }
        }
        return image;
    }

    /// <summary>A shrunken copy of an image, to be blurred.</summary>
    public static SoftImage From(Surface source, int scale)
    {
        var image = new SoftImage(source.Width, source.Height, scale);
        for (var y = 0; y < image._height; y++)
        {
            for (var x = 0; x < image._width; x++)
            {
                var sum = Vector3.Zero;
                for (var j = 0; j < 4; j++)
                {
                    for (var i = 0; i < 4; i++)
                        sum += source.Sample((x + (i - 1.5f) / 4) * scale, (y + (j - 1.5f) / 4) * scale);
                }
                image._pixels[y * image._width + x] = sum / 16;
            }
        }
        return image;
    }

    /// <summary>A blurred copy; the radius is in pixels of the full-size image.</summary>
    public SoftImage Blur(float radius)
    {
        var result = new SoftImage((_width - 2) * (int)_scale, (_height - 2) * (int)_scale, (int)_scale);
        var r = Math.Max(1, (int)MathF.Round(radius / _scale));
        var pixels = _pixels;
        // Two box blurs each way are close enough to a Gaussian.
        for (var pass = 0; pass < 2; pass++)
        {
            pixels = BoxBlur(pixels, _width, _height, r, 1, _width);
            pixels = BoxBlur(pixels, _height, _width, r, _width, 1);
        }
        result._pixels = pixels;
        return result;
    }

    private static Vector3[] BoxBlur(Vector3[] source, int length, int lines, int r, int step, int lineStep)
    {
        var target = new Vector3[source.Length];
        for (var line = 0; line < lines; line++)
        {
            var start = line * lineStep;
            Vector3 At(int i) => source[start + Math.Clamp(i, 0, length - 1) * step];
            var sum = Vector3.Zero;
            for (var i = -r; i <= r; i++)
                sum += At(i);
            for (var i = 0; i < length; i++)
            {
                target[start + i * step] = sum / (2 * r + 1);
                sum += At(i + r + 1) - At(i - r);
            }
        }
        return target;
    }

    public Vector3 Sample(float x, float y)
    {
        x = Math.Clamp(x / _scale, 0, _width - 1.001f);
        y = Math.Clamp(y / _scale, 0, _height - 1.001f);
        int x0 = (int)x, y0 = (int)y;
        var i = y0 * _width + x0;
        return Vector3.Lerp(
            Vector3.Lerp(_pixels[i], _pixels[i + 1], x - x0),
            Vector3.Lerp(_pixels[i + _width], _pixels[i + _width + 1], x - x0), y - y0);
    }

    public void DrawTo(Surface target)
    {
        Glass.ForRows(target.Width, 0, target.Height, y =>
        {
            for (var x = 0; x < target.Width; x++)
                target.Pixels[y * target.Width + x] = Glass.ToPixel(Sample(x, y), x, y);
        });
    }
}

/// <summary>What a piece of glass is made of. Lengths are device pixels.</summary>
internal readonly record struct GlassStyle(Color Tint, float TintAlpha)
{
    /// <summary>Width of the curved edge that bends what is behind it.</summary>
    public float Bezel { get; init; }

    /// <summary>How far the edge shifts what is behind it.</summary>
    public float Refraction { get; init; }

    /// <summary>Strength of the light caught by the rim.</summary>
    public float Rim { get; init; }

    public float Shadow { get; init; }
    public float ShadowSize { get; init; }

    /// <summary>A soft light under the pointer.</summary>
    public Vector2 GlowAt { get; init; }
    public float GlowRadius { get; init; }
    public float Glow { get; init; }
}

/// <summary>Something that glass and transparent controls can be placed on.</summary>
internal interface IGlassHost
{
    /// <summary>The host's current picture, in its client coordinates.</summary>
    Surface GetSurface();

    /// <summary>Changes whenever the picture does.</summary>
    int SurfaceVersion { get; }
}

/// <summary>
/// Draws "liquid glass": rounded shapes that blur what is behind them, bend it at their curved edge and catch light
/// on the rim. Runs on the CPU over the window's own backdrop, so it needs nothing beyond WinForms.
/// </summary>
internal static class Glass
{
    private static readonly Vector2 Light = Vector2.Normalize(new Vector2(-0.55f, -0.83f));

    public static Vector3 ToVector(Color c) => new(c.R, c.G, c.B);
    public static Vector3 ToVector(int argb) => new((argb >> 16) & 255, (argb >> 8) & 255, argb & 255);

    public static float SmoothStep(float from, float to, float value)
    {
        var t = Math.Clamp((value - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>Rounds to a pixel with a little ordered noise, so wide gradients don't show bands.</summary>
    public static int ToPixel(Vector3 c, int x, int y)
    {
        var noise = (((x * 5 + y * 3) & 7) + 0.5f) / 8;
        c = Vector3.Clamp(c + new Vector3(noise), Vector3.Zero, new Vector3(255));
        return unchecked((int)0xFF000000) | (int)c.X << 16 | (int)c.Y << 8 | (int)c.Z;
    }

    public static void ForRows(int width, int from, int to, Action<int> row)
    {
        if ((long)width * (to - from) > 40_000)
        {
            Parallel.For(from, to, row);
            return;
        }
        for (var y = from; y < to; y++)
            row(y);
    }

    public static IGlassHost? FindHost(Control control, out Point offset)
    {
        offset = control.Location;
        for (var parent = control.Parent; parent != null; parent = parent.Parent)
        {
            if (parent is IGlassHost host)
                return host;
            offset.Offset(parent.Location);
        }
        return null;
    }

    /// <summary>Paints the part of the window that is behind a control.</summary>
    public static void PaintBehind(Graphics g, Control control)
    {
        if (FindHost(control, out var offset) is not { } host)
        {
            g.Clear(Theme.Background);
            return;
        }
        Blit(g, host.GetSurface(), control.ClientRectangle, offset);
    }

    public static void Blit(Graphics g, Surface surface, Rectangle target, Point source)
    {
        var state = g.Save();
        g.CompositingMode = CompositingMode.SourceCopy;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(surface.Bitmap, target, source.X, source.Y, target.Width, target.Height, GraphicsUnit.Pixel);
        g.Restore(state);
    }

    /// <summary>Paints glass onto a control, over whatever is behind it.</summary>
    /// <param name="cache">Buffer kept by the control between frames.</param>
    public static void Paint(Graphics g, Control control, ref Surface? cache, RectangleF shape, float radius, in GlassStyle style)
    {
        if (control.Width <= 0 || control.Height <= 0)
            return;
        if (FindHost(control, out var offset) is not { } host)
        {
            g.Clear(Theme.Background);
            return;
        }
        Prepare(ref cache, control.Size);
        Render(cache!, host.GetSurface(), offset, null, Point.Empty, shape, radius, style);
        Blit(g, cache!, new Rectangle(Point.Empty, control.Size), Point.Empty);
    }

    public static void Prepare(ref Surface? cache, Size size)
    {
        if (cache != null && cache.Width == size.Width && cache.Height == size.Height)
            return;
        cache?.Dispose();
        cache = new Surface(size.Width, size.Height);
    }

    /// <summary>Renders one rounded piece of glass, and its surroundings, into <paramref name="target"/>.</summary>
    /// <param name="behind">The picture the glass lies on; <paramref name="offset"/> is where the target sits in it.</param>
    /// <param name="frost">Blurred picture seen through the middle of the glass; null for clear glass.</param>
    public static void Render(Surface target, Surface behind, Point offset, SoftImage? frost, Point frostOffset,
        RectangleF shape, float radius, GlassStyle style)
    {
        var half = new Vector2(shape.Width / 2, shape.Height / 2);
        var center = new Vector2(shape.X, shape.Y) + half;
        radius = Math.Max(0.01f, Math.Min(radius, Math.Min(half.X, half.Y)));
        var inner = half - new Vector2(radius);
        var tint = ToVector(style.Tint);
        var white = new Vector3(255);

        ForRows(target.Width, 0, target.Height, y =>
        {
            for (var x = 0; x < target.Width; x++)
            {
                var index = y * target.Width + x;
                var p = new Vector2(x + 0.5f, y + 0.5f) - center;
                var q = Vector2.Abs(p) - inner;
                // Signed distance to the edge: negative inside.
                var distance = Vector2.Max(q, Vector2.Zero).Length() + Math.Min(Math.Max(q.X, q.Y), 0) - radius;
                int bx = Math.Clamp(x + offset.X, 0, behind.Width - 1), by = Math.Clamp(y + offset.Y, 0, behind.Height - 1);
                var original = behind.Pixels[by * behind.Width + bx];

                var outside = ToVector(original);
                if (distance > -1 && style.Shadow > 0 && distance < style.ShadowSize)
                {
                    var fade = 1 - Math.Max(0, distance) / style.ShadowSize;
                    // Light comes from above, so the shadow gathers below.
                    var below = 0.65f + 0.35f * Math.Clamp(p.Y / half.Y, -1, 1);
                    outside *= 1 - style.Shadow * fade * fade * below;
                }
                if (distance >= 0.5f)
                {
                    target.Pixels[index] = style.Shadow > 0 && distance < style.ShadowSize
                        ? ToPixel(outside, x, y) : original | unchecked((int)0xFF000000);
                    continue;
                }

                var depth = -distance;
                Vector3 color;
                if (style.Bezel > 0 && depth < style.Bezel)
                {
                    Vector2 normal;
                    if (q.X > 0 && q.Y > 0)
                        normal = Vector2.Normalize(q);
                    else
                        normal = q.X > q.Y ? Vector2.UnitX : Vector2.UnitY;
                    normal = new Vector2(p.X < 0 ? -normal.X : normal.X, p.Y < 0 ? -normal.Y : normal.Y);

                    // The edge is a quarter-round lens: it bends most at the very rim.
                    var curve = 1 - Math.Clamp(depth / style.Bezel, 0, 1);
                    var shift = normal * (-style.Refraction * curve * curve);
                    var seen = style.Refraction != 0
                        ? behind.Sample(x + offset.X + shift.X, y + offset.Y + shift.Y) : ToVector(original);
                    if (frost != null)
                        seen = Vector3.Lerp(frost.Sample(x + frostOffset.X + shift.X, y + frostOffset.Y + shift.Y), seen, curve * 0.8f);
                    color = Vector3.Lerp(seen, tint, style.TintAlpha * (1 - 0.12f * curve * Math.Min(1, style.Refraction)));

                    var facing = Vector2.Dot(normal, Light);
                    var line = Math.Clamp(1.6f - Math.Abs(depth - 0.9f), 0, 1);
                    var catchLight = 0.2f + 0.8f * facing * facing * (facing > 0 ? 1 : 0.6f);
                    color = Vector3.Lerp(color, white,
                        Math.Clamp(style.Rim * (line * catchLight + 0.16f * curve * curve * catchLight), 0, 1));
                }
                else
                {
                    color = Vector3.Lerp(frost?.Sample(x + frostOffset.X, y + frostOffset.Y) ?? ToVector(original), tint, style.TintAlpha);
                }

                if (style.Glow > 0)
                {
                    var away = Vector2.Distance(new Vector2(x, y), style.GlowAt) / style.GlowRadius;
                    color = Vector3.Lerp(color, white, style.Glow * SmoothStep(1, 0, away));
                }
                if (distance > -0.5f)
                    color = Vector3.Lerp(outside, color, 0.5f - distance);
                target.Pixels[index] = ToPixel(color, x, y);
            }
        });
    }
}
