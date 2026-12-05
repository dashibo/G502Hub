using System.Runtime.InteropServices;
using G502Hub.Core.Keys;

namespace G502Hub.App.Services;

/// <summary>
/// Runs app macros with Windows' SendInput. Keys go out as scan codes (the same physical keys the
/// mouse would press, so every layout types correctly), text as Unicode. Whatever a macro holds
/// down is let go when it stops, even when it is cancelled half-way.
/// </summary>
public sealed class MacroRunner
{
    private readonly Dictionary<int, CancellationTokenSource> _running = [];
    private readonly HashSet<(bool Mouse, int Code)> _held = [];
    private readonly object _lock = new();

    /// <summary>A button assigned to an app macro went down.</summary>
    public void Press(int slot, MacroDef macro)
    {
        lock (_lock)
        {
            if (_running.TryGetValue(slot, out var active))
            {
                // Toggle and Hold: the second press stops the macro
                if (macro.Repeat is MacroRepeat.Toggle or MacroRepeat.Hold) { active.Cancel(); _running.Remove(slot); }
                return;
            }
            var cts = new CancellationTokenSource();
            _running[slot] = cts;
            _ = Task.Run(() => RunAsync(slot, macro, cts.Token));
        }
    }

    /// <summary>The button came up: stops a macro that repeats while held.</summary>
    public void Release(int slot, MacroDef macro)
    {
        if (macro.Repeat != MacroRepeat.WhileHeld) return;
        lock (_lock)
        {
            if (_running.Remove(slot, out var cts)) cts.Cancel();
        }
    }

    public void StopAll()
    {
        lock (_lock)
        {
            foreach (var c in _running.Values) c.Cancel();
            _running.Clear();
        }
    }

    private async Task RunAsync(int slot, MacroDef macro, CancellationToken token)
    {
        try
        {
            if (macro.Repeat == MacroRepeat.Hold)
            {
                foreach (var it in macro.Items) Down(it);
                await Task.Delay(Timeout.Infinite, token);
                return;
            }
            do
            {
                foreach (var it in macro.Items)
                {
                    token.ThrowIfCancellationRequested();
                    await StepAsync(it, token);
                }
                if (macro.Items.All(i => i.Kind != "delay")) await Task.Delay(30, token); // repeats need a breath
            }
            while (macro.Repeat != MacroRepeat.Once && !token.IsCancellationRequested);
        }
        catch (OperationCanceledException) { }
        finally
        {
            ReleaseAll();
            lock (_lock)
            {
                if (_running.TryGetValue(slot, out var c) && c.Token == token) _running.Remove(slot);
            }
        }
    }

    private async Task StepAsync(MacroItem it, CancellationToken token)
    {
        switch (it.Kind)
        {
            case "delay":
                await Task.Delay(it.Ms, token);
                break;
            case "text":
                foreach (var c in it.Text)
                {
                    SendUnicode(c);
                    await Task.Delay(10, token);
                }
                break;
            case "wheel":
                SendMouse(0x0800, it.Value * 120);
                break;
            default:
                Down(it);
                await Task.Delay(Math.Max(it.Ms, 10), token);
                Up(it);
                break;
        }
    }

    // ------------------------------------------------------------ input

    private static readonly byte[] ModifierUsages = [0xE0, 0xE1, 0xE2, 0xE3, 0xE4, 0xE5, 0xE6, 0xE7];
    private static readonly int[] ModifierScans = [0x1D, 0x2A, 0x38, 0xE05B, 0xE01D, 0x36, 0xE038, 0xE05C];

    private void Down(MacroItem it)
    {
        switch (it.Kind)
        {
            case "key":
                for (int i = 0; i < 8; i++) if ((it.Modifiers & (1 << i)) != 0) Key(ModifierScans[i], down: true);
                if (it.Usage != 0) Key(HidKeys.ScanCodeFromUsage(it.Usage), down: true);
                break;
            case "click":
                Mouse(it.Value, down: true);
                break;
            case "media":
                if (MediaVk(it.Consumer) is ushort vk) SendVk(vk, down: true);
                break;
        }
    }

    private void Up(MacroItem it)
    {
        switch (it.Kind)
        {
            case "key":
                if (it.Usage != 0) Key(HidKeys.ScanCodeFromUsage(it.Usage), down: false);
                for (int i = 7; i >= 0; i--) if ((it.Modifiers & (1 << i)) != 0) Key(ModifierScans[i], down: false);
                break;
            case "click":
                Mouse(it.Value, down: false);
                break;
            case "media":
                if (MediaVk(it.Consumer) is ushort vk) SendVk(vk, down: false);
                break;
        }
    }

    private void ReleaseAll()
    {
        List<(bool Mouse, int Code)> held;
        lock (_lock) { held = _held.ToList(); _held.Clear(); }
        foreach (var (mouse, code) in held)
            if (mouse) SendMouseButton(code, down: false); else SendScan(code, down: false);
    }

    private void Key(int scan, bool down)
    {
        if (scan == 0) return;
        lock (_lock) { if (down) _held.Add((false, scan)); else _held.Remove((false, scan)); }
        SendScan(scan, down);
    }

    private void Mouse(int button, bool down)
    {
        lock (_lock) { if (down) _held.Add((true, button)); else _held.Remove((true, button)); }
        SendMouseButton(button, down);
    }

    private static ushort? MediaVk(ushort usage) => usage switch
    {
        0x00E9 => 0xAF, 0x00EA => 0xAE, 0x00E2 => 0xAD, 0x00B5 => 0xB0, 0x00B6 => 0xB1, 0x00B7 => 0xB2,
        0x00CD => 0xB3, 0x018A => 0xB4, 0x0224 => 0xA6, 0x0225 => 0xA7, 0x0227 => 0xA8, 0x0221 => 0xAA,
        0x0223 => 0xAC, 0x0192 => 0xB7, 0x0194 => 0xB6, _ => null,
    };

    private static void SendScan(int scan, bool down)
    {
        uint flags = 0x0008; // KEYEVENTF_SCANCODE
        if ((scan & 0xFF00) == 0xE000) flags |= 0x0001; // KEYEVENTF_EXTENDEDKEY
        if (!down) flags |= 0x0002;                     // KEYEVENTF_KEYUP
        SendKeyboard(0, (ushort)(scan & 0xFF), flags);
    }

    private static void SendVk(ushort vk, bool down) => SendKeyboard(vk, 0, down ? 0u : 0x0002u);

    private static void SendUnicode(char c)
    {
        SendKeyboard(0, c, 0x0004);           // KEYEVENTF_UNICODE
        SendKeyboard(0, c, 0x0004 | 0x0002);
    }

    private static void SendMouseButton(int button, bool down)
    {
        (uint flag, uint data) = button switch
        {
            0 => (down ? 0x0002u : 0x0004u, 0u),     // left
            1 => (down ? 0x0008u : 0x0010u, 0u),     // right
            2 => (down ? 0x0020u : 0x0040u, 0u),     // middle
            3 => (down ? 0x0080u : 0x0100u, 1u),     // X1 = back
            _ => (down ? 0x0080u : 0x0100u, 2u),     // X2 = forward
        };
        SendMouse(flag, (int)data);
    }

    private static void SendMouse(uint flags, int data)
    {
        var input = new INPUT { type = 0 };
        input.u.mi = new MOUSEINPUT { dwFlags = flags, mouseData = unchecked((uint)data) };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    private static void SendKeyboard(ushort vk, ushort scan, uint flags)
    {
        var input = new INPUT { type = 1 };
        input.u.ki = new KEYBDINPUT { wVk = vk, wScan = scan, dwFlags = flags };
        SendInput(1, [input], Marshal.SizeOf<INPUT>());
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT { public uint type; public InputUnion u; }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);
}
