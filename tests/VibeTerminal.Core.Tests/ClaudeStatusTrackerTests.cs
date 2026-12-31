using VibeTerminal.Core.Claude;

namespace VibeTerminal.Core.Tests;

public class ClaudeStatusTrackerTests
{
    private static HookEvent E(string ev, string? agent = null, string? nt = null) => new("s1", ev, agent, nt);

    [Fact]
    public void Prompt_submit_sets_working()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        Assert.Equal(ClaudeStatus.Working, t.Status);
    }

    [Fact]
    public void Stop_when_not_viewed_sets_attention()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Stop"));
        Assert.Equal(ClaudeStatus.Attention, t.Status);
    }

    [Fact]
    public void Stop_when_viewed_sets_none()
    {
        var t = new ClaudeStatusTracker { IsViewed = true };
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Stop"));
        Assert.Equal(ClaudeStatus.None, t.Status);
    }

    [Fact]
    public void Subagents_keep_working_after_main_stop()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("SubagentStart", "a1"));
        t.Apply(E("Stop"));
        Assert.Equal(ClaudeStatus.Working, t.Status);
        t.Apply(E("SubagentStop", "a1"));
        Assert.Equal(ClaudeStatus.Attention, t.Status);
    }

    [Fact]
    public void Two_subagents_need_both_stops()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("SubagentStart", "a1"));
        t.Apply(E("SubagentStart", "a2"));
        t.Apply(E("SubagentStop", "a1"));
        Assert.Equal(ClaudeStatus.Working, t.Status);
        t.Apply(E("SubagentStop", "a2"));
        Assert.Equal(ClaudeStatus.Attention, t.Status);
    }

    [Fact]
    public void Notification_sets_attention_and_input_resumes_working()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Notification", nt: "permission_prompt"));
        Assert.Equal(ClaudeStatus.Attention, t.Status);
        Assert.True(t.WaitingForPermission);
        t.OnUserInput();
        Assert.Equal(ClaudeStatus.Working, t.Status);
        Assert.False(t.WaitingForPermission);
    }

    [Fact]
    public void Idle_notification_without_work_is_attention()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("Notification", nt: "idle_prompt"));
        Assert.Equal(ClaudeStatus.Attention, t.Status);
        t.OnUserInput();
        Assert.Equal(ClaudeStatus.None, t.Status);
    }

    [Fact]
    public void Viewing_clears_finished_but_not_waiting()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Stop"));
        t.IsViewed = true;
        Assert.Equal(ClaudeStatus.None, t.Status);

        t.IsViewed = false;
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Notification", nt: "permission_prompt"));
        t.IsViewed = true;
        Assert.Equal(ClaudeStatus.Attention, t.Status);
    }

    [Fact]
    public void Permission_wait_does_not_leave_stale_finished_flag()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Notification", nt: "permission_prompt"));
        t.OnUserInput();
        t.IsViewed = true;
        t.Apply(E("Stop"));
        Assert.Equal(ClaudeStatus.None, t.Status);
    }

    [Fact]
    public void Session_end_resets_everything()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("SubagentStart", "a1"));
        t.Apply(E("SessionEnd"));
        Assert.Equal(ClaudeStatus.None, t.Status);
        t.Apply(E("SubagentStop", "a1"));
        Assert.Equal(ClaudeStatus.None, t.Status);
    }

    [Fact]
    public void Reset_clears_state()
    {
        var t = new ClaudeStatusTracker();
        t.Apply(E("UserPromptSubmit"));
        t.Reset();
        Assert.Equal(ClaudeStatus.None, t.Status);
    }

    [Fact]
    public void StatusChanged_reports_old_and_new()
    {
        var t = new ClaudeStatusTracker();
        var log = new List<(ClaudeStatus, ClaudeStatus)>();
        t.StatusChanged += (o, n) => log.Add((o, n));
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("UserPromptSubmit"));
        t.Apply(E("Stop"));
        Assert.Equal([(ClaudeStatus.None, ClaudeStatus.Working), (ClaudeStatus.Working, ClaudeStatus.Attention)], log);
    }

    [Fact]
    public void Combine_prefers_working()
    {
        Assert.Equal(ClaudeStatus.Working, ClaudeStatusTracker.Combine([ClaudeStatus.Attention, ClaudeStatus.Working, ClaudeStatus.None]));
        Assert.Equal(ClaudeStatus.Attention, ClaudeStatusTracker.Combine([ClaudeStatus.None, ClaudeStatus.Attention]));
        Assert.Equal(ClaudeStatus.None, ClaudeStatusTracker.Combine([]));
    }
}

public class HookEventTests
{
    [Fact]
    public void Parse_reads_fields()
    {
        var e = HookEvent.Parse("{\"session\":\"abc\",\"event\":\"SubagentStart\",\"agent_id\":\"a1\",\"notification_type\":null}");
        Assert.Equal(new HookEvent("abc", "SubagentStart", "a1", null), e);
    }

    [Theory]
    [InlineData("{garbage")]
    [InlineData("")]
    [InlineData("{\"event\":\"Stop\"}")]
    public void Parse_garbage_returns_null(string line) => Assert.Null(HookEvent.Parse(line));
}
