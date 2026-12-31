using System.Windows.Media;
using Microsoft.Terminal.Wpf;

namespace VibeTerminal.Terminal;

public static class TerminalThemes
{
    public const string FontFamily = "Cascadia Mono";
    public const string FallbackFontFamily = "Consolas";
    public const short FontSize = 11;
    public static readonly Color Background = Color.FromRgb(0x0C, 0x0C, 0x0C);

    private static uint Rgb(byte r, byte g, byte b) => (uint)(r | (g << 8) | (b << 16)); // COLORREF

    /// <summary>Campbell palette (Windows Terminal default).</summary>
    public static TerminalTheme Campbell => new()
    {
        DefaultBackground = Rgb(0x0C, 0x0C, 0x0C),
        DefaultForeground = Rgb(0xCC, 0xCC, 0xCC),
        DefaultSelectionBackground = Rgb(0x26, 0x4F, 0x78),
        CursorStyle = CursorStyle.BlinkingBar,
        ColorTable =
        [
            Rgb(0x0C, 0x0C, 0x0C), Rgb(0xC5, 0x0F, 0x1F), Rgb(0x13, 0xA1, 0x0E), Rgb(0xC1, 0x9C, 0x00),
            Rgb(0x00, 0x37, 0xDA), Rgb(0x88, 0x17, 0x98), Rgb(0x3A, 0x96, 0xDD), Rgb(0xCC, 0xCC, 0xCC),
            Rgb(0x76, 0x76, 0x76), Rgb(0xE7, 0x48, 0x56), Rgb(0x16, 0xC6, 0x0C), Rgb(0xF9, 0xF1, 0xA5),
            Rgb(0x3B, 0x78, 0xFF), Rgb(0xB4, 0x00, 0x9E), Rgb(0x61, 0xD6, 0xD6), Rgb(0xF2, 0xF2, 0xF2),
        ],
    };

    public static string ResolveFont() =>
        Fonts.SystemFontFamilies.Any(f => f.Source.Equals(FontFamily, StringComparison.OrdinalIgnoreCase))
            ? FontFamily : FallbackFontFamily;
}
