using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using Microsoft.Terminal.Wpf;
using VibeTerminal.Core.Input;

namespace VibeTerminal.Terminal;

/// <summary>Ctrl+click on a link, file or folder in the terminal opens it (browser, default app, Explorer).
/// The engine cannot tell us what text is under the mouse, but its double-click selects a whole
/// space-delimited word (URLs and paths stay whole, even when wrapped across rows). So the Ctrl+click is
/// swallowed, replayed as a plain double-click at the same spot, and the selection is read (which also clears it).</summary>
internal sealed class TerminalLinks
{
    private const int WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202;
    private const int MK_LBUTTON = 0x1, MK_SHIFT = 0x4, MK_CONTROL = 0x8;
    private const int VK_SHIFT = 0x10, VK_LSHIFT = 0xA0;

    private readonly TerminalControl _control;
    private readonly Func<string> _baseDir;
    private readonly Func<bool> _mouseReporting;
    private bool _swallowUp;
    private bool _replaying;

    [DllImport("user32.dll")] private static extern IntPtr SendMessageW(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

    public TerminalLinks(TerminalControl control, Func<string> baseDir, Func<bool> mouseReporting)
    {
        _control = control;
        _baseDir = baseDir;
        _mouseReporting = mouseReporting;
    }

    public void Attach(TerminalContainer container) => container.MessageHook += OnMessage;

    private IntPtr OnMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_replaying) return IntPtr.Zero;
        if (msg == WM_LBUTTONDOWN && ((long)wParam & MK_CONTROL) != 0)
        {
            handled = true;
            _swallowUp = true;
            // Not from inside the window procedure: replaying clicks re-enters it.
            _control.Dispatcher.BeginInvoke(() => OpenAt(hwnd, lParam));
        }
        else if (msg == WM_LBUTTONUP && _swallowUp)
        {
            handled = true;
            _swallowUp = false;
        }
        return IntPtr.Zero;
    }

    private void OpenAt(IntPtr hwnd, IntPtr point)
    {
        string text;
        var saved = new byte[256];
        bool restore = false;
        _replaying = true;
        try
        {
            // When the app asked for mouse reports (e.g. a TUI), the engine forwards clicks to it unless Shift is
            // held; Shift makes the engine select instead, so the app never sees these clicks.
            bool shift = _mouseReporting();
            if (shift && GetKeyboardState(saved))
            {
                var withShift = (byte[])saved.Clone();
                withShift[VK_SHIFT] = withShift[VK_LSHIFT] = 0x80;
                restore = SetKeyboardState(withShift);
            }
            var w = (IntPtr)(MK_LBUTTON | (shift ? MK_SHIFT : 0));
            for (int i = 0; i < 2; i++)
            {
                SendMessageW(hwnd, WM_LBUTTONDOWN, w, point);
                SendMessageW(hwnd, WM_LBUTTONUP, (IntPtr)(shift ? MK_SHIFT : 0), point);
            }
            text = _control.GetSelectedText();
        }
        finally
        {
            if (restore) SetKeyboardState(saved);
            _replaying = false;
        }

        var target = LinkTarget.Resolve(text, _baseDir());
#if DEBUG
        // Test runs record what would open instead of opening browsers and files on the desktop.
        if (Environment.GetEnvironmentVariable("VIBE_TERMINAL_LINK_LOG") is { Length: > 0 } log)
        {
            System.IO.File.AppendAllText(log, $"[{text}] -> {(target == null ? "nothing" : $"{target.Kind} {target.Target}")}\n");
            return;
        }
#endif
        if (target == null) return;
        try
        {
            var psi = target.Kind == LinkKind.Folder
                ? new ProcessStartInfo("explorer.exe", $"\"{target.Target}\"")
                : new ProcessStartInfo(target.Target) { UseShellExecute = true };
            Process.Start(psi)?.Dispose();
        }
        catch (Exception ex) { App.LogError(ex); }
    }
}
