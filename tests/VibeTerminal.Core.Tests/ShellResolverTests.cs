using VibeTerminal.Core.Terminal;

namespace VibeTerminal.Core.Tests;

public class ShellResolverTests
{
    [Fact]
    public void Shell_auto_prefers_pwsh() =>
        Assert.Contains("pwsh.exe", ShellResolver.Resolve("auto", _ => true, () => @"C:\pwsh\pwsh.exe"));

    [Fact]
    public void Shell_auto_falls_back_to_windows_powershell() =>
        Assert.EndsWith(@"WindowsPowerShell\v1.0\powershell.exe", ShellResolver.Resolve("auto", _ => true, () => null).Trim('"'));

    [Fact]
    public void Shell_custom_path_used_when_exists() =>
        Assert.Equal(@"C:\tools\nu.exe", ShellResolver.Resolve(@"C:\tools\nu.exe", _ => true, () => null).Trim('"'));

    [Fact]
    public void Shell_custom_path_with_spaces_is_quoted() =>
        Assert.Equal("\"C:\\My Tools\\nu.exe\"", ShellResolver.Resolve(@"C:\My Tools\nu.exe", _ => true, () => null));

    [Fact]
    public void Shell_custom_missing_falls_back_to_auto() =>
        Assert.Contains("pwsh.exe", ShellResolver.Resolve(@"C:\nope\x.exe", _ => false, () => @"C:\pwsh\pwsh.exe"));

    [Fact]
    public void Shell_powershell_forces_windows_powershell() =>
        Assert.EndsWith("powershell.exe", ShellResolver.Resolve("powershell", _ => true, () => @"C:\pwsh\pwsh.exe").Trim('"'));
}
