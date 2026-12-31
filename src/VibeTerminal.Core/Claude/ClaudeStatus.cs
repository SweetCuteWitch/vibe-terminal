namespace VibeTerminal.Core.Claude;

public enum ClaudeStatus { None, Working, Attention }

/// <summary>Claude Code state of one terminal, driven by hook events.</summary>
public sealed class ClaudeStatusTracker
{
    private bool _mainBusy;
    private bool _waiting;
    private bool _finishedUnseen;
    private bool _viewed;
    private readonly HashSet<string> _agents = new();

    public ClaudeStatus Status { get; private set; } = ClaudeStatus.None;
    public bool WaitingForPermission => _waiting;
    public int RunningSubagents => _agents.Count;
    /// <summary>True when the latest status change was Claude finishing work (Stop/StopFailure/last subagent),
    /// not an interrupt, a reset or a closed terminal. Read it inside <see cref="StatusChanged"/>.</summary>
    public bool LastChangeWasCompletion { get; private set; }

    /// <summary>(old, new)</summary>
    public event Action<ClaudeStatus, ClaudeStatus>? StatusChanged;

    public bool IsViewed
    {
        get => _viewed;
        set
        {
            _viewed = value;
            if (value) _finishedUnseen = false;
            Update();
        }
    }

    public void Apply(HookEvent e)
    {
        switch (e.Event)
        {
            case "UserPromptSubmit": _mainBusy = true; _waiting = false; break;
            case "SubagentStart": if (e.AgentId != null) _agents.Add(e.AgentId); break;
            case "SubagentStop": if (e.AgentId != null) _agents.Remove(e.AgentId); break;
            case "Stop" or "StopFailure": _mainBusy = false; _waiting = false; break;
            case "Notification" when AsksTheUser(e.NotificationType): _waiting = true; break;
            case "Interrupt":
                // Esc / denied permission: the user is right there, and subagents of the cancelled turn may never report SubagentStop.
                _mainBusy = _waiting = false;
                _agents.Clear();
                Update(suppressFinished: true);
                return;
            case "SessionEnd": Reset(); return;
            default: return;
        }
        Update();
    }

    /// <summary>Notification types that mean Claude is blocked on the user (null: older Claude Code without the field).</summary>
    private static bool AsksTheUser(string? type) =>
        type is null or "permission_prompt" or "elicitation_dialog" or "elicitation_url_dialog";

    public void OnUserInput()
    {
        if (!_waiting) return;
        _waiting = false;
        Update();
    }

    public void Reset()
    {
        _mainBusy = _waiting = _finishedUnseen = false;
        _agents.Clear();
        Update(suppressFinished: true);
    }

    private ClaudeStatus Compute() =>
        (_mainBusy && !_waiting) || _agents.Count > 0 ? ClaudeStatus.Working
        : _waiting || _finishedUnseen ? ClaudeStatus.Attention
        : ClaudeStatus.None;

    private void Update(bool suppressFinished = false)
    {
        var old = Status;
        var next = Compute();
        bool completion = false;
        if (next == ClaudeStatus.Working) _finishedUnseen = false;
        else if (old == ClaudeStatus.Working && !_waiting && !suppressFinished)
        {
            completion = true;
            if (!_viewed)
            {
                _finishedUnseen = true;
                next = Compute();
            }
        }
        if (next == old) return;
        Status = next;
        LastChangeWasCompletion = completion;
        StatusChanged?.Invoke(old, next);
    }

    public static ClaudeStatus Combine(IEnumerable<ClaudeStatus> statuses)
    {
        var result = ClaudeStatus.None;
        foreach (var s in statuses)
        {
            if (s == ClaudeStatus.Working) return s;
            if (s == ClaudeStatus.Attention) result = s;
        }
        return result;
    }
}
