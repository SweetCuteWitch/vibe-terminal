using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using VibeTerminal.Core.Monitor;
using VibeTerminal.Core.Updates;
using VibeTerminal.Shell;

namespace VibeTerminal;

public partial class MainWindow
{
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromHours(6) };
    private UpdateInfo? _update;
    private bool _updating;

    private void InitUpdates()
    {
        _updateTimer.Tick += async (_, _) => await CheckForUpdate();
        _updateTimer.Start();
        // Not at the very start: the first seconds belong to spinning up every project's shell.
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        first.Tick += async (_, _) => { first.Stop(); await CheckForUpdate(); };
        first.Start();
    }

    private async Task CheckForUpdate()
    {
        if (_updating) return;
        var info = await UpdateService.CheckAsync();
        if (info == null || _updating) return;
        _update = info;
        UpdateButton.Content = $"⬇ Обновить до {info.Version}";
        UpdateButton.ToolTip = string.IsNullOrWhiteSpace(info.Notes)
            ? $"Доступна версия {info.Version} (сейчас {UpdateService.Current})"
            : $"Версия {info.Version} (сейчас {UpdateService.Current}):\n{info.Notes.Trim()}";
        UpdateButton.Visibility = Visibility.Visible;
    }

    private async void UpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_update is not { } info || _updating) return;

        var snapshot = ProcessSnapshot.Take();
        var busy = _tabs.Where(t => t.Terminals.Any(s => s.Pty is { HasExited: false } p && ProcessTree.HasActiveChildren(snapshot, p.ProcessId, ProcessSnapshot.StartTimeOf)))
            .Select(t => t.Name).ToList();
        var question = $"Обновить Vibe Terminal до версии {info.Version}?\n\nПриложение перезапустится, терминалы откроются заново в тех же папках.";
        if (busy.Count > 0) question += "\n\nСейчас работают процессы в проектах:\n  " + string.Join("\n  ", busy) + "\nОни будут остановлены.";
        if (MessageBox.Show(this, question, "Vibe Terminal", MessageBoxButton.YesNo,
                busy.Count > 0 ? MessageBoxImage.Warning : MessageBoxImage.Question) != MessageBoxResult.Yes) return;

        _updating = true;
        UpdateButton.IsEnabled = false;
        try
        {
            var files = await UpdateService.DownloadAsync(info, new Progress<int>(p => UpdateButton.Content = $"Скачивание… {p}%"));
            UpdateButton.Content = "Установка…";
            UpdateInstaller.Apply(files, UpdateService.AppDir);
        }
        catch (Exception ex)
        {
            App.LogError(ex);
            _updating = false;
            UpdateButton.IsEnabled = true;
            UpdateButton.Content = $"⬇ Обновить до {info.Version}";
            MessageBox.Show(this, $"Не удалось обновить: {ex.Message}\n\nТекущая версия не тронута. Новую можно скачать вручную:\nhttps://github.com/{ReleaseFeed.Repository}/releases/latest",
                "Vibe Terminal", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // The new copy waits for this process to exit (single instance), then opens the same projects.
        Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{App.AfterUpdateArg} {Environment.ProcessId}") { UseShellExecute = false });
        _closingConfirmed = true;
        Close();
    }
}
