using Microsoft.Terminal.Wpf;
using VibeTerminal.Core.Terminal;

namespace VibeTerminal.Terminal;

/// <summary>Bridges the Windows Terminal WPF control to a ConPTY shell session.</summary>
public sealed class ConPtyConnection : ITerminalConnection
{
    private readonly string _commandLine;
    private readonly string _workingDirectory;
    private readonly IReadOnlyDictionary<string, string>? _environment;
    private short _cols = 120, _rows = 30;
    // Output is pushed into the native terminal from the conpty thread. After Close() nothing may reach it,
    // so the view can be destroyed safely (no output racing into a freed terminal).
    private readonly object _gate = new();
    private bool _closed;

    public ConPtyConnection(string commandLine, string workingDirectory, IReadOnlyDictionary<string, string>? environment = null)
    {
        _commandLine = commandLine;
        _workingDirectory = workingDirectory;
        _environment = environment;
    }

    /// <summary>Called for every chunk of user input before it reaches the shell; return true to swallow it.</summary>
    public Func<string, bool>? InputFilter { get; set; }

    public ConPtySession? Session { get; private set; }
    /// <summary>Size last reported to the shell by the terminal control.</summary>
    public (int Rows, int Columns) Size => (_rows, _cols);

    public event EventHandler<TerminalOutputEventArgs>? TerminalOutput;
    /// <summary>Raw output copy for observers (activity tracking). Background thread.</summary>
    public event Action<string>? OutputObserved;
    public event Action<int>? Exited;

    public void Start()
    {
        if (Session != null) return;
        var s = ConPtySession.Start(_commandLine, _workingDirectory, _cols, _rows, _environment);
        s.Exited += code => Exited?.Invoke(code);
        Session = s;
        s.Output += data =>
        {
            lock (_gate)
            {
                if (_closed) return;
                TerminalOutput?.Invoke(this, new TerminalOutputEventArgs(data));
            }
            OutputObserved?.Invoke(data);
        };
    }

    /// <summary>Writes text into the terminal display only (not to the shell).</summary>
    public void Echo(string text)
    {
        lock (_gate)
            if (!_closed) TerminalOutput?.Invoke(this, new TerminalOutputEventArgs(text));
    }

    public void WriteInput(string data)
    {
        if (InputFilter?.Invoke(data) == true) return;
        Session?.Write(data);
    }

    public void Resize(uint rows, uint columns)
    {
        _rows = (short)Math.Clamp(rows, 1u, (uint)short.MaxValue);
        _cols = (short)Math.Clamp(columns, 1u, (uint)short.MaxValue);
        Session?.Resize(_cols, _rows);
    }

    public void Close()
    {
        lock (_gate) _closed = true;
        Session?.Dispose();
        Session = null;
    }
}
