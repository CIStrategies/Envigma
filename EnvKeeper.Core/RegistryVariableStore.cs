using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace EnvKeeper.Core;

/// <summary>
/// The current user's environment variables, read from and written to <c>HKCU\Environment</c>,
/// where Windows keeps them. Reads go to the registry each time, never to this process's own
/// (start-up) environment.
/// </summary>
public sealed class RegistryVariableStore : IVariableStore
{
    public const string UserEnvironmentKey = "Environment";

    private readonly string _keyPath;
    private readonly bool _announceChanges;

    public RegistryVariableStore()
        : this(UserEnvironmentKey, announceChanges: true)
    {
    }

    /// <summary>For tests: another key under HKCU, and no broadcast to the other windows.</summary>
    internal RegistryVariableStore(string keyPath, bool announceChanges)
    {
        _keyPath = keyPath;
        _announceChanges = announceChanges;
    }

    public IReadOnlyList<string> GetNames()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);
        if (key is null)
            return [];

        return key.GetValueNames()
            .Where(name => name.Length > 0)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public string? GetValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(_keyPath);

        // DoNotExpandEnvironmentNames: show a %VAR%-style value as stored, not expanded.
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) switch
        {
            null => null,
            string text => text,
            var other => Convert.ToString(other, System.Globalization.CultureInfo.InvariantCulture),
        };
    }

    public void SetValue(string name, string value)
    {
        if (VariableName.Problem(name) is { } nameProblem)
            throw new ArgumentException(nameProblem, nameof(name));
        if (VariableValue.Problem(value) is { } valueProblem)
            throw new ArgumentException(valueProblem, nameof(value));

        using (var key = Registry.CurrentUser.CreateSubKey(_keyPath, writable: true))
        {
            // Keep an existing expandable (%VAR%-style) value expandable; store everything else as plain text,
            // so a '%' in a secret is never expanded.
            var kind = key.GetValue(name) is not null && key.GetValueKind(name) == RegistryValueKind.ExpandString
                ? RegistryValueKind.ExpandString
                : RegistryValueKind.String;
            key.SetValue(name, value, kind);
        }

        AnnounceChange();
    }

    public bool Delete(string name)
    {
        using (var key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true))
        {
            if (key?.GetValue(name) is null)
                return false;
            key.DeleteValue(name, throwOnMissingValue: false);
        }

        AnnounceChange();
        return true;
    }

    /// <summary>
    /// Tells Explorer and the other top-level windows that the environment changed, so programs started
    /// from now on get the new value. Programs already running keep the environment they started with.
    /// <para>
    /// The broadcast waits up to a second for each window that is slow to answer, which adds up to many
    /// seconds on some machines. So it runs on its own thread, and changes made meanwhile share the next
    /// broadcast. The thread is a foreground thread: closing EnvKeeper lets it finish first.
    /// </para>
    /// </summary>
    private void AnnounceChange()
    {
        if (!_announceChanges)
            return;

        lock (AnnounceGate)
        {
            _announcePending = true;
            if (_announcer is not null)
                return;

            _announcer = new Thread(AnnounceLoop) { IsBackground = false, Name = "EnvKeeper environment broadcast" };
            _announcer.Start();
        }
    }

    private static readonly object AnnounceGate = new();
    private static Thread? _announcer;
    private static bool _announcePending;

    private static void AnnounceLoop()
    {
        while (true)
        {
            lock (AnnounceGate)
            {
                if (!_announcePending)
                {
                    _announcer = null;
                    return;
                }

                _announcePending = false;
            }

            NativeMethods.SendMessageTimeout(
                NativeMethods.HWND_BROADCAST, NativeMethods.WM_SETTINGCHANGE, UIntPtr.Zero, "Environment",
                NativeMethods.SMTO_ABORTIFHUNG, 1000, out _);
        }
    }

    private static class NativeMethods
    {
        public static readonly IntPtr HWND_BROADCAST = new(0xFFFF);
        public const uint WM_SETTINGCHANGE = 0x001A;
        public const uint SMTO_ABORTIFHUNG = 0x0002;

        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SendMessageTimeout(
            IntPtr hWnd, uint msg, UIntPtr wParam, string lParam, uint flags, uint timeout, out UIntPtr result);
    }
}
