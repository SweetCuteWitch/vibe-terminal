using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using VibeTerminal.Core.Claude;

namespace VibeTerminal.Shell;

/// <summary>Claude status glyph: spinning green arc (working), yellow diamond (attention), nothing (none).</summary>
public sealed class StatusIcon : Grid
{
    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(ClaudeStatus), typeof(StatusIcon),
        new PropertyMetadata(ClaudeStatus.None, (d, _) => ((StatusIcon)d).Update()));

    public static readonly DependencyProperty OnColorProperty = DependencyProperty.Register(
        nameof(OnColor), typeof(bool), typeof(StatusIcon),
        new PropertyMetadata(false, (d, _) => ((StatusIcon)d).Update()));

    private static readonly Brush Dark = Frozen("#1E1E1E");
    private static readonly Brush Green = Frozen("#98C379");
    private static readonly Brush Yellow = Frozen("#E5C07B");

    private readonly Path _spinner;
    private readonly TextBlock _diamond;
    private readonly RotateTransform _rotate = new();
    private readonly DoubleAnimation _spin;

    public StatusIcon()
    {
        Width = 12; Height = 12;
        VerticalAlignment = VerticalAlignment.Center;
        _spinner = new Path
        {
            Data = Geometry.Parse("M 6,1 A 5,5 0 1 1 1,6"),
            Stroke = Green, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
            RenderTransform = _rotate, RenderTransformOrigin = new Point(0.5, 0.5),
            Width = 12, Height = 12, Visibility = Visibility.Collapsed,
        };
        _diamond = new TextBlock
        {
            Text = "◆", Foreground = Yellow, FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
        };
        Children.Add(_spinner);
        Children.Add(_diamond);
        _spin = new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = RepeatBehavior.Forever };
        Timeline.SetDesiredFrameRate(_spin, 15); // keep idle CPU low
        Update();
    }

    /// <summary>Drawn on a bright colored tab: use a dark glyph for contrast.</summary>
    public bool OnColor
    {
        get => (bool)GetValue(OnColorProperty);
        set => SetValue(OnColorProperty, value);
    }

    public ClaudeStatus Status
    {
        get => (ClaudeStatus)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    private void Update()
    {
        bool working = Status == ClaudeStatus.Working;
        _spinner.Stroke = OnColor ? Dark : Green;
        _diamond.Foreground = OnColor ? Dark : Yellow;
        _spinner.Visibility = working ? Visibility.Visible : Visibility.Collapsed;
        _diamond.Visibility = Status == ClaudeStatus.Attention ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Status == ClaudeStatus.None ? Visibility.Collapsed : Visibility.Visible;
        _rotate.BeginAnimation(RotateTransform.AngleProperty, working ? _spin : null);
    }

    private static Brush Frozen(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}
