using System.Globalization;
using VibeTerminal.Core.Monitor;

namespace VibeTerminal.Core.Tests;

public class ResourceFormatTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const ulong MB = 1024 * 1024, GB = 1024 * MB;

    [Fact] public void Megabytes_below_a_gigabyte() => Assert.Equal("420 MB", ResourceFormat.Bytes(420 * MB, Inv));
    [Fact] public void Gigabytes_with_one_decimal() => Assert.Equal("9.8 GB", ResourceFormat.Bytes((ulong)(9.8 * GB), Inv));
    [Fact] public void Zero_bytes() => Assert.Equal("0 MB", ResourceFormat.Bytes(0, Inv));
    [Fact] public void Memory_line() => Assert.Equal("RAM 9.8 / 16.0 GB", ResourceFormat.Memory((ulong)(9.8 * GB), 16 * GB, Inv));
    [Fact] public void Percent_is_rounded() => Assert.Equal("13%", ResourceFormat.Percent(12.6));
    [Fact] public void Russian_culture_uses_comma() => Assert.Equal("9,8 GB", ResourceFormat.Bytes((ulong)(9.8 * GB), new CultureInfo("ru-RU")));
}
