using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Input;
using VibeTerminal.Core.Monitor;
using VibeTerminal.Core.Projects;
using VibeTerminal.Core.Storage;
using VibeTerminal.Core.Terminal;
using VibeTerminal.Shell;
using VibeTerminal.Terminal;

namespace VibeTerminal;

public partial class MainWindow : Window
{
    private readonly SettingsStore _settingsStore;
    private readonly ProjectStore _projectStore;
    private readonly HookPipeServer _pipe;
    private readonly string _pipeName;
    private readonly ProjectList _projects;
    private readonly ObservableCollection<ProjectTab> _tabs = new();
    private readonly Dictionary<string, TerminalSession> _sessionsById = new();
    private readonly HotkeyHook _hotkeys;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(2) };
    private AppSettings _settings;
    private ProjectTab? _active;
    private bool _closingConfirmed;
    private bool _tickBusy;

    public MainWindow(SettingsStore settingsStore, ProjectStore projectStore, HookPipeServer pipe, string pipeName)
    {
        InitializeComponent();
        _settingsStore = settingsStore;
        _projectStore = projectStore;
        _pipe = pipe;
        _pipeName = pipeName;
        _settings = settingsStore.Load();

        var file = projectStore.Load();
        _projects = new ProjectList(file.Projects, Directory.Exists);
        RestorePlacement(file.Window);

        ProjectTabs.ItemsSource = _tabs;
        foreach (var entry in _projects.Items) _tabs.Add(CreateTab(entry));
        _projects.Changed += Save;

        if (_tabs.Count > 0) Activate(_tabs[Math.Clamp(file.ActiveIndex, 0, _tabs.Count - 1)]);
        UpdateEmptyState();

        _pipe.EventReceived += e => Dispatcher.BeginInvoke(() =>
        {
            if (_sessionsById.TryGetValue(e.Session, out var s)) s.Claude.Apply(e);
        });

        _hotkeys = new HotkeyHook(OnHotkey);
        TabStrip.Drop += TabStrip_Drop;
        TabStrip.DragOver += TabStrip_DragOver;
        _tick.Tick += async (_, _) => await OnTick();
        _tick.Start();
        StateChanged += (_, _) => OnWindowStateChanged();
        InitExtras();
    }

    /// <summary>Hook for later features (settings, monitor, notifications).</summary>
    partial void InitExtras();
    partial void OnSnapshot(IReadOnlyList<ProcInfo> snapshot);
    partial void OnWindowStateChanged();
    partial void OnStatusChanged(ProjectTab tab, TerminalSession session, ClaudeStatus old, ClaudeStatus now);

    // ───────────────────────── tabs & sessions ─────────────────────────

    private string ShellCommand => ShellResolver.Resolve(_settings.Shell);

    private ProjectTab CreateTab(ProjectEntry entry)
    {
        var tab = new ProjectTab(entry);
        if (!Directory.Exists(entry.Path)) tab.IsMissing = true;
        else AddTerminal(tab);
        return tab;
    }

    private TerminalSession AddTerminal(ProjectTab tab)
    {
        var s = new TerminalSession(ShellCommand, tab.Entry.Path, _pipeName);
        s.Control.Visibility = Visibility.Collapsed;
        s.Claude.StatusChanged += (o, n) => OnStatusChanged(tab, s, o, n);
        _sessionsById[s.Id] = s;
        TerminalHost.Children.Add(s.Control);
        tab.Terminals.Add(s);
        tab.ActiveTerminal ??= s;
        return s;
    }

    private void RemoveTerminal(ProjectTab tab, TerminalSession s)
    {
        int index = tab.Terminals.IndexOf(s);
        tab.Terminals.Remove(s);
        _sessionsById.Remove(s.Id);
        TerminalHost.Children.Remove(s.Control);
        s.Dispose();
        if (tab.ActiveTerminal == s)
            tab.ActiveTerminal = tab.Terminals.Count == 0 ? null : tab.Terminals[Math.Min(index, tab.Terminals.Count - 1)];
    }

    private void Activate(ProjectTab tab, TerminalSession? terminal = null)
    {
        var previous = _active?.ActiveTerminal;
        if (_active != null && _active != tab) _active.IsActive = false;
        _active = tab;
        tab.IsActive = true;
        if (terminal != null) tab.ActiveTerminal = terminal;

        var current = tab.ActiveTerminal;
        if (previous != null && previous != current)
        {
            previous.Control.Visibility = Visibility.Collapsed;
            previous.Claude.IsViewed = false;
        }

        TerminalTabs.ItemsSource = tab.Terminals;
        TerminalStrip.Visibility = tab.HasManyTerminals ? Visibility.Visible : Visibility.Collapsed;
        MissingState.Visibility = tab.IsMissing ? Visibility.Visible : Visibility.Collapsed;
        MissingPath.Text = tab.Entry.Path;

        if (current != null)
        {
            current.Control.Visibility = Visibility.Visible;
            current.Claude.IsViewed = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => current.Control.Focus());
        }
        UpdateEmptyState();
        Save();
        OnActivated();
    }

    partial void OnActivated();

    private void UpdateEmptyState()
    {
        EmptyState.Visibility = _tabs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        OpenFolderButton.Visibility = _tabs.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_tabs.Count == 0)
        {
            MissingState.Visibility = Visibility.Collapsed;
            TerminalStrip.Visibility = Visibility.Collapsed;
        }
    }

    private void RefreshTerminalStrip()
    {
        if (_active != null)
            TerminalStrip.Visibility = _active.HasManyTerminals ? Visibility.Visible : Visibility.Collapsed;
    }

    // ───────────────────────── commands ─────────────────────────

    private void OpenProject(string folder)
    {
        if (!Directory.Exists(folder)) return;
        var (index, added) = _projects.AddOrFind(folder);
        if (added) _tabs.Add(CreateTab(_projects.Items[index]));
        Activate(_tabs[index]);
    }

    private void NewProject()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Папка проекта",
            InitialDirectory = Directory.Exists(_settings.DefaultFolder)
                ? _settings.DefaultFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        if (dialog.ShowDialog(this) == true) OpenProject(dialog.FolderName);
    }

    private bool ConfirmClose(IEnumerable<TerminalSession> sessions, string what)
    {
        var snapshot = ProcessSnapshot.Take();
        bool busy = sessions.Any(s => s.Pty is { HasExited: false } p && ProcessTree.HasActiveChildren(snapshot, p.ProcessId, ProcessSnapshot.StartTimeOf));
        if (!busy) return true;
        return MessageBox.Show(this, $"В {what} запущены процессы. Закрыть?", "Vibe Terminal",
            MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
    }

    private void CloseProject(ProjectTab tab, bool confirm = true)
    {
        if (confirm && !ConfirmClose(tab.Terminals, $"проекте «{tab.Name}»")) return;
        int index = _tabs.IndexOf(tab);
        int activeIndex = _active == null ? -1 : _tabs.IndexOf(_active);
        foreach (var s in tab.Terminals.ToList()) RemoveTerminal(tab, s);
        _tabs.RemoveAt(index);
        if (_active == tab) _active = null;
        _projects.CloseAt(index);
        int next = ProjectList.ActiveAfterClose(activeIndex, index, _tabs.Count);
        if (next >= 0) Activate(_tabs[next]);
        else { TerminalTabs.ItemsSource = null; UpdateEmptyState(); Save(); }
    }

    private void ReopenProject()
    {
        int? index = _projects.ReopenLast();
        if (index is not { } i) return;
        if (_tabs.Count != _projects.Items.Count) _tabs.Insert(i, CreateTab(_projects.Items[i]));
        Activate(_tabs[i]);
    }

    private void NewTerminal()
    {
        if (_active == null || _active.IsMissing) return;
        var s = AddTerminal(_active);
        Activate(_active, s);
    }

    private void CloseTerminal()
    {
        if (_active?.ActiveTerminal is not { } s) return;
        if (_active.Terminals.Count <= 1) { CloseProject(_active); return; }
        if (!ConfirmClose([s], $"терминале {s.Title}")) return;
        var tab = _active;
        RemoveTerminal(tab, s);
        RefreshTerminalStrip();
        Activate(tab, tab.ActiveTerminal);
    }

    private void CycleTerminal(int delta)
    {
        if (_active is not { Terminals.Count: > 1 } tab || tab.ActiveTerminal is not { } cur) return;
        int i = (tab.Terminals.IndexOf(cur) + delta + tab.Terminals.Count) % tab.Terminals.Count;
        Activate(tab, tab.Terminals[i]);
    }

    private bool OnHotkey(int vk, bool ctrl, bool shift, bool alt)
    {
        if (!IsActive) return false; // dialogs and other windows of this thread keep their keys

        var cmd = HotkeyMap.Resolve(vk, ctrl, shift, alt, hasSelection: false);
        if (cmd == AppCommand.None && vk == 0x43 && ctrl && !shift && !alt)
        {
            // Ctrl+C: copy if there is a selection (reading it clears it), otherwise let ^C through.
            var text = _active?.ActiveTerminal?.Control.GetSelectedText();
            if (string.IsNullOrEmpty(text)) return false;
            Clipboard.SetText(text);
            return true;
        }

        switch (cmd)
        {
            case >= AppCommand.SwitchProject1 and <= AppCommand.SwitchProject9:
                int n = cmd - AppCommand.SwitchProject1;
                if (n < _tabs.Count) Activate(_tabs[n]);
                return true;
            case AppCommand.NewProject: NewProject(); return true;
            case AppCommand.CloseProject: if (_active != null) CloseProject(_active); return true;
            case AppCommand.ReopenProject: ReopenProject(); return true;
            case AppCommand.NewTerminal: NewTerminal(); return true;
            case AppCommand.CloseTerminal: CloseTerminal(); return true;
            case AppCommand.NextTerminal: CycleTerminal(+1); return true;
            case AppCommand.PrevTerminal: CycleTerminal(-1); return true;
            case AppCommand.OpenSettings: OpenSettings(); return true;
            case AppCommand.Paste:
                if (Clipboard.ContainsText()) _active?.ActiveTerminal?.Paste(Clipboard.GetText());
                return true;
            default: return false;
        }
    }

    partial void OpenSettingsImpl();
    private void OpenSettings() => OpenSettingsImpl();

    // ───────────────────────── mouse ─────────────────────────

    private Point _dragStart;
    private ProjectTab? _dragTab;

    private void ProjectTab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is not ProjectTab tab) return;
        _dragStart = e.GetPosition(this);
        _dragTab = tab;
        Activate(tab);
    }

    private void ProjectTab_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragTab == null || e.LeftButton != MouseButtonState.Pressed) return;
        var d = e.GetPosition(this) - _dragStart;
        if (Math.Abs(d.X) < SystemParameters.MinimumHorizontalDragDistance) return;
        var tab = _dragTab;
        _dragTab = null;
        DragDrop.DoDragDrop((DependencyObject)sender, new DataObject(typeof(ProjectTab), tab), DragDropEffects.Move);
    }

    private void ProjectTab_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _dragTab = null;
        if (e.ChangedButton == MouseButton.Middle && ((FrameworkElement)sender).Tag is ProjectTab tab) CloseProject(tab);
    }

    private void OpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_active is not { } tab || !Directory.Exists(tab.Entry.Path)) return;
        try { System.Diagnostics.Process.Start("explorer.exe", $"\"{tab.Entry.Path}\""); }
        catch (Exception ex) { App.LogError(ex); }
    }

    private void CloseProjectTab_Click(object sender, RoutedEventArgs e)
    {
        if (((FrameworkElement)sender).Tag is ProjectTab tab) CloseProject(tab);
    }

    private void EmptyState_Click(object sender, RoutedEventArgs e) => NewProject();

    private void ProjectTab_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(typeof(ProjectTab)) is not ProjectTab moving) return;
        if (((FrameworkElement)sender).Tag is not ProjectTab target || target == moving) return;
        int from = _tabs.IndexOf(moving), to = _tabs.IndexOf(target);
        _tabs.Move(from, to);
        _projects.Move(from, to);
        e.Handled = true;
    }

    private void TabStrip_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(ProjectTab)) ? DragDropEffects.Move
            : e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Link : DragDropEffects.None;
        e.Handled = true;
    }

    private void TabStrip_Drop(object sender, DragEventArgs e)
    {
        if (e.Handled || e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        foreach (var p in paths.Where(Directory.Exists)) OpenProject(p);
    }

    private void TerminalTab_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (_active != null && ((FrameworkElement)sender).Tag is TerminalSession s) Activate(_active, s);
    }

    private void NewProject_Click(object sender, RoutedEventArgs e) => NewProject();
    private void NewTerminal_Click(object sender, RoutedEventArgs e) => NewTerminal();
    private void Settings_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void RelocateProject_Click(object sender, RoutedEventArgs e)
    {
        if (_active is not { IsMissing: true } tab) return;
        var dialog = new OpenFolderDialog { Title = "Где теперь папка проекта «" + tab.Name + "»?" };
        if (dialog.ShowDialog(this) != true) return;
        int index = _tabs.IndexOf(tab);
        if (_projects.IndexOf(dialog.FolderName) is >= 0 and var existing && existing != index)
        {
            CloseProject(tab, confirm: false);
            Activate(_tabs[_projects.IndexOf(dialog.FolderName)]);
            return;
        }
        _projects.ReplacePath(index, dialog.FolderName);
        tab.Entry = _projects.Items[index];
        tab.IsMissing = false;
        AddTerminal(tab);
        Activate(tab);
    }

    private void RemoveMissingProject_Click(object sender, RoutedEventArgs e)
    {
        if (_active is { IsMissing: true } tab) CloseProject(tab, confirm: false);
    }

    partial void ConnectHooksImpl();
    private void ConnectHooks_Click(object sender, RoutedEventArgs e) => ConnectHooksImpl();
    private void HooksBannerClose_Click(object sender, RoutedEventArgs e) => HooksBanner.Visibility = Visibility.Collapsed;

    // ───────────────────────── periodic ─────────────────────────

    private async Task OnTick()
    {
        if (_tickBusy) return;
        _tickBusy = true;
        try
        {
            var snapshot = await Task.Run(ProcessSnapshot.Take);
            // Claude killed or closed without SessionEnd: clear its status.
            foreach (var s in _sessionsById.Values)
                if (s.Status != ClaudeStatus.None && s.Pty is { } p && !ProcessTree.HasActiveChildren(snapshot, p.ProcessId, ProcessSnapshot.StartTimeOf))
                    s.Claude.Reset();
            OnSnapshot(snapshot);
        }
        finally { _tickBusy = false; }
    }

    // ───────────────────────── persistence & closing ─────────────────────────

    private void Save()
    {
        try
        {
            _projectStore.Save(new ProjectsFile(_projects.Items.ToList(), _active == null ? -1 : _tabs.IndexOf(_active), CurrentPlacement()));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private WindowPlacement? _lastPlacement;

    private WindowPlacement? CurrentPlacement()
    {
        if (!IsLoaded) return _lastPlacement;
        var r = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        var p = new WindowPlacement(r.Left, r.Top, r.Width, r.Height, WindowState == WindowState.Maximized);
        if (p.IsValid) _lastPlacement = p;
        return _lastPlacement;
    }

    private void RestorePlacement(WindowPlacement? p)
    {
        _lastPlacement = p is { IsValid: true } ? p : null;
        if (p == null || p.Width < 200 || p.Height < 150) { WindowStartupLocation = WindowStartupLocation.CenterScreen; return; }
        var screen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var r = new Rect(p.Left, p.Top, p.Width, p.Height);
        if (!screen.IntersectsWith(r)) { Width = p.Width; Height = p.Height; WindowStartupLocation = WindowStartupLocation.CenterScreen; }
        else { Left = p.Left; Top = p.Top; Width = p.Width; Height = p.Height; }
        if (p.Maximized) WindowState = WindowState.Maximized;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_closingConfirmed)
        {
            var snapshot = ProcessSnapshot.Take();
            var busy = _tabs.Where(t => t.Terminals.Any(s => s.Pty is { HasExited: false } p && ProcessTree.HasActiveChildren(snapshot, p.ProcessId, ProcessSnapshot.StartTimeOf)))
                .Select(t => t.Name).ToList();
            if (busy.Count > 0 && MessageBox.Show(this,
                    "Ещё работают процессы в проектах:\n  " + string.Join("\n  ", busy) + "\n\nЗакрыть Vibe Terminal?",
                    "Vibe Terminal", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                e.Cancel = true;
                return;
            }
            _closingConfirmed = true;
        }
        Save();
        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _tick.Stop();
        _hotkeys.Dispose();
        foreach (var s in _sessionsById.Values.ToList()) s.Close();
        base.OnClosed(e);
    }
}
