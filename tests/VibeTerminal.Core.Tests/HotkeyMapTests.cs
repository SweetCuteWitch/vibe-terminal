using VibeTerminal.Core.Input;

namespace VibeTerminal.Core.Tests;

public class HotkeyMapTests
{
    private static AppCommand R(int vk, bool ctrl = true, bool shift = false, bool alt = false, bool sel = false)
        => HotkeyMap.Resolve(vk, ctrl, shift, alt, sel);

    [Theory]
    [InlineData(0x31, 1)] [InlineData(0x35, 5)] [InlineData(0x39, 9)] [InlineData(0x61, 1)] [InlineData(0x69, 9)]
    public void Ctrl_digits_switch_projects(int vk, int n) =>
        Assert.Equal(AppCommand.SwitchProject1 + (n - 1), R(vk));

    [Fact]
    public void Ctrl_C_copies_only_with_selection()
    {
        Assert.Equal(AppCommand.None, R(0x43));
        Assert.Equal(AppCommand.Copy, R(0x43, sel: true));
    }

    [Fact] public void Ctrl_V_pastes() => Assert.Equal(AppCommand.Paste, R(0x56));
    [Fact] public void Ctrl_Shift_T_reopens() => Assert.Equal(AppCommand.ReopenProject, R(0x54, shift: true));
    [Fact] public void Ctrl_T_passes_through() => Assert.Equal(AppCommand.None, R(0x54));
    [Fact] public void Ctrl_N_new_project() => Assert.Equal(AppCommand.NewProject, R(0x4E));
    [Fact] public void Ctrl_Shift_N_new_terminal() => Assert.Equal(AppCommand.NewTerminal, R(0x4E, shift: true));
    [Fact] public void Ctrl_W_closes_terminal() => Assert.Equal(AppCommand.CloseTerminal, R(0x57));
    [Fact] public void Ctrl_Shift_W_closes_project() => Assert.Equal(AppCommand.CloseProject, R(0x57, shift: true));
    [Fact] public void Ctrl_Tab_next_terminal() => Assert.Equal(AppCommand.NextTerminal, R(0x09));
    [Fact] public void Ctrl_Shift_Tab_prev_terminal() => Assert.Equal(AppCommand.PrevTerminal, R(0x09, shift: true));
    [Fact] public void Ctrl_comma_settings() => Assert.Equal(AppCommand.OpenSettings, R(0xBC));
    [Fact] public void Alt_combinations_pass_through() => Assert.Equal(AppCommand.None, R(0x31, alt: true));
    [Fact] public void Plain_letters_pass_through() => Assert.Equal(AppCommand.None, R(0x41, ctrl: false));
    [Fact] public void Ctrl_Shift_digit_passes_through() => Assert.Equal(AppCommand.None, R(0x31, shift: true));
}
