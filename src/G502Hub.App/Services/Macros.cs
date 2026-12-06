using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using G502Hub.Core.Keys;
using G502Hub.Core.Onboard;

namespace G502Hub.App.Services;

/// <summary>Where a macro runs.</summary>
public enum MacroRun { Onboard, App }

/// <summary>How an app macro repeats.</summary>
public enum MacroRepeat
{
    Once,
    /// <summary>Over and over while the button is held.</summary>
    WhileHeld,
    /// <summary>First press starts repeating, the next press stops.</summary>
    Toggle,
    /// <summary>First press holds the keys/buttons down, the next press lets go.</summary>
    Hold,
}

/// <summary>One step as the user sees it: a key press with its hold time, text, a wait, ….</summary>
public sealed class MacroItem
{
    /// <summary>"key", "text", "delay", "click", "wheel" or "media".</summary>
    public string Kind { get; set; } = "delay";
    public byte Modifiers { get; set; }
    public byte Usage { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Delay length, or how long a key/click/media key is held.</summary>
    public int Ms { get; set; } = 50;
    /// <summary>Mouse button 0-4 (left, right, middle, back, forward) or wheel steps (+up/-down).</summary>
    public int Value { get; set; }
    public ushort Consumer { get; set; }

    [JsonIgnore]
    public string Describe => Kind switch
    {
        "key" => L("{0}  ({1} ms gehalten)", HidKeys.ComboName(Modifiers, Usage), Ms),
        "text" => L("Text „{0}“", Text),
        "delay" => L("Warten {0} ms", Ms),
        "click" => L("{0}  ({1} ms gehalten)", MouseButtonBinding.ButtonName(Math.Clamp(Value, 0, 4)), Ms),
        "wheel" => Value > 0 ? L("Scrollen hoch × {0}", Value) : L("Scrollen runter × {0}", -Value),
        "media" => $"{HidKeys.ConsumerName(Consumer)}",
        _ => Kind,
    };

    public static MacroItem Key(byte mods, byte usage, int holdMs = 50) => new() { Kind = "key", Modifiers = mods, Usage = usage, Ms = holdMs };
    public static MacroItem Delay(int ms) => new() { Kind = "delay", Ms = ms };
}

public sealed class MacroDef
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = L("Neues Makro");
    public MacroRun Run { get; set; } = MacroRun.Onboard;
    public MacroRepeat Repeat { get; set; } = MacroRepeat.Once;
    public List<MacroItem> Items { get; set; } = [];

    /// <summary>
    /// The onboard instructions. Text is typed with the keys of the current keyboard layout;
    /// characters the layout cannot type make the macro app-only (an exception says which).
    /// </summary>
    public List<MacroStep> ToOnboardSteps()
    {
        var steps = new List<MacroStep>();
        void Press(MacroOp down, MacroOp up, int a, int b, int hold)
        {
            steps.Add(new(down, a, b));
            if (hold > 0) AddDelay(hold);
            steps.Add(new(up, a, b));
        }
        void AddDelay(int ms)
        {
            for (; ms > 0; ms -= 60_000) steps.Add(new(MacroOp.Delay, Math.Min(ms, 60_000)));
        }
        foreach (var it in Items)
        {
            switch (it.Kind)
            {
                case "key": Press(MacroOp.KeyDown, MacroOp.KeyUp, it.Modifiers, it.Usage, it.Ms); break;
                case "click": Press(MacroOp.ButtonDown, MacroOp.ButtonUp, 1 << it.Value, 0, it.Ms); break;
                case "media": Press(MacroOp.ConsumerDown, MacroOp.ConsumerUp, it.Consumer, 0, it.Ms); break;
                case "wheel": steps.Add(new(MacroOp.Wheel, Math.Clamp(it.Value, -127, 127))); break;
                case "delay": AddDelay(it.Ms); break;
                case "text":
                    foreach (var c in it.Text)
                    {
                        var key = HidKeys.KeyForChar(c)
                            ?? throw new InvalidOperationException(L("„{0}“ lässt sich mit dem Tastaturlayout nicht als Taste tippen. Das Makro „Von der App“ ausführen lassen.", c));
                        Press(MacroOp.KeyDown, MacroOp.KeyUp, key.Modifiers, key.Usage, 15);
                        AddDelay(15);
                    }
                    break;
            }
        }
        return steps;
    }
}

/// <summary>The user's macros and which buttons run an app macro, in %APPDATA%\G502Hub\macros.json.</summary>
public sealed class MacroLibrary
{
    public List<MacroDef> Macros { get; set; } = [];

    /// <summary>"sector:layer:slot" (layer p or g) → macro id, for buttons the app handles.</summary>
    public Dictionary<string, string> AppButtons { get; set; } = [];

    /// <summary>First sector of an onboard macro → macro id, to show its name.</summary>
    public Dictionary<string, string> OnboardPages { get; set; } = [];

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "G502Hub", "macros.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static MacroLibrary Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<MacroLibrary>(File.ReadAllText(FilePath), Json) ?? new MacroLibrary();
        }
        catch (Exception) { /* a broken file starts empty */ }
        return new MacroLibrary();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }

    public MacroDef? Find(string? id) => Macros.FirstOrDefault(m => m.Id == id);

    public static string ButtonKey(ushort sector, bool gshift, int slot) => $"{sector}:{(gshift ? "g" : "p")}:{slot}";
}
