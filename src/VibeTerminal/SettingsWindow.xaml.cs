using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Storage;

namespace VibeTerminal;

public partial class SettingsWindow : Window
{
    public static string HookExePath => Path.Combine(AppContext.BaseDirectory, "VibeTerminal.Hook.exe");

    public AppSettings Result { get; private set; }

    public SettingsWindow(AppSettings current)
    {
        InitializeComponent();
        Result = current;
        DefaultFolderBox.Text = current.DefaultFolder;
        NotificationsBox.IsChecked = current.Notifications;
        var tag = current.Shell is "auto" or "pwsh" or "powershell" ? current.Shell : "custom";
        ShellCombo.SelectedItem = ShellCombo.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == tag);
        if (tag == "custom") CustomShellBox.Text = current.Shell;
        RefreshHooks();
    }

    private void RefreshHooks()
    {
        bool installed = ClaudeHooksInstaller.IsInstalled(ClaudeHooksInstaller.DefaultSettingsPath, HookExePath);
        HooksStatus.Text = installed
            ? "✔ Подключено: статусы и уведомления Claude Code работают."
            : "Не подключено: иконки статуса и уведомления не будут работать.";
        ConnectButton.Content = installed ? "Переподключить" : "Подключить";
        DisconnectButton.IsEnabled = installed;
    }

    public static bool ConnectHooks(Window owner)
    {
        try
        {
            var backup = ClaudeHooksInstaller.Install(ClaudeHooksInstaller.DefaultSettingsPath, HookExePath, DateTime.Now);
            MessageBox.Show(owner,
                "Хуки Claude Code подключены.\n\n" +
                (backup.Length > 0 ? "Резервная копия прежних настроек:\n" + backup + "\n\n" : "") +
                "Уже запущенные сессии claude подхватят хуки после перезапуска.",
                "Vibe Terminal", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(owner, "Не удалось изменить " + ClaudeHooksInstaller.DefaultSettingsPath + ":\n" + ex.Message,
                "Vibe Terminal", MessageBoxButton.OK, MessageBoxImage.Error);
            return false;
        }
    }

    private void Connect_Click(object sender, RoutedEventArgs e) { ConnectHooks(this); RefreshHooks(); }

    private void Disconnect_Click(object sender, RoutedEventArgs e)
    {
        try { ClaudeHooksInstaller.Uninstall(ClaudeHooksInstaller.DefaultSettingsPath); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Vibe Terminal", MessageBoxButton.OK, MessageBoxImage.Error); }
        RefreshHooks();
    }

    private void ShellCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        CustomShellPanel.Visibility = (ShellCombo.SelectedItem as ComboBoxItem)?.Tag as string == "custom"
            ? Visibility.Visible : Visibility.Collapsed;

    private void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { InitialDirectory = Directory.Exists(DefaultFolderBox.Text) ? DefaultFolderBox.Text : null };
        if (d.ShowDialog(this) == true) DefaultFolderBox.Text = d.FolderName;
    }

    private void BrowseShell_Click(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Программы (*.exe)|*.exe" };
        if (d.ShowDialog(this) == true) CustomShellBox.Text = d.FileName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var tag = (string)((ComboBoxItem)ShellCombo.SelectedItem).Tag;
        var shell = tag == "custom" ? CustomShellBox.Text.Trim() : tag;
        if (tag == "custom" && !File.Exists(shell))
        {
            MessageBox.Show(this, "Файл не найден: " + shell, "Vibe Terminal", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var folder = DefaultFolderBox.Text.Trim();
        if (!Directory.Exists(folder))
        {
            MessageBox.Show(this, "Папка не найдена: " + folder, "Vibe Terminal", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        Result = new AppSettings(folder, shell, NotificationsBox.IsChecked == true);
        DialogResult = true;
    }
}
