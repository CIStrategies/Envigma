using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace EnvKeeper.Wpf.Services;

/// <summary>
/// Keeps a window out of screenshots, recordings and screen sharing (Teams, Zoom) while it shows a secret;
/// there it appears black. Needs Windows 10 2004 or later; on older versions nothing happens.
/// </summary>
internal static class CaptureGuard
{
    private const uint WDA_NONE = 0x00;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x11;

    public static void Exclude(Window window, bool exclude)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle != IntPtr.Zero)
            SetWindowDisplayAffinity(handle, exclude ? WDA_EXCLUDEFROMCAPTURE : WDA_NONE);
    }

    /// <summary>Excludes the window from capture for as long as it is open.</summary>
    public static void ExcludeWhileOpen(Window window)
        => window.SourceInitialized += (_, _) => Exclude(window, true);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
}
