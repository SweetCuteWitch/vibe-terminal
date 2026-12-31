namespace VibeTerminal.Core.Input;

/// <summary>
/// Classifies what the terminal control sends to the shell. Under ConPTY the control talks win32-input-mode
/// (every key down AND up as <c>ESC [ Vk ; Sc ; Uc ; Kd ; Cs ; Rc _</c>) and also sends focus events and replies
/// to terminal queries — none of which is the user answering Claude.
/// </summary>
public static class TerminalInput
{
    /// <summary>True if the chunk contains a real key press (not a key release, a bare modifier, focus or a terminal reply).</summary>
    public static bool IsUserKeystroke(string data)
    {
        foreach (var k in Scan(data)) if (k.Keystroke) return true;
        return false;
    }

    /// <summary>True if the chunk contains an Enter key press, in plain or win32-input-mode encoding.</summary>
    public static bool ContainsEnter(string data)
    {
        foreach (var k in Scan(data)) if (k.Enter) return true;
        return false;
    }

    private readonly record struct Key(bool Keystroke, bool Enter);

    private const char Esc = '\x1b';

    private static IEnumerable<Key> Scan(string s)
    {
        int i = 0;
        while (i < s.Length)
        {
            char c = s[i];
            if (c != Esc) { yield return new(true, c == '\r'); i++; continue; }
            if (i + 1 >= s.Length) { yield return new(true, false); break; } // the Esc key itself
            char n = s[i + 1];
            if (n == '[')
            {
                var (next, key) = Csi(s, i + 2);
                if (key is { } k) yield return k;
                i = next;
            }
            else if (n is ']' or 'P' or '_' or '^' or 'X') i = SkipString(s, i + 2); // OSC/DCS/APC/PM/SOS: terminal replies
            else { yield return new(true, n == '\r'); i += 2; } // Alt+key, legacy encoding
        }
    }

    private static (int Next, Key? Key) Csi(string s, int j)
    {
        char prefix = '\0';
        if (j < s.Length && s[j] is '<' or '=' or '>' or '?') prefix = s[j++];
        int paramStart = j;
        while (j < s.Length && s[j] is >= '0' and <= '?') j++;
        string parameters = s[paramStart..j];
        bool intermediates = false;
        while (j < s.Length && s[j] is >= ' ' and <= '/') { intermediates = true; j++; }
        if (j >= s.Length || s[j] is < '@' or > '~') return (s.Length, null); // incomplete
        char final = s[j++];

        if (prefix != '\0' || intermediates) return (j, null); // mouse, device/mode reports
        if (final == '_') return (j, Win32Key(parameters));
        if (final is 'I' or 'O' && parameters.Length == 0) return (j, null); // focus in/out
        if ("ABCDHFPQSZ~".Contains(final)) return (j, new Key(true, false)); // legacy cursor/function keys
        return (j, null); // other replies (cursor position report 'R', DA 'c', DSR 'n', …)
    }

    private static Key Win32Key(string parameters)
    {
        var p = parameters.Split(';');
        int Arg(int index) => index < p.Length && int.TryParse(p[index], out var v) ? v : 0;
        int vk = Arg(0), uc = Arg(2);
        bool down = Arg(3) == 1;
        if (!down || IsModifier(vk)) return new(false, false);
        return new(vk != 0 || uc != 0, vk == 0x0D || uc == '\r');
    }

    private static bool IsModifier(int vk) => vk is
        0x10 or 0x11 or 0x12 // Shift, Ctrl, Alt
        or 0x14 or 0x90 or 0x91 // Caps, Num, Scroll Lock
        or 0x5B or 0x5C // Win
        or (>= 0xA0 and <= 0xA5); // left/right Shift, Ctrl, Alt

    private static int SkipString(string s, int j)
    {
        for (; j < s.Length; j++)
        {
            if (s[j] == '\a') return j + 1;
            if (s[j] == Esc && j + 1 < s.Length && s[j + 1] == '\\') return j + 2;
        }
        return s.Length;
    }
}
