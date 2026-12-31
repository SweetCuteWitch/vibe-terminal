namespace VibeTerminal.Core.Terminal;

public static class ShellResolver
{
    private static string WindowsPowerShell =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");

    /// <summary>Returns a command line for the configured shell (path quoted when it contains spaces).</summary>
    public static string Resolve(string setting, Func<string, bool> fileExists, Func<string?> findPwshOnPath)
    {
        string path = setting switch
        {
            "pwsh" => findPwshOnPath() ?? WindowsPowerShell,
            "powershell" => WindowsPowerShell,
            "auto" or "" or null => findPwshOnPath() ?? WindowsPowerShell,
            _ when fileExists(setting) => setting,
            _ => findPwshOnPath() ?? WindowsPowerShell,
        };
        return path.Contains(' ') ? $"\"{path}\"" : path;
    }

    public static string Resolve(string setting) => Resolve(setting, File.Exists, FindPwshOnPath);

    public static string? FindPwshOnPath() =>
        (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(dir => { try { return System.IO.Path.Combine(dir, "pwsh.exe"); } catch { return null; } })
            .FirstOrDefault(p => p != null && File.Exists(p));
}
