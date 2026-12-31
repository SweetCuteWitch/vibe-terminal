using System.Globalization;

namespace VibeTerminal.Core.Monitor;

public static class ResourceFormat
{
    private const double MB = 1024 * 1024, GB = 1024 * MB;

    public static string Bytes(ulong bytes, IFormatProvider? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return bytes >= GB
            ? (bytes / GB).ToString("0.0", culture) + " GB"
            : (bytes / MB).ToString("0", culture) + " MB";
    }

    public static string Memory(ulong used, ulong total, IFormatProvider? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        return $"RAM {(used / GB).ToString("0.0", culture)} / {(total / GB).ToString("0.0", culture)} GB";
    }

    public static string Percent(double value) => Math.Round(value, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + "%";
}
