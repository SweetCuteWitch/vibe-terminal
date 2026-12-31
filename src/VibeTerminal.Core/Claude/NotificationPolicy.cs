namespace VibeTerminal.Core.Claude;

public enum NotifyKind { None, Finished, NeedsPermission }

public static class NotificationPolicy
{
    public static NotifyKind Decide(ClaudeStatus previous, ClaudeStatus current, bool waitingForPermission, bool completedWork, bool terminalVisible, bool enabled)
    {
        if (!enabled || terminalVisible || previous == current) return NotifyKind.None;
        if (current == ClaudeStatus.Attention && waitingForPermission) return NotifyKind.NeedsPermission;
        if (completedWork && previous == ClaudeStatus.Working && current != ClaudeStatus.Working && !waitingForPermission) return NotifyKind.Finished;
        return NotifyKind.None;
    }
}
