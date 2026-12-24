namespace FastFlow.UI;

/// <summary>
/// The colours of one theme. The window shows <see cref="Top"/> fading into <see cref="Bottom"/> with the soft
/// <see cref="Orbs"/> on it; cards and buttons are glass tinted with <see cref="Glass"/> on top of that.
/// </summary>
internal sealed record Palette(
    string Name, bool Dark, Color Top, Color Bottom, Color[] Orbs, Color Ink, Color Muted, Color Accent, Color OnAccent, Color Field)
{
    /// <summary>Tint of glass; the alpha says how milky it is.</summary>
    public Color Glass { get; init; } = Dark ? Color.FromArgb(120, 38, 40, 50) : Color.FromArgb(150, 255, 255, 255);

    public Color Warning => Dark ? Rgb(0xFFB454) : Rgb(0x9A4B00);
    public Color Line => Theme.Mix(Field, Ink, 0.1f);

    /// <summary>Selected rows on a <see cref="Field"/>.</summary>
    public Color Selection => Theme.Mix(Field, Accent, Dark ? 0.32f : 0.13f);

    private static Color Rgb(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));

    private static Palette Create(string name, bool dark, int top, int bottom, int[] orbs, int ink, int muted,
        int accent, int onAccent, int field) =>
        new(name, dark, Rgb(top), Rgb(bottom), orbs.Select(Rgb).ToArray(), Rgb(ink), Rgb(muted), Rgb(accent), Rgb(onAccent), Rgb(field));

    public static readonly Palette Pearl = Create("Pearl", false, 0xF6F6F8, 0xE6E8EE,
        new[] { 0xD3DAEA, 0xEBDDE6, 0xDCE8EA, 0xE2DCEF }, 0x111114, 0x5C5D66, 0x1D1A1A, 0xFFFFFF, 0xFFFFFF);

    public static readonly Palette Midnight = Create("Midnight", true, 0x0D0F17, 0x141827,
        new[] { 0x26407F, 0x46307C, 0x1C4F73, 0x2B2F6B }, 0xF4F5FA, 0xAEB3C4, 0x2F6BF0, 0xFFFFFF, 0x171A26);

    public static readonly IReadOnlyList<Palette> All = new[]
    {
        Pearl,
        Create("Sky", false, 0xEEF6FF, 0xD5E8FF, new[] { 0x9CCBFF, 0xB9E6FF, 0xC4CCFF, 0xA8E3F2 },
            0x0B1B2E, 0x46586E, 0x0062D6, 0xFFFFFF, 0xFAFDFF),
        Create("Lavender", false, 0xF6F1FF, 0xE5DAFF, new[] { 0xC9B1FF, 0xF3C4F0, 0xB8C4FF, 0xDDB9FA },
            0x1E1433, 0x54486B, 0x6B3FD4, 0xFFFFFF, 0xFEFCFF),
        Create("Blossom", false, 0xFFF2F5, 0xFFDDE6, new[] { 0xFFB3C9, 0xFFD0B8, 0xF4BCE6, 0xFFC2C2 },
            0x2E1019, 0x6A4652, 0xC42458, 0xFFFFFF, 0xFFFCFD),
        Create("Mint", false, 0xEFFBF5, 0xD3F2E3, new[] { 0x9FE5C6, 0xC5EDB0, 0xA3E3E2, 0xB6EFCF },
            0x0B2419, 0x43604F, 0x0B7A4F, 0xFFFFFF, 0xFBFFFD),
        Create("Sunset", false, 0xFFF5EA, 0xFFDFC9, new[] { 0xFFC078, 0xFFA9A0, 0xFFD98A, 0xF9B3CC },
            0x2C1608, 0x634535, 0xB8430A, 0xFFFFFF, 0xFFFDFA),
        Midnight,
        Create("Aurora", true, 0x07131A, 0x0B1D24, new[] { 0x0C5548, 0x4B3390, 0x105268, 0x145A36 },
            0xEFFBF7, 0xAEC8C4, 0x3DDCA4, 0x04231A, 0x0F1F26),
        Create("Ocean", true, 0x05131F, 0x08243A, new[] { 0x0B4A74, 0x095664, 0x1C3F8C, 0x0A507A },
            0xEDF7FF, 0xABC3D6, 0x43C3FF, 0x03202F, 0x0B2031),
        Create("Nebula", true, 0x140B20, 0x211033, new[] { 0x74288F, 0x3B2C96, 0x9A2A6B, 0x54309A },
            0xFBF3FF, 0xCBBBD7, 0xE08BFF, 0x2A0838, 0x1F142D),
        Create("Ember", true, 0x170C0A, 0x26120E, new[] { 0x8E3516, 0x8A2340, 0x7F5216, 0x732B1E },
            0xFFF5F0, 0xD8C1B8, 0xFF9250, 0x331203, 0x241613),
        Create("Graphite", true, 0x111113, 0x1B1B1E, new[] { 0x3C3D42, 0x2E3036, 0x45464C, 0x33343A },
            0xF5F5F7, 0xB0B0B6, 0xF0F0F2, 0x141416, 0x1C1C1F),
    };
}
