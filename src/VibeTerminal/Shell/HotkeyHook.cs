using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace VibeTerminal.Shell;

/// <summary>
/// Sees key presses before they reach any window of this thread, including the native terminal HWND
/// (which WPF's PreviewKeyDown never sees).
/// </summary>
public sealed class HotkeyHook : IDisposable
{
    private const int WM_KEYDOWN = 0x0100, WM_SYSKEYDOWN = 0x0104;
    private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12;

    [DllImport("user32.dll")] private static extern short GetKeyState(int vk);

    public delegate bool Handler(int virtualKey, bool ctrl, bool shift, bool alt);

    private readonly Handler _handler;

    public HotkeyHook(Handler handler)
    {
        _handler = handler;
        ComponentDispatcher.ThreadPreprocessMessage += OnMessage;
    }

    private static bool Down(int vk) => (GetKeyState(vk) & 0x8000) != 0;

    private void OnMessage(ref MSG msg, ref bool handled)
    {
        if (handled || (msg.message != WM_KEYDOWN && msg.message != WM_SYSKEYDOWN)) return;
        int vk = (int)msg.wParam;
        if (vk is VK_SHIFT or VK_CONTROL or VK_MENU) return;
        if (_handler(vk, Down(VK_CONTROL), Down(VK_SHIFT), Down(VK_MENU))) handled = true;
    }

    public void Dispose() => ComponentDispatcher.ThreadPreprocessMessage -= OnMessage;
}
