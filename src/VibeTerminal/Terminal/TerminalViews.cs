using System.Windows;
using Microsoft.Terminal.Wpf;

namespace VibeTerminal.Terminal;

public static class TerminalViews
{
    /// <summary>The HwndHost inside a TerminalControl that owns the native terminal (HWND, renderer thread, buffer).</summary>
    public static TerminalContainer? ContainerOf(DependencyObject root)
    {
        if (root is TerminalContainer c) return c;
        foreach (var child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject d && ContainerOf(d) is { } found) return found;
        return null;
    }
}
