using System.Windows.Media;

namespace VibeTerminal.Shell;

public static class TabColors
{
    public static readonly IReadOnlyList<(string Name, string Hex)> Palette =
    [
        ("Красный", "#E06C75"), ("Оранжевый", "#D19A66"), ("Жёлтый", "#E5C07B"), ("Зелёный", "#98C379"),
        ("Бирюзовый", "#56B6C2"), ("Синий", "#61AFEF"), ("Фиолетовый", "#C678DD"), ("Розовый", "#FF79C6"),
        ("Серый", "#7F848E"), ("Белый", "#ABB2BF"),
    ];

    public static Brush ToBrush(string? hex, double opacity = 1.0)
    {
        if (hex == null) return Brushes.Transparent;
        try
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)) { Opacity = opacity };
            b.Freeze();
            return b;
        }
        catch (FormatException) { return Brushes.Transparent; }
    }
}
