using VibeTerminal.Core.Claude;
using static VibeTerminal.Core.Claude.ClaudeStatus;

namespace VibeTerminal.Core.Tests;

public class NotificationPolicyTests
{
    [Fact]
    public void Finished_when_working_stops_in_background() =>
        Assert.Equal(NotifyKind.Finished, NotificationPolicy.Decide(Working, Attention, waitingForPermission: false, completedWork: true, terminalVisible: false, enabled: true));

    [Fact]
    public void Finished_even_if_viewed_flag_made_it_none() =>
        Assert.Equal(NotifyKind.Finished, NotificationPolicy.Decide(Working, None, false, completedWork: true, false, true));

    [Fact]
    public void No_finished_when_work_was_reset_or_interrupted() =>
        Assert.Equal(NotifyKind.None, NotificationPolicy.Decide(Working, None, false, completedWork: false, false, true));

    [Fact]
    public void Permission_request_in_background() =>
        Assert.Equal(NotifyKind.NeedsPermission, NotificationPolicy.Decide(Working, Attention, waitingForPermission: true, completedWork: false, terminalVisible: false, enabled: true));

    [Fact]
    public void No_notify_when_visible() =>
        Assert.Equal(NotifyKind.None, NotificationPolicy.Decide(Working, Attention, false, true, terminalVisible: true, enabled: true));

    [Fact]
    public void No_notify_when_disabled() =>
        Assert.Equal(NotifyKind.None, NotificationPolicy.Decide(Working, Attention, false, true, false, enabled: false));

    [Fact]
    public void No_notify_when_attention_repeats() =>
        Assert.Equal(NotifyKind.None, NotificationPolicy.Decide(Attention, Attention, true, false, false, true));

    [Fact]
    public void No_notify_when_starting_work() =>
        Assert.Equal(NotifyKind.None, NotificationPolicy.Decide(None, Working, false, false, false, true));
}
