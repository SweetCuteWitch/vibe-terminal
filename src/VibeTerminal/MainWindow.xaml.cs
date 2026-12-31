using System.IO;
using System.Windows;
using VibeTerminal.Terminal;

namespace VibeTerminal;

public partial class MainWindow : Window
{
    private ConPtyConnection? _conn;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) =>
        {
            Term.SetTheme(TerminalThemes.Campbell, TerminalThemes.ResolveFont(), TerminalThemes.FontSize, TerminalThemes.Background);
            var dir = @"D:\cugop\pet-projects\tetris";
            if (!Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _conn = new ConPtyConnection(TempShell(), dir);
            Term.Connection = _conn;
            Term.Focus();
        };
        Closed += (_, _) => _conn?.Close();
    }

    private static string TempShell()
    {
        var pwsh = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';')
            .Select(p => Path.Combine(p.Trim(), "pwsh.exe")).FirstOrDefault(File.Exists);
        return pwsh != null ? $"\"{pwsh}\"" : "powershell.exe";
    }
}
