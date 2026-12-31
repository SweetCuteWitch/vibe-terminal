using Microsoft.Terminal.Wpf;
using VibeTerminal.Core.Terminal;

namespace VibeTerminal.Terminal;

/// <summary>Bridges the Windows Terminal WPF control to a ConPTY shell session.</summary>
public sealed class ConPtyConnection : ITerminalConnection
{
    private readonly string _commandLine;
    private readonly string _workingDirectory;
    private short _cols = 120, _rows = 30;

    public ConPtyConnection(string commandLine, string workingDirectory)
    {
        _commandLine = commandLine;
        _workingDirectory = workingDirectory;
    }

    public ConPtySession? Session { get; private set; }

    public event EventHandler<TerminalOutputEventArgs>? TerminalOutput;
    /// <summary>Raw output copy for observers (activity tracking). Background thread.</summary>
    public event Action<string>? OutputObserved;
    public event Action<int>? Exited;

    public void Start()
    {
        if (Session != null) return;
        var s = ConPtySession.Start(_commandLine, _workingDirectory, _cols, _rows);
        s.Exited += code => Exited?.Invoke(code);
        Session = s;
        s.Output += data =>
        {
            TerminalOutput?.Invoke(this, new TerminalOutputEventArgs(data));
            OutputObserved?.Invoke(data);
        };
    }

    /// <summary>Writes text into the terminal display only (not to the shell).</summary>
    public void Echo(string text) => TerminalOutput?.Invoke(this, new TerminalOutputEventArgs(text));

    public void WriteInput(string data) => Session?.Write(data);

    public void Resize(uint rows, uint columns)
    {
        _rows = (short)Math.Clamp(rows, 1u, (uint)short.MaxValue);
        _cols = (short)Math.Clamp(columns, 1u, (uint)short.MaxValue);
        Session?.Resize(_cols, _rows);
    }

    public void Close()
    {
        Session?.Dispose();
        Session = null;
    }
}
