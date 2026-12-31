using VibeTerminal.Core.Input;

namespace VibeTerminal.Core.Tests;

public class TerminalInputTests
{
    // win32-input-mode key event as ConPTY asks the terminal to send it: ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _
    private static string Win32(int vk, int uc, bool down, int sc = 0, int cs = 0) =>
        $"\x1b[{vk};{sc};{uc};{(down ? 1 : 0)};{cs};1_";

    [Fact]
    public void Plain_text_is_a_keystroke() => Assert.True(TerminalInput.IsUserKeystroke("y"));

    [Fact]
    public void Win32_key_down_of_a_letter_is_a_keystroke() =>
        Assert.True(TerminalInput.IsUserKeystroke(Win32(0x59, 'y', down: true, sc: 21)));

    [Fact]
    public void Win32_key_up_is_not_a_keystroke() =>
        Assert.False(TerminalInput.IsUserKeystroke(Win32(0x59, 'y', down: false, sc: 21)));

    [Theory]
    [InlineData(0x10)] // Shift
    [InlineData(0x11)] // Ctrl — the bare Ctrl that starts Ctrl+2
    [InlineData(0x12)] // Alt
    [InlineData(0x14)] // Caps Lock
    [InlineData(0x5B)] // Win
    [InlineData(0xA2)] // left Ctrl
    public void Modifier_key_down_is_not_a_keystroke(int vk) =>
        Assert.False(TerminalInput.IsUserKeystroke(Win32(vk, 0, down: true)));

    [Theory]
    [InlineData("\x1b[I")]
    [InlineData("\x1b[O")]
    public void Focus_events_are_not_keystrokes(string data) => Assert.False(TerminalInput.IsUserKeystroke(data));

    [Theory]
    [InlineData("\x1b[?61;4;6;7;14;21;22;23;24;28;32;42c")] // DA1 reply
    [InlineData("\x1b[12;40R")]                               // cursor position report
    [InlineData("\x1b[?2004;1$y")]                            // mode report
    [InlineData("\x1b]10;rgb:cccc/cccc/cccc\x1b\\")]         // OSC colour reply, ST
    [InlineData("\x1b]11;rgb:0c0c/0c0c/0c0c\a")]             // OSC colour reply, BEL
    [InlineData("\x1bP1$r0m\x1b\\")]                          // DCS reply
    [InlineData("\x1b[<0;10;5M")]                             // SGR mouse
    public void Terminal_replies_are_not_keystrokes(string data) => Assert.False(TerminalInput.IsUserKeystroke(data));

    [Fact]
    public void Focus_followed_by_a_key_is_a_keystroke() =>
        Assert.True(TerminalInput.IsUserKeystroke("\x1b[I" + Win32(0x0D, 13, down: true, sc: 28)));

    [Fact]
    public void Lone_escape_is_a_keystroke() => Assert.True(TerminalInput.IsUserKeystroke("\x1b"));

    [Fact]
    public void Legacy_arrow_is_a_keystroke() => Assert.True(TerminalInput.IsUserKeystroke("\x1b[A"));

    [Fact]
    public void Win32_escape_key_is_a_keystroke() => Assert.True(TerminalInput.IsUserKeystroke(Win32(0x1B, 27, down: true, sc: 1)));

    // "Enter to restart" after the shell exited

    [Fact]
    public void Carriage_return_is_enter() => Assert.True(TerminalInput.ContainsEnter("\r"));

    [Fact]
    public void Win32_enter_key_down_is_enter() => Assert.True(TerminalInput.ContainsEnter(Win32(0x0D, 13, down: true, sc: 28)));

    [Fact]
    public void Win32_enter_key_up_is_not_enter() => Assert.False(TerminalInput.ContainsEnter(Win32(0x0D, 13, down: false, sc: 28)));

    [Fact]
    public void Other_win32_key_is_not_enter() => Assert.False(TerminalInput.ContainsEnter(Win32(0x41, 'a', down: true, sc: 30)));

    [Fact]
    public void Focus_event_is_not_enter() => Assert.False(TerminalInput.ContainsEnter("\x1b[I"));
}
