using System.IO;
using System.Windows;
using Microsoft.Terminal.Wpf;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Input;
using VibeTerminal.Core.Terminal;
using VibeTerminal.Shell;

namespace VibeTerminal.Terminal;

/// <summary>One terminal: the rendering control, its ConPTY shell, and its Claude status.</summary>
public sealed class TerminalSession : Observable, IDisposable
{
    private const string ExitedMessage = "\r\n\x1b[90m[процесс завершён — Enter для перезапуска]\x1b[0m\r\n";

    private readonly string _shellCommand;
    private readonly string _workingDirectory;
    private readonly IReadOnlyDictionary<string, string> _environment;
    private ConPtyConnection _connection;
    private volatile bool _bracketedPaste;
    private volatile bool _mouseReporting;
    private bool _exited;
    private int _number = 1;
    private bool _isActive;

    public TerminalSession(string shellCommand, string workingDirectory, string pipeName)
    {
        Id = Guid.NewGuid().ToString("N");
        _shellCommand = shellCommand;
        _workingDirectory = workingDirectory;
        _environment = new Dictionary<string, string>
        {
            [HookEnv.SessionVar] = Id,
            [HookEnv.PipeVar] = pipeName,
        };
        ShellName = Path.GetFileNameWithoutExtension(shellCommand.Trim('"'));
        Claude.StatusChanged += (_, _) => Raise(nameof(Status));

        Control = new TerminalControl { AutoResize = true, Focusable = true };
        _connection = CreateConnection();
        Control.Loaded += OnControlLoaded;
    }

    public string Id { get; }
    public string ShellName { get; }
    public TerminalControl Control { get; }
    public ClaudeStatusTracker Claude { get; } = new();
    public ClaudeStatus Status => Claude.Status;
    public ConPtySession? Pty => _connection.Session;
    public bool BracketedPaste => _bracketedPaste;
    public (int Rows, int Columns) PtySize => _connection.Size;

    public int Number { get => _number; set { if (Set(ref _number, value)) Raise(nameof(Title)); } }
    public string Title => $"{Number}: {ShellName}";
    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }

    public event Action<TerminalSession>? ShellExited;

    private bool _initialized;

    private void OnControlLoaded(object sender, RoutedEventArgs e)
    {
        if (_initialized) return;
        _initialized = true;
        Control.SetTheme(TerminalThemes.Campbell, TerminalThemes.ResolveFont(), TerminalThemes.FontSize, TerminalThemes.Background);
        if (TerminalViews.ContainerOf(Control) is { } container)
            new TerminalLinks(Control, () => _workingDirectory, () => _mouseReporting).Attach(container);
        Attach(_connection);
    }

    // The control reports its size to the connection only when its window moves or resizes. A terminal opened
    // into a window that is already laid out (or a restarted shell) would otherwise start at ConPTY's 120x30
    // default and Claude's UI would be drawn for the wrong width and height.
    private void Attach(ConPtyConnection connection)
    {
        if (Control.Rows > 0 && Control.Columns > 0) connection.Resize((uint)Control.Rows, (uint)Control.Columns);
        Control.Connection = connection;
    }

    private ConPtyConnection CreateConnection()
    {
        var c = new ConPtyConnection(_shellCommand, _workingDirectory, _environment) { InputFilter = OnInput };
        c.OutputObserved += TrackModes;
        c.Exited += _ => Application.Current?.Dispatcher.BeginInvoke(OnShellExited);
        return c;
    }

    private void TrackModes(string data)
    {
        // Track whether the foreground app enabled bracketed paste (DECSET 2004).
        int on = data.LastIndexOf("\x1b[?2004h", StringComparison.Ordinal);
        int off = data.LastIndexOf("\x1b[?2004l", StringComparison.Ordinal);
        if (on >= 0 || off >= 0) _bracketedPaste = on > off;
        // Mouse reporting (X10/normal/button/any-event tracking).
        int mOn = Math.Max(Math.Max(data.LastIndexOf("\x1b[?1000h", StringComparison.Ordinal), data.LastIndexOf("\x1b[?1002h", StringComparison.Ordinal)), data.LastIndexOf("\x1b[?1003h", StringComparison.Ordinal));
        int mOff = Math.Max(Math.Max(data.LastIndexOf("\x1b[?1000l", StringComparison.Ordinal), data.LastIndexOf("\x1b[?1002l", StringComparison.Ordinal)), data.LastIndexOf("\x1b[?1003l", StringComparison.Ordinal));
        if (mOn >= 0 || mOff >= 0) _mouseReporting = mOn > mOff;
    }

    // May run on the conpty thread too (the control answers terminal queries through the same path).
    private bool OnInput(string data)
    {
        if (_exited)
        {
            // conhost keeps win32-input-mode on after the shell exits, so Enter arrives as ESC[13;28;13;1;0;1_
            if (TerminalInput.ContainsEnter(data)) Application.Current?.Dispatcher.BeginInvoke(Restart);
            return true;
        }
        // Focus changes, key releases, bare modifiers (the Ctrl of Ctrl+2) and query replies are not the user answering Claude.
        if (TerminalInput.IsUserKeystroke(data)) OnUiThread(Claude.OnUserInput);
        return false;
    }

    private static void OnUiThread(Action action)
    {
        var d = Application.Current?.Dispatcher;
        if (d == null) return;
        if (d.CheckAccess()) action();
        else d.BeginInvoke(action);
    }

    private void OnShellExited()
    {
        if (_exited) return;
        _exited = true;
        _bracketedPaste = false;
        _mouseReporting = false;
        Claude.Reset();
        _connection.Echo(ExitedMessage);
        ShellExited?.Invoke(this);
    }

    public void Restart()
    {
        _exited = false;
        _connection.Echo("\x1b[2J\x1b[3J\x1b[H");
        _connection.Close();
        _connection = CreateConnection();
        Attach(_connection);
    }

    /// <summary>Sends text to the shell as a paste.</summary>
    public void Paste(string text)
    {
        if (string.IsNullOrEmpty(text) || _exited) return;
        text = text.Replace("\r\n", "\r").Replace('\n', '\r');
        if (_bracketedPaste) text = "\x1b[200~" + text + "\x1b[201~";
        Claude.OnUserInput();
        _connection.Session?.Write(text);
    }

    /// <summary>Ends the shell; the view stays (app shutdown: WPF tears the windows down itself).</summary>
    public void Close() => _connection.Close();

    /// <summary>Ends the shell and destroys the native terminal view (HWND, renderer thread, scrollback).
    /// Removing a HwndHost from the tree only parks its window, it is never freed.</summary>
    public void Dispose()
    {
        _connection.Close(); // after this no output reaches the native terminal
        TerminalViews.ContainerOf(Control)?.Dispose();
    }
}
