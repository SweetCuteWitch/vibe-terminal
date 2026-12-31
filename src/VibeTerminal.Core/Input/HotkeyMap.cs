namespace VibeTerminal.Core.Input;

public static class HotkeyMap
{
    private const int VK_TAB = 0x09, VK_C = 0x43, VK_N = 0x4E, VK_T = 0x54, VK_V = 0x56, VK_W = 0x57, VK_OEM_COMMA = 0xBC;

    /// <summary>Maps a key chord to an app command; <see cref="AppCommand.None"/> means "send to the terminal".</summary>
    public static AppCommand Resolve(int virtualKey, bool ctrl, bool shift, bool alt, bool hasSelection)
    {
        if (!ctrl || alt) return AppCommand.None;

        if (!shift)
        {
            if (virtualKey is >= 0x31 and <= 0x39) return AppCommand.SwitchProject1 + (virtualKey - 0x31);
            if (virtualKey is >= 0x61 and <= 0x69) return AppCommand.SwitchProject1 + (virtualKey - 0x61);
        }

        return (virtualKey, shift) switch
        {
            (VK_N, false) => AppCommand.NewProject,
            (VK_N, true) => AppCommand.NewTerminal,
            (VK_W, false) => AppCommand.CloseTerminal,
            (VK_W, true) => AppCommand.CloseProject,
            (VK_T, true) => AppCommand.ReopenProject,
            (VK_TAB, false) => AppCommand.NextTerminal,
            (VK_TAB, true) => AppCommand.PrevTerminal,
            (VK_OEM_COMMA, false) => AppCommand.OpenSettings,
            (VK_C, false) => hasSelection ? AppCommand.Copy : AppCommand.None,
            (VK_V, false) => AppCommand.Paste,
            _ => AppCommand.None,
        };
    }
}
