using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using VibeTerminal.Core.Claude;
using VibeTerminal.Shell;
using VibeTerminal.Terminal;

namespace VibeTerminal;

// Popups when Claude in a background terminal finishes or needs permission.
public partial class MainWindow
{
    private readonly NotificationManager _notifications = new();

    private partial void InitNotifications() { }

    partial void OnStatusChanged(ProjectTab tab, TerminalSession session, ClaudeStatus old, ClaudeStatus now)
    {
        if (!_sessionsById.ContainsKey(session.Id)) return; // closed terminal: its shell exit is not news
        bool visible = _active == tab && tab.ActiveTerminal == session && WindowState != WindowState.Minimized && IsActive;
        var kind = NotificationPolicy.Decide(old, now, session.Claude.WaitingForPermission, session.Claude.LastChangeWasCompletion, visible, _settings.Notifications);
        if (kind == NotifyKind.None) return;

        var name = tab.Terminals.Count > 1 ? $"{tab.Name} · {session.Number}" : tab.Name;
        var (title, text) = kind == NotifyKind.NeedsPermission
            ? ($"{name}: ждёт разрешения", "Claude ждёт вашего ответа")
            : ($"{name}: готово", "Claude закончил работу");
        _notifications.Show(title, text, tab.ColorBrush, () =>
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
            if (_tabs.Contains(tab) && tab.Terminals.Contains(session)) Activate(tab, session);
        });
        FlashTaskbar();
    }

    /// <summary>Lights up the taskbar button (orange) until the window is brought to the foreground.</summary>
    private void FlashTaskbar()
    {
        if (IsActive) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        const uint FLASHW_TRAY = 0x2, FLASHW_TIMERNOFG = 0xC;
        var info = new FLASHWINFO
        {
            cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(), hwnd = hwnd,
            dwFlags = FLASHW_TRAY | FLASHW_TIMERNOFG, uCount = 3, dwTimeout = 0,
        };
        FlashWindowEx(ref info);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO { public uint cbSize; public IntPtr hwnd; public uint dwFlags; public uint uCount; public uint dwTimeout; }

    [DllImport("user32.dll")] private static extern bool FlashWindowEx(ref FLASHWINFO info);
}
