using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Interop;
using BossMonitor.Core;
using Xunit;

namespace BossMonitor.Tests;

public class QuickRollbackTests
{
    [Fact]
    public void ShortcutDefaultsToDisabledAndRoundTripsWithoutChangingOtherSettings()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("{\"GamePath\":\"example\",\"AlwaysOnTop\":false}", Product.Json)!;
        Assert.Equal(0, old.QuickRollbackKey);
        old.QuickRollbackKey = 0x87;
        var restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(old, Product.Json), Product.Json)!;
        Assert.Equal(0x87, restored.QuickRollbackKey);
        Assert.Equal("example", restored.GamePath);
        Assert.False(restored.AlwaysOnTop);
        Assert.NotEmpty(restored.Maps);
    }

    [Fact]
    public void TerminatesOnlyNamedProcessesAndContinuesAfterAccessFailure()
    {
        var queried = new List<string>();
        var calls = new List<string>();
        var failures = QuickRollback.Terminate(name =>
        {
            queried.Add(name);
            return name == "EscapeFromTarkov"
                ? [() => throw new UnauthorizedAccessException(), () => calls.Add("game")]
                : [() => calls.Add("be"), () => throw new InvalidOperationException()];
        });
        Assert.Equal(new[] { "EscapeFromTarkov", "EscapeFromTarkov_BE" }, queried);
        Assert.Equal(new[] { "game", "be" }, calls);
        Assert.Equal(new[] { "EscapeFromTarkov" }, failures);
    }

    [Fact]
    public void HotkeyRegistersGloballyCanBeSuspendedAndRejectsReservedKeys()
    {
        OnStaThread(() =>
        {
            Assert.False(QuickRollbackHotkey.IsSupported(0x7B)); // F12 is reserved by Windows.
            Assert.False(QuickRollbackHotkey.IsSupported(0x11)); // Ctrl alone is not a hotkey.
            using var firstSource = new HwndSource(new HwndSourceParameters("rollback-test-1"));
            using var secondSource = new HwndSource(new HwndSourceParameters("rollback-test-2"));
            int calls = 0;
            using var first = new QuickRollbackHotkey(firstSource, () => calls++);
            using var second = new QuickRollbackHotkey(secondSource, () => { });
            int key = Enumerable.Range(0x7C, 12).FirstOrDefault(first.Register);
            Assert.NotEqual(0, key);
            Assert.False(second.Register(key));
            SendMessage(firstSource.Handle, 0x0312, new IntPtr(0x4B51), IntPtr.Zero);
            Assert.Equal(1, calls);
            first.Suspend();
            SendMessage(firstSource.Handle, 0x0312, new IntPtr(0x4B51), IntPtr.Zero);
            Assert.Equal(1, calls);
            Assert.True(second.Register(key));
            second.Suspend();
            Assert.True(first.Register(key));
            Assert.True(first.Register(0));
        });
    }

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

    private static void OnStaThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();thread.Join();
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}