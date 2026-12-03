using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using WinRtClipboard = Windows.ApplicationModel.DataTransfer.Clipboard;

namespace EnvKeeper.Wpf.Services;

/// <summary>
/// Copies secrets so Windows keeps them out of the clipboard history and the cloud clipboard, and takes
/// them off the clipboard again after a while.
/// </summary>
public sealed class ClipboardGuard
{
    public static readonly TimeSpan ClearAfter = TimeSpan.FromSeconds(30);

    private readonly DispatcherTimer _timer = new() { Interval = ClearAfter };
    private string? _copied;

    public ClipboardGuard()
    {
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (ClearIfStillOurs())
                AutoCleared?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Raised when the timer took a copied value off the clipboard.</summary>
    public event EventHandler? AutoCleared;

    public void CopySecret(string value)
    {
        var data = new DataObject();
        data.SetText(value, TextDataFormat.UnicodeText);

        // Windows leaves clipboard data that carries these formats out of the clipboard history (Win+V)
        // and doesn't sync it to other devices; password managers use the same ones.
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(new byte[4]));
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));

        Clipboard.SetDataObject(data, copy: true);
        _copied = value;
        _timer.Stop();
        _timer.Start();
    }

    /// <summary>Clears the clipboard if it still holds the value copied last; true when it did.</summary>
    public bool ClearIfStillOurs()
    {
        _timer.Stop();
        var copied = _copied;
        _copied = null;
        if (copied is null)
            return false;

        try
        {
            if (!Clipboard.ContainsText() || Clipboard.GetText() != copied)
                return false;
            Clipboard.Clear();
            return true;
        }
        catch (COMException)
        {
            // Another program holds the clipboard open; nothing more to do.
            return false;
        }
    }

    /// <summary>
    /// Empties the clipboard and asks Windows to clear the clipboard history (pinned items stay; Windows
    /// keeps those). Returns false when Windows didn't clear the history.
    /// </summary>
    public bool ClearAll()
    {
        _timer.Stop();
        _copied = null;
        Clipboard.Clear();

        try
        {
            return WinRtClipboard.ClearHistory();
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException)
        {
            return false;
        }
    }
}
