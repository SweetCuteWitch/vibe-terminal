using System.Runtime.InteropServices;
using System.Windows;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Projects;
using VibeTerminal.Core.Storage;

namespace VibeTerminal;

public partial class App : Application
{
    private const string MutexName = "VibeTerminal.SingleInstance";
    public const string WindowTitle = "Vibe Terminal";
    private Mutex? _mutex;
    private HookPipeServer? _pipe;
    private bool _ownsMutex;

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowW(string? cls, string title);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A run with its own data folder (VIBE_TERMINAL_DATA_DIR, used by tests) is a separate instance.
        var dataDirForMutex = Environment.GetEnvironmentVariable("VIBE_TERMINAL_DATA_DIR");
        var mutexName = string.IsNullOrEmpty(dataDirForMutex)
            ? MutexName
            : MutexName + "." + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(dataDirForMutex.ToLowerInvariant())))[..16];
        _mutex = new Mutex(true, mutexName, out bool createdNew);
        _ownsMutex = createdNew;
        if (!createdNew)
        {
            var h = string.IsNullOrEmpty(dataDirForMutex) ? FindWindowW(null, WindowTitle) : IntPtr.Zero;
            if (h != IntPtr.Zero)
            {
                if (IsIconic(h)) ShowWindow(h, 9 /* SW_RESTORE */);
                SetForegroundWindow(h);
            }
            Shutdown();
            return;
        }

        // The chrome (tabs, status bar) is simple: render it in software so WPF doesn't create its own
        // Direct3D device next to the terminal renderer's — that device costs tens of MB in GPU drivers.
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        // A UI bug must not take down every running terminal: log it and keep going.
        DispatcherUnhandledException += (_, args) => { LogError(args.Exception); args.Handled = true; };

        var pipeName = HookEnv.PipeNameFor(Environment.ProcessId);
        _pipe = new HookPipeServer(pipeName);
        // VIBE_TERMINAL_DATA_DIR lets a test run use its own data folder instead of %APPDATA%\VibeTerminal.
        var dataDir = Environment.GetEnvironmentVariable("VIBE_TERMINAL_DATA_DIR");
        try
        {
            var window = new MainWindow(
                new SettingsStore(dataDir is { Length: > 0 } ? System.IO.Path.Combine(dataDir, "settings.json") : SettingsStore.DefaultPath),
                new ProjectStore(dataDir is { Length: > 0 } ? System.IO.Path.Combine(dataDir, "projects.json") : ProjectStore.DefaultPath),
                _pipe, pipeName);
            MainWindow = window;
            window.Show();
        }
        catch (Exception ex)
        {
            // Without this a half-built window is never shown, the process lives on invisibly and holds the
            // single-instance mutex, so every later launch silently does nothing.
            LogError(ex);
            MessageBox.Show($"Vibe Terminal не запустился:\n{ex.Message}\n\nПодробности: %APPDATA%\\VibeTerminal\\error.log",
                WindowTitle, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    public static void LogError(Exception ex)
    {
        try
        {
            var dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VibeTerminal");
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.AppendAllText(System.IO.Path.Combine(dir, "error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _pipe?.Dispose();
        if (_ownsMutex) _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
