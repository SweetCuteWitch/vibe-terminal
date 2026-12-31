using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Monitor;
using VibeTerminal.Shell;
using VibeTerminal.Terminal;

namespace VibeTerminal;

// Tab context menu, settings, Claude hooks banner.
public partial class MainWindow
{
    partial void InitExtras()
    {
        try
        {
            if (!ClaudeHooksInstaller.IsInstalled(ClaudeHooksInstaller.DefaultSettingsPath, SettingsWindow.HookExePath))
                HooksBanner.Visibility = Visibility.Visible;
        }
        catch { /* unreadable settings.json: don't nag */ }
        InitMonitor();
        InitNotifications();
        InitUpdates();
    }

    partial void OpenSettingsImpl()
    {
        var w = new SettingsWindow(_settings) { Owner = this };
        if (w.ShowDialog() == true)
        {
            _settings = w.Result;
            _settingsStore.Save(_settings);
        }
        if (ClaudeHooksInstaller.IsInstalled(ClaudeHooksInstaller.DefaultSettingsPath, SettingsWindow.HookExePath))
            HooksBanner.Visibility = Visibility.Collapsed;
    }

    partial void ConnectHooksImpl()
    {
        if (SettingsWindow.ConnectHooks(this)) HooksBanner.Visibility = Visibility.Collapsed;
    }

    private void ProjectTab_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not ProjectTab tab) return;
        e.Handled = true;
        var menu = new ContextMenu();

        var colors = new MenuItem { Header = "Цвет" };
        foreach (var (name, hex) in TabColors.Palette)
            colors.Items.Add(ColorItem(tab, name, hex));
        colors.Items.Add(new Separator());
        colors.Items.Add(ColorItem(tab, "Без цвета", null));
        menu.Items.Add(colors);

        menu.Items.Add(Item("Переименовать…", () =>
        {
            var name = DarkDialog.Prompt(this, "Переименовать проект", "Название вкладки (пусто — имя папки):", tab.Name);
            if (name == null) return;
            int i = _tabs.IndexOf(tab);
            _projects.Rename(i, name);
            tab.Entry = _projects.Items[i];
        }));
        menu.Items.Add(Item("Открыть в проводнике", () =>
        {
            if (System.IO.Directory.Exists(tab.Entry.Path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{tab.Entry.Path}\"") { UseShellExecute = true });
        }));
        menu.Items.Add(Item("Новый терминал", () => { Activate(tab); NewTerminal(); }, "Ctrl+Shift+N", enabled: !tab.IsMissing));
        menu.Items.Add(new Separator());
        menu.Items.Add(Item("Закрыть проект", () => CloseProject(tab), "Ctrl+Shift+W"));

        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    private MenuItem ColorItem(ProjectTab tab, string name, string? hex)
    {
        var item = Item(name, () =>
        {
            int i = _tabs.IndexOf(tab);
            _projects.SetColor(i, hex);
            tab.Entry = _projects.Items[i];
        });
        item.Icon = new Ellipse
        {
            Width = 12, Height = 12, Fill = hex == null ? Brushes.Transparent : TabColors.ToBrush(hex),
            Stroke = hex == null ? Brushes.Gray : null, StrokeThickness = 1,
        };
        item.IsChecked = tab.Entry.Color == hex;
        return item;
    }

    private static MenuItem Item(string header, Action action, string? gesture = null, bool enabled = true)
    {
        var item = new MenuItem { Header = header, InputGestureText = gesture, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    // Implemented in MainWindow.Monitor.cs / MainWindow.Notifications.cs.
    private partial void InitMonitor();
    private partial void InitNotifications();
}
