using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows.Media;
using VibeTerminal.Core.Claude;
using VibeTerminal.Core.Projects;
using VibeTerminal.Terminal;

namespace VibeTerminal.Shell;

/// <summary>A project tab: its entry and its terminals.</summary>
public sealed class ProjectTab : Observable
{
    private ProjectEntry _entry;
    private TerminalSession? _activeTerminal;
    private bool _isActive;
    private bool _isMissing;

    public ProjectTab(ProjectEntry entry)
    {
        _entry = entry;
        Terminals.CollectionChanged += OnTerminalsChanged;
    }

    public ProjectEntry Entry
    {
        get => _entry;
        set { if (Set(ref _entry, value)) { Raise(nameof(Name)); Raise(nameof(ColorBrush)); Raise(nameof(DimColorBrush)); Raise(nameof(HasColor)); } }
    }

    public string Name => _entry.Name;
    public bool HasColor => _entry.Color != null;
    public Brush ColorBrush => TabColors.ToBrush(_entry.Color);
    public Brush DimColorBrush => TabColors.ToBrush(_entry.Color, opacity: 0.35);

    public ObservableCollection<TerminalSession> Terminals { get; } = new();

    public TerminalSession? ActiveTerminal
    {
        get => _activeTerminal;
        set
        {
            if (_activeTerminal != null) _activeTerminal.IsActive = false;
            Set(ref _activeTerminal, value);
            if (value != null) value.IsActive = true;
        }
    }

    public bool IsActive { get => _isActive; set => Set(ref _isActive, value); }
    public bool IsMissing { get => _isMissing; set => Set(ref _isMissing, value); }
    public bool HasManyTerminals => Terminals.Count > 1;
    public ClaudeStatus Status => ClaudeStatusTracker.Combine(Terminals.Select(t => t.Status));

    private void OnTerminalsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems != null) foreach (TerminalSession t in e.NewItems) t.PropertyChanged += OnTerminalPropertyChanged;
        if (e.OldItems != null) foreach (TerminalSession t in e.OldItems) t.PropertyChanged -= OnTerminalPropertyChanged;
        for (int i = 0; i < Terminals.Count; i++) Terminals[i].Number = i + 1;
        Raise(nameof(HasManyTerminals));
        Raise(nameof(Status));
    }

    private void OnTerminalPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TerminalSession.Status)) Raise(nameof(Status));
    }
}
