namespace VibeTerminal.Core.Claude;

public static class HookEnv
{
    public const string SessionVar = "VIBE_TERMINAL_SESSION";
    public const string PipeVar = "VIBE_TERMINAL_PIPE";
    public static string PipeNameFor(int processId) => $"vibeterminal-{processId}";
}
