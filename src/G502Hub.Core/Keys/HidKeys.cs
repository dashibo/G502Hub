using System.Runtime.InteropServices;
using System.Text;

namespace G502Hub.Core.Keys;

/// <summary>
/// HID keyboard usages (page 0x07), consumer usages (page 0x0C) and modifiers.
/// HID usages name physical key positions; labels come from the active Windows
/// keyboard layout through the scan code, so QWERTZ, AZERTY etc. read correctly.
/// </summary>
public static partial class HidKeys
{
    public const byte LCtrl = 0x01, LShift = 0x02, LAlt = 0x04, LWin = 0x08,
                      RCtrl = 0x10, RShift = 0x20, RAlt = 0x40, RWin = 0x80;

    /// <summary>Media keys with German names (translation keys): show them with <see cref="ConsumerName"/>.</summary>
    public static readonly IReadOnlyDictionary<ushort, string> Consumer = new Dictionary<ushort, string>
    {
        [0x00CD] = "Play/Pause", [0x00B5] = "Nächster Titel", [0x00B6] = "Vorheriger Titel",
        [0x00B7] = "Stopp", [0x00E2] = "Stumm", [0x00E9] = "Lauter", [0x00EA] = "Leiser",
        [0x006F] = "Helligkeit +", [0x0070] = "Helligkeit −", [0x0192] = "Rechner",
        [0x0194] = "Explorer", [0x018A] = "E-Mail", [0x0223] = "Browser Start",
        [0x0224] = "Browser Zurück", [0x0225] = "Browser Vor", [0x0227] = "Browser Neu laden",
        [0x0221] = "Suche",
    };

    // Scan code (set 1, 0xE0 prefix = extended) <-> HID usage
    private static readonly Dictionary<int, byte> ScanToHid = BuildScanTable();
    private static readonly Dictionary<byte, int> HidToScan = ScanToHid
        .GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.First().Key);

    private static Dictionary<int, byte> BuildScanTable()
    {
        var t = new Dictionary<int, byte>
        {
            [0x01] = 0x29, [0x0B] = 0x27, [0x0C] = 0x2D, [0x0D] = 0x2E, [0x0E] = 0x2A, [0x0F] = 0x2B,
            [0x1A] = 0x2F, [0x1B] = 0x30, [0x1C] = 0x28, [0x27] = 0x33, [0x28] = 0x34, [0x29] = 0x35,
            [0x2B] = 0x31, [0x33] = 0x36, [0x34] = 0x37, [0x35] = 0x38, [0x37] = 0x55, [0x39] = 0x2C,
            [0x3A] = 0x39, [0x45] = 0x53, [0x46] = 0x47, [0x47] = 0x5F, [0x48] = 0x60, [0x49] = 0x61,
            [0x4A] = 0x56, [0x4B] = 0x5C, [0x4C] = 0x5D, [0x4D] = 0x5E, [0x4E] = 0x57, [0x4F] = 0x59,
            [0x50] = 0x5A, [0x51] = 0x5B, [0x52] = 0x62, [0x53] = 0x63, [0x56] = 0x64, [0x57] = 0x44,
            [0x58] = 0x45, [0x76] = 0x73,
            [0xE01C] = 0x58, [0xE035] = 0x54, [0xE037] = 0x46, [0xE047] = 0x4A, [0xE048] = 0x52,
            [0xE049] = 0x4B, [0xE04B] = 0x50, [0xE04D] = 0x4F, [0xE04F] = 0x4D, [0xE050] = 0x51,
            [0xE051] = 0x4E, [0xE052] = 0x49, [0xE053] = 0x4C, [0xE05D] = 0x65, [0xE046] = 0x48,
        };
        for (int i = 0; i < 9; i++) t[0x02 + i] = (byte)(0x1E + i);            // 1-9
        byte[] row1 = [0x14, 0x1A, 0x08, 0x15, 0x17, 0x1C, 0x18, 0x0C, 0x12, 0x13]; // QWERTYUIOP
        for (int i = 0; i < row1.Length; i++) t[0x10 + i] = row1[i];
        byte[] row2 = [0x04, 0x16, 0x07, 0x09, 0x0A, 0x0B, 0x0D, 0x0E, 0x0F];       // ASDFGHJKL
        for (int i = 0; i < row2.Length; i++) t[0x1E + i] = row2[i];
        byte[] row3 = [0x1D, 0x1B, 0x06, 0x19, 0x05, 0x11, 0x10];                   // ZXCVBNM
        for (int i = 0; i < row3.Length; i++) t[0x2C + i] = row3[i];
        for (int i = 0; i < 10; i++) t[0x3B + i] = (byte)(0x3A + i);            // F1-F10
        for (int i = 0; i < 11; i++) t[0x64 + i] = (byte)(0x68 + i);            // F13-F23
        return t;
    }

    /// <summary>HID usage of a Windows virtual key (layout-aware via the scan code), or 0.</summary>
    public static byte UsageFromVirtualKey(int vk)
    {
        uint sc = MapVirtualKeyW((uint)vk, 4 /* MAPVK_VK_TO_VSC_EX */);
        if (sc == 0) return 0;
        int key = (sc & 0xFF00) == 0xE000 ? (int)(0xE000 | (sc & 0xFF)) : (int)(sc & 0xFF);
        return ScanToHid.GetValueOrDefault(key);
    }

    /// <summary>Scan code (0xE0xx for extended keys) of a HID usage, or 0.</summary>
    public static int ScanCodeFromUsage(byte usage) => HidToScan.GetValueOrDefault(usage);

    /// <summary>
    /// The key presses that type a character in the current keyboard layout, as (modifiers, usage),
    /// or null when the layout has no key for it (it can then only be typed by the app).
    /// </summary>
    public static (byte Modifiers, byte Usage)? KeyForChar(char c)
    {
        if (c == '\n') return (0, 0x28); // Enter
        if (c == '\t') return (0, 0x2B); // Tab
        short r = VkKeyScanW(c);
        if (r == -1) return null;
        int vk = r & 0xFF, shift = r >> 8 & 0xFF;
        byte usage = UsageFromVirtualKey(vk);
        if (usage == 0) return null;
        byte mods = 0;
        if ((shift & 1) != 0) mods |= LShift;
        if ((shift & 6) == 6) mods |= RAlt;             // Ctrl+Alt = AltGr on German and other layouts
        else
        {
            if ((shift & 2) != 0) mods |= LCtrl;
            if ((shift & 4) != 0) mods |= LAlt;
        }
        return (mods, usage);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern short VkKeyScanW(char ch);

    /// <summary>The modifier bit of a virtual key (LCtrl, RShift, ...), or 0 for other keys.</summary>
    public static byte ModifierFromVirtualKey(int vk) => vk switch
    {
        0xA2 or 0x11 => LCtrl, 0xA3 => RCtrl, 0xA0 or 0x10 => LShift, 0xA1 => RShift,
        0xA4 or 0x12 => LAlt, 0xA5 => RAlt, 0x5B => LWin, 0x5C => RWin, _ => 0,
    };

    /// <summary>Label of a HID usage in the current keyboard layout.</summary>
    public static string KeyName(byte usage)
    {
        if (usage == 0) return "";
        if (!HidToScan.TryGetValue(usage, out int sc)) return L("Taste 0x{0:X2}", usage);
        int lParam = (sc & 0xFF) << 16 | ((sc & 0xE000) == 0xE000 ? 1 << 24 : 0);
        var sb = new StringBuilder(64);
        int n = GetKeyNameTextW(lParam, sb, sb.Capacity);
        return n > 0 ? sb.ToString() : L("Taste 0x{0:X2}", usage);
    }

    public static string ComboName(byte modifiers, byte usage)
    {
        var parts = new List<string>();
        if ((modifiers & (LCtrl | RCtrl)) != 0) parts.Add(L("Strg"));
        if ((modifiers & (LShift | RShift)) != 0) parts.Add(L("Umschalt"));
        if ((modifiers & LAlt) != 0) parts.Add("Alt");
        if ((modifiers & RAlt) != 0) parts.Add("AltGr");
        if ((modifiers & (LWin | RWin)) != 0) parts.Add("Win");
        if (usage != 0) parts.Add(KeyName(usage));
        return parts.Count == 0 ? L("keine Taste") : string.Join(" + ", parts);
    }

    public static string ConsumerName(ushort usage) =>
        Consumer.TryGetValue(usage, out var n) ? L(n) : L("Medien 0x{0:X4}", usage);

    [LibraryImport("user32.dll")]
    private static partial uint MapVirtualKeyW(uint code, uint mapType);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetKeyNameTextW(int lParam, StringBuilder buffer, int size);
}
