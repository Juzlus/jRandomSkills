using System.Globalization;
using System.Text.Json.Serialization;
using CounterStrikeSharp.API.Core;

namespace src.utils;

public sealed class HudLayoutSpec
{
    public const int GridCols = 32;
    public const int GridRows = 18;
    public const int PosCols = GridCols * 2;
    public const int PosRows = GridRows * 2;
    public const int LeftMax = 21;
    public const int CenterMax = 42;
    public const int CenterX = 32;
    public const int SizeLevels = 4;
    public const int BgLevels = 6;

    public required string[] Keys { get; init; }
    public required (int X, int Y)[] DefaultPos { get; init; }
    public int DefaultHidden { get; init; }
    public int DefaultSize { get; init; } = 2;

    public int Count => Keys.Length;

    public int IndexOf(string key) => Array.IndexOf(Keys, key);

    public static string Zone((int X, int Y) pos) =>
        (pos.Y < PosRows / 2 ? "t" : "b") + (pos.X <= LeftMax ? "l" : pos.X <= CenterMax ? "c" : "r");
}

public sealed class HudLayoutPrefs
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Flip { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Sz { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? Pos { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? Bg { get; set; }

    public bool Hidden(HudLayoutSpec spec, int element) => (((spec.DefaultHidden ^ Flip) >> element) & 1) != 0;

    public void SetHidden(HudLayoutSpec spec, int element, bool hidden)
    {
        if (Hidden(spec, element) != hidden)
            Flip ^= 1 << element;
    }

    public int SizeOf(HudLayoutSpec spec, int element) => (((Sz >> (element * 2)) & 3) + spec.DefaultSize) & 3;

    public void SetSize(HudLayoutSpec spec, int element, int level)
    {
        int stored = (Math.Clamp(level, 0, 3) - spec.DefaultSize) & 3;
        Sz = (Sz & ~(3 << (element * 2))) | (stored << (element * 2));
    }

    public (int X, int Y)? PosOf(int element)
    {
        int v = Pos != null && element < Pos.Length ? Pos[element] : 0;
        return v > 0 ? ((v - 1) >> 8, (v - 1) & 255) : null;
    }

    public (int X, int Y) PosOrDefault(HudLayoutSpec spec, int element) => PosOf(element) ?? spec.DefaultPos[element];

    public void SetPos(HudLayoutSpec spec, int element, (int X, int Y)? pos)
    {
        if (Pos == null || Pos.Length < spec.Count)
            Pos = Resize(Pos, spec.Count);
        Pos[element] = pos is { } p ? ((p.X << 8) | p.Y) + 1 : 0;
    }

    public int BgOf(int element) => Bg != null && element < Bg.Length ? Bg[element] : 0;

    public void SetBg(HudLayoutSpec spec, int element, int level)
    {
        if (Bg == null || Bg.Length < spec.Count)
            Bg = Resize(Bg, spec.Count);
        Bg[element] = level;
    }

    [JsonIgnore]
    public bool IsDefault => Flip == 0 && Sz == 0 && (Pos == null || Pos.All(v => v == 0)) && (Bg == null || Bg.All(v => v == 0));

    public HudLayoutPrefs Copy()
    {
        var copy = (HudLayoutPrefs)MemberwiseClone();
        copy.Pos = Pos?.ToArray();
        copy.Bg = Bg?.ToArray();
        return copy;
    }

    private static int[] Resize(int[]? old, int count)
    {
        var next = new int[count];
        if (old != null)
            Array.Copy(old, next, Math.Min(old.Length, count));
        return next;
    }
}

public interface IHudSurface
{
    void Text(CCSPlayerController player, string panel, string name, string value);
    void Class(CCSPlayerController player, string panel, string className, bool on);
    void Exclusive(CCSPlayerController player, string panel, string group, string active);
}

public sealed class HudEditorText
{
    public required string Hint { get; init; }
    public required string Elements { get; init; }
    public required string Size { get; init; }
    public required string Bg { get; init; }
    public required string Move { get; init; }
    public required string Default { get; init; }
    public required string Middle { get; init; }
    public required string AllName { get; init; }
    public required string AllButton { get; init; }
    public required string Reset { get; init; }
    public required string Side { get; init; }
    public required string None { get; init; }
    public required string[] Names { get; init; }
    public string[] SizeOptions { get; init; } = ["XS", "S", "M", "L"];
}

public enum HudEditResult
{
    None,
    Select,
    Changed,
    Side,
    Close
}

public static class HudEditor
{
    public const string WindowClose = "he-close";
    public const string WindowSide = "he-side";
    public const string WindowReset = "he-reset";
    public const string ElementPrefix = "he-e-";
    public const string GridPanel = "he-grid";
    private static readonly string[] BgLabels = ["", "20", "35", "50", "65", "80"];

    public static HudEditResult Click(string buttonId, HudLayoutSpec spec, HudLayoutPrefs prefs, ref int selected)
    {
        if (buttonId == WindowClose)
            return HudEditResult.Close;

        if (buttonId == WindowSide)
            return HudEditResult.Side;

        if (buttonId == WindowReset)
        {
            prefs.Flip = 0;
            prefs.Sz = 0;
            prefs.Pos = null;
            prefs.Bg = null;
            return HudEditResult.Changed;
        }

        if (buttonId.StartsWith("he-s-", StringComparison.Ordinal))
        {
            int index = spec.IndexOf(buttonId[5..]);
            if (index < 0)
                return HudEditResult.None;

            selected = index;
            return HudEditResult.Select;
        }

        if (buttonId.StartsWith("he-v-", StringComparison.Ordinal))
        {
            int index = spec.IndexOf(buttonId[5..]);
            if (index < 0)
                return HudEditResult.None;

            prefs.SetHidden(spec, index, !prefs.Hidden(spec, index));
            selected = index;
            return HudEditResult.Changed;
        }

        if (buttonId.StartsWith("tg-c-", StringComparison.Ordinal))
        {
            var parts = buttonId.Split('-');
            if (parts.Length != 4 || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int c)
                || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int r)
                || c >= HudLayoutSpec.GridCols || r >= HudLayoutSpec.GridRows)
                return HudEditResult.None;

            int x = c is HudLayoutSpec.GridCols / 2 - 1 or HudLayoutSpec.GridCols / 2 ? HudLayoutSpec.CenterX : 2 * c <= HudLayoutSpec.LeftMax ? 2 * c : 2 * c + 1;
            int y = 2 * r < HudLayoutSpec.GridRows ? 2 * r : 2 * r + 1;
            prefs.SetPos(spec, selected, (x, y));
            prefs.SetHidden(spec, selected, false);
            return HudEditResult.Changed;
        }

        if (buttonId.StartsWith("he-m-", StringComparison.Ordinal))
        {
            var (x, y) = prefs.PosOrDefault(spec, selected);
            switch (buttonId[5..])
            {
                case "l": x--; break;
                case "r": x++; break;
                case "u": y--; break;
                case "d": y++; break;
                case "mid": x = HudLayoutSpec.CenterX; break;
                case "def":
                    prefs.SetPos(spec, selected, null);
                    return HudEditResult.Changed;
                default:
                    return HudEditResult.None;
            }

            prefs.SetPos(spec, selected, (Math.Clamp(x, 0, HudLayoutSpec.PosCols - 1), Math.Clamp(y, 0, HudLayoutSpec.PosRows - 1)));
            return HudEditResult.Changed;
        }

        if (buttonId == "he-all")
        {
            int level = prefs.SizeOf(spec, selected);
            int bg = prefs.BgOf(selected);
            for (int e = 0; e < spec.Count; e++)
            {
                prefs.SetSize(spec, e, level);
                prefs.SetBg(spec, e, bg);
            }

            return HudEditResult.Changed;
        }

        if (buttonId.StartsWith("he-o-", StringComparison.Ordinal))
        {
            var parts = buttonId.Split('-');
            if (parts.Length != 4 || !int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int option))
                return HudEditResult.None;

            switch (parts[2])
            {
                case "zs" when option is >= 0 and < HudLayoutSpec.SizeLevels:
                    prefs.SetSize(spec, selected, option);
                    return HudEditResult.Changed;
                case "bg" when option is >= 0 and < HudLayoutSpec.BgLevels:
                    prefs.SetBg(spec, selected, option);
                    return HudEditResult.Changed;
            }
        }

        return HudEditResult.None;
    }

    public static void DrawWindow(IHudSurface surface, CCSPlayerController player, string window, HudLayoutSpec spec, HudLayoutPrefs prefs, int selected, HudEditorText text, bool left, string key)
    {
        selected = Math.Clamp(selected, 0, spec.Count - 1);
        surface.Text(player, window, "he_key", key);
        surface.Text(player, window, "he_hint", text.Hint);
        surface.Text(player, window, "he_reset", text.Reset);
        surface.Text(player, window, "he_side", text.Side);
        surface.Text(player, window, "he_s1", text.Elements);
        surface.Text(player, window, "he_s2", text.Names[selected]);
        surface.Text(player, window, "zs_n", text.Size);
        surface.Text(player, window, "bg_n", text.Bg);
        surface.Text(player, window, "mv_n", text.Move);
        surface.Text(player, window, "mv_def", text.Default);
        surface.Text(player, window, "mv_mid", text.Middle);
        surface.Text(player, window, "all_n", text.AllName);
        surface.Text(player, window, "he_all", text.AllButton);
        surface.Class(player, window, "he-left", left);

        int size = prefs.SizeOf(spec, selected);
        for (int i = 0; i < HudLayoutSpec.SizeLevels; i++)
        {
            surface.Text(player, window, $"zs_o{i}", text.SizeOptions[i]);
            surface.Class(player, window, $"sel-zs-{i}", i == size);
        }

        int bg = prefs.BgOf(selected);
        for (int i = 0; i < HudLayoutSpec.BgLevels; i++)
        {
            surface.Text(player, window, $"bg_o{i}", i == 0 ? text.None : "%" + BgLabels[i]);
            surface.Class(player, window, $"sel-bg-{i}", i == bg);
        }

        for (int e = 0; e < spec.Count; e++)
        {
            surface.Text(player, window, "it_" + spec.Keys[e], text.Names[e]);
            surface.Class(player, window, "vis-" + spec.Keys[e], !prefs.Hidden(spec, e));
        }

        surface.Exclusive(player, window, "es", "es-" + spec.Keys[selected]);
    }

    public static void ApplyElements(IHudSurface surface, CCSPlayerController player, string scope, HudLayoutSpec spec, HudLayoutPrefs prefs, bool editing, int selected)
    {
        surface.Class(player, scope, "ed", editing);
        if (editing && selected >= 0 && selected < spec.Count)
        {
            var cell = prefs.PosOf(selected) ?? spec.DefaultPos[selected];
            surface.Exclusive(player, GridPanel, "gc", "gc-" + Math.Clamp(cell.X / 2, 0, HudLayoutSpec.GridCols - 1));
            surface.Exclusive(player, GridPanel, "gr", "gr-" + Math.Clamp(cell.Y / 2, 0, HudLayoutSpec.GridRows - 1));
        }
        else
        {
            surface.Exclusive(player, GridPanel, "gc", "");
            surface.Exclusive(player, GridPanel, "gr", "");
        }

        for (int e = 0; e < spec.Count; e++)
        {
            string panel = ElementPrefix + spec.Keys[e];
            var pos = prefs.PosOf(e);
            var anchor = pos ?? spec.DefaultPos[e];
            int bg = prefs.BgOf(e);
            surface.Class(player, panel, "hid", prefs.Hidden(spec, e));
            surface.Class(player, panel, "sel", editing && selected == e);
            surface.Exclusive(player, panel, "z", "z-" + prefs.SizeOf(spec, e));
            surface.Exclusive(player, panel, "b", bg > 0 ? "b-" + bg : "");
            surface.Exclusive(player, panel, "x", pos is { } px ? "x-" + px.X : "");
            surface.Exclusive(player, panel, "y", pos is { } py ? "y-" + py.Y : "");
            surface.Exclusive(player, panel, "a", "a-" + HudLayoutSpec.Zone(anchor));
        }
    }
}
