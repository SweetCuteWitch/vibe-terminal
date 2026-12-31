using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace VibeTerminal.Shell;

/// <summary>Small always-on-top popups stacked in the bottom-right corner; they never take focus.</summary>
public sealed class NotificationManager
{
    private const int MaxVisible = 4;
    private const double PopupWidth = 320, PopupHeight = 72, Gap = 12;
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(6);
    private readonly List<Window> _open = new();

    public void Show(string title, string text, Brush accent, Action onClick)
    {
        while (_open.Count >= MaxVisible) _open[0].Close();

        var content = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x2D, 0x2D, 0x2D)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x45, 0x45, 0x45)), BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = new DockPanel
            {
                Children =
                {
                    Docked(new Border { Width = 6, Background = accent == Brushes.Transparent ? new SolidColorBrush(Color.FromRgb(0x98, 0xC3, 0x79)) : accent }, Dock.Left),
                    new StackPanel
                    {
                        Margin = new Thickness(12, 10, 12, 10), VerticalAlignment = VerticalAlignment.Center,
                        Children =
                        {
                            new TextBlock { Text = title, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis },
                            new TextBlock { Text = text, Foreground = new SolidColorBrush(Color.FromRgb(0x9D, 0xA5, 0xB4)), Margin = new Thickness(0, 3, 0, 0) },
                        },
                    },
                },
            },
        };

        var w = new Window
        {
            Width = PopupWidth, Height = PopupHeight, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = false, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
            Content = content, FontFamily = new FontFamily("Segoe UI"),
        };
        w.SourceInitialized += (_, _) => MakeNoActivate(w);
        content.MouseLeftButtonUp += (_, _) => { onClick(); w.Close(); };
        w.Closed += (_, _) => { _open.Remove(w); Relayout(); };

        var timer = new DispatcherTimer { Interval = Lifetime };
        timer.Tick += (_, _) =>
        {
            if (w.IsMouseOver) return; // keep it while the mouse is on it
            timer.Stop();
            w.Close();
        };
        _open.Add(w);
        Relayout();
        w.Show();
        timer.Start();
    }

    private static UIElement Docked(UIElement e, Dock dock) { DockPanel.SetDock(e, dock); return e; }

    private void Relayout()
    {
        var area = SystemParameters.WorkArea;
        for (int i = 0; i < _open.Count; i++)
        {
            int fromBottom = _open.Count - 1 - i;
            _open[i].Left = area.Right - PopupWidth - Gap;
            _open[i].Top = area.Bottom - (PopupHeight + Gap) * (fromBottom + 1);
        }
    }

    private static void MakeNoActivate(Window w)
    {
        const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80;
        var h = new WindowInteropHelper(w).Handle;
        SetWindowLongPtr(h, GWL_EXSTYLE, (IntPtr)((long)GetWindowLongPtr(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int i);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
}
