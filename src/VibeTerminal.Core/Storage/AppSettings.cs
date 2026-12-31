namespace VibeTerminal.Core.Storage;

/// <param name="Shell">"auto" | "pwsh" | "powershell" | full path to an executable.</param>
public sealed record AppSettings(string DefaultFolder, string Shell, bool Notifications = true)
{
    public static AppSettings Default { get; } =
        new(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "auto", true);
}

public sealed class SettingsStore(string path)
{
    public static string DefaultPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VibeTerminal", "settings.json");

    public AppSettings Load() => AtomicJsonFile.Read<AppSettings>(path) ?? AppSettings.Default;
    public void Save(AppSettings settings) => AtomicJsonFile.Write(path, settings);
}
