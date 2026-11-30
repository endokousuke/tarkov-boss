using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace BossMonitor;

internal sealed class QuickRollbackHotkey : IDisposable
{
    private const int HotkeyId = 0x4B51;
    private const int WmHotkey = 0x0312;
    private const uint NoRepeat = 0x4000;
    private readonly HwndSource source;
    private readonly Action triggered;
    private bool registered;
    internal int Key { get; private set; }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterHotKey(IntPtr window, int id);

    internal QuickRollbackHotkey(HwndSource source, Action triggered)
    {
        this.source = source;
        this.triggered = triggered;
        source.AddHook(HandleMessage);
    }

    internal static bool IsSupported(int key) => key is >= 1 and <= 254
        && key is not (0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0x7B or >= 0xA0 and <= 0xA5)
        && KeyInterop.KeyFromVirtualKey(key) != System.Windows.Input.Key.None;

    internal bool Register(int key)
    {
        Suspend();
        Key = key;
        if (key == 0) return true;
        registered = IsSupported(key) && RegisterHotKey(source.Handle, HotkeyId, NoRepeat, (uint)key);
        return registered;
    }

    internal void Suspend()
    {
        if (!registered) return;
        UnregisterHotKey(source.Handle, HotkeyId);
        registered = false;
    }

    private IntPtr HandleMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam.ToInt32() == HotkeyId && registered)
        {
            handled = true;
            triggered();
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Suspend();
        source.RemoveHook(HandleMessage);
    }
}

internal static class QuickRollback
{
    internal static readonly string[] ProcessNames = ["EscapeFromTarkov", "EscapeFromTarkov_BE"];

    // Continue after a failure so a protected process cannot prevent the other one
    // from being terminated. No other processes or process trees are touched.
    internal static List<string> Terminate(Func<string, IEnumerable<Action>> getTerminators)
    {
        var failures = new List<string>();
        foreach (string name in ProcessNames)
        {
            try
            {
                foreach (var terminate in getTerminators(name))
                {
                    try { terminate(); }
                    catch (InvalidOperationException) { /* Process already exited. */ }
                    catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or UnauthorizedAccessException or NotSupportedException)
                    { failures.Add(name); }
                }
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or UnauthorizedAccessException or NotSupportedException)
            { failures.Add(name); }
        }
        return failures;
    }

    internal static List<string> TerminateGame() => Terminate(name =>
        Process.GetProcessesByName(name).Select<Process, Action>(process => () =>
        {
            using (process) process.Kill();
        }).ToArray());
}