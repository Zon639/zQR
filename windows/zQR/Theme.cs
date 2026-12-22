using System.Windows.Media;

namespace ZQR;

static class Theme
{
    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI");
    public static readonly Brush Accent = Solid(0x1B, 0x6E, 0xF3);
    public static readonly Brush AccentHover = Solid(0x14, 0x5A, 0xCC);
    public static readonly Brush Surface = Solid(0xFF, 0xFF, 0xFF);
    public static readonly Brush Subtle = Solid(0xF1, 0xF4, 0xF9);
    public static readonly Brush SubtleHover = Solid(0xE2, 0xE8, 0xF2);
    public static readonly Brush Line = Solid(0xD5, 0xDC, 0xE7);
    public static readonly Brush Text = Solid(0x17, 0x20, 0x2E);
    public static readonly Brush Muted = Solid(0x5B, 0x67, 0x7A);
    public static readonly Brush WarningSurface = Solid(0xFF, 0xF3, 0xD6);
    public static readonly Brush WarningText = Solid(0x6B, 0x46, 0x00);

    static SolidColorBrush Solid(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}
