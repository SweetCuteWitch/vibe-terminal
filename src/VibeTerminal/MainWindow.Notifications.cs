using System.Windows;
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
    }
}
