// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using Reika.Config;
using Tomlyn.Model;

namespace Reika.Shell.Settings;

/// <summary>A panel's edge.</summary>
public enum PanelEdge
{
    /// <summary>The bottom.</summary>
    Bottom,
    /// <summary>The top.</summary>
    Top,
    /// <summary>The left side.</summary>
    Left,
    /// <summary>The right side.</summary>
    Right,
}

/// <summary>What the screens other than the primary one get.</summary>
public enum OtherScreens
{
    /// <summary>No panel.</summary>
    None,
    /// <summary>A slim panel: that screen's windows and a clock.</summary>
    Tasks,
    /// <summary>A full copy of the panel.</summary>
    Full,
}

/// <summary>Which windows the primary panel lists.</summary>
public enum PrimaryTasks
{
    /// <summary>Every screen's.</summary>
    All,
    /// <summary>The primary screen's.</summary>
    Screen,
}

/// <summary>When a program's windows share one button.</summary>
public enum Grouping
{
    /// <summary>Always.</summary>
    Always,
    /// <summary>When the buttons no longer fit.</summary>
    WhenFull,
    /// <summary>Never.</summary>
    Never,
}

/// <summary>How the window switcher shows windows.</summary>
public enum SwitcherLayout
{
    /// <summary>Live pictures in a grid.</summary>
    Thumbnails,
    /// <summary>The programs' icons in a row.</summary>
    Icons,
    /// <summary>Rows with titles.</summary>
    List,
}

/// <summary>What the power key does.</summary>
public enum PowerKey
{
    /// <summary>Opens the power prompt.</summary>
    Prompt,
    /// <summary>Sleeps.</summary>
    Sleep,
    /// <summary>Logs out, then shuts down.</summary>
    Shutdown,
    /// <summary>Nothing.</summary>
    Nothing,
}

/// <summary>A tray item's place.</summary>
public enum TrayVisibility
{
    /// <summary>In the panel while active or asking for attention, otherwise in the overflow popup.</summary>
    Auto,
    /// <summary>Always in the panel.</summary>
    Shown,
    /// <summary>In the overflow popup, unless it asks for attention.</summary>
    Hidden,
    /// <summary>Not shown at all.</summary>
    Disabled,
}

/// <summary>The shell's settings (<c>shell.toml</c>), as read.</summary>
public sealed record ShellSettings
{
    /// <summary>The panel's edge.</summary>
    public PanelEdge Edge { get; init; } = PanelEdge.Bottom;

    /// <summary>The panel's thickness, 32 to 64.</summary>
    public int Thickness { get; init; } = 44;

    /// <summary>The other screens' panels.</summary>
    public OtherScreens OtherScreens { get; init; } = OtherScreens.Tasks;

    /// <summary>The primary panel's tasks.</summary>
    public PrimaryTasks PrimaryTasks { get; init; } = PrimaryTasks.All;

    /// <summary>Grouping.</summary>
    public Grouping Grouping { get; init; } = Grouping.WhenFull;

    /// <summary>Titles beside icons on horizontal panels.</summary>
    public bool Labels { get; init; } = true;

    /// <summary>Auto-hide.</summary>
    public bool AutoHide { get; init; }

    /// <summary>The window switcher's layout.</summary>
    public SwitcherLayout Switcher { get; init; } = SwitcherLayout.Thumbnails;

    /// <summary>24-hour time.</summary>
    public bool Clock24 { get; init; } = true;

    /// <summary>The calendar's extra time zones.</summary>
    public IReadOnlyList<string> WorldClocks { get; init; } = [];

    /// <summary>The calendar's first day of the week; null for the language's.</summary>
    public DayOfWeek? FirstDay { get; init; }

    /// <summary>The first day of the week in <paramref name="culture"/>'s calendar.</summary>
    public DayOfWeek FirstDayIn(System.Globalization.CultureInfo culture) => FirstDay ?? culture.DateTimeFormat.FirstDayOfWeek;

    /// <summary>The Favorites category, as desktop entry IDs.</summary>
    public IReadOnlyList<string> Favorites { get; init; } = ["Alacritty.desktop", "firefox.desktop", "org.kde.dolphin.desktop"];

    /// <summary>Whether what is copied is kept, for Meta+V.</summary>
    public bool ClipboardHistory { get; init; } = true;

    /// <summary>The wallpaper's path; empty for Reika's own.</summary>
    public string Wallpaper { get; init; } = "";

    /// <summary>Icons on the primary screen's desktop.</summary>
    public bool DesktopIcons { get; init; } = true;

    /// <summary>The icon theme.</summary>
    public string IconTheme { get; init; } = "breeze";

    /// <summary>
    /// The title bar buttons of programs that draw their own, in order:
    /// some of <c>minimize</c>, <c>maximize</c>, and <c>close</c>, with commas.
    /// </summary>
    public string TitleButtons { get; init; } = DefaultTitleButtons;

    /// <summary>Reika's own title bars' buttons.</summary>
    public const string DefaultTitleButtons = "minimize,maximize,close";

    /// <summary>What the power key does.</summary>
    public PowerKey PowerKey { get; init; } = PowerKey.Prompt;

    /// <summary>Tray items' places by ID; missing ones are <see cref="TrayVisibility.Auto"/>.</summary>
    public IReadOnlyDictionary<string, TrayVisibility> TrayVisibility { get; init; } = new Dictionary<string, TrayVisibility>();

    /// <summary>Whether the panel is on the left or right.</summary>
    public bool Vertical => Edge is PanelEdge.Left or PanelEdge.Right;

    /// <summary>An item's place.</summary>
    public TrayVisibility TrayVisibilityOf(string id)
        => TrayVisibility.TryGetValue(id, out var v) ? v : Settings.TrayVisibility.Auto;

    /// <summary>What this program understands.</summary>
    public static ConfigSchema Schema { get; } = new(Defaults(), 1, ["tray.visibility"]);

    /// <summary>The built-in settings file.</summary>
    public static string Defaults()
    {
        using var stream = typeof(ShellSettings).Assembly.GetManifestResourceStream("shell.toml")
            ?? throw new InvalidOperationException("The built-in shell.toml is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>The files: <c>/usr/share/reika/shell/shell.toml</c>, then the user's.</summary>
    public static ConfigLayers Layers => ConfigLayers.Standard("shell", "shell.toml");

    /// <summary>
    /// Reads the settings. Values out of range are reported and replaced by
    /// the default.
    /// </summary>
    /// <exception cref="ConfigException">A file cannot be used.</exception>
    public static ShellSettings Load(ConfigLayers layers, Action<string>? problem = null)
    {
        var s = ConfigLoader.Load(Schema, layers);
        foreach (var w in s.Warnings)
            problem?.Invoke(w.ToString());
        T Choice<T>(string key, T fallback, params (string Name, T Value)[] names)
        {
            var text = s.Get<string>(key);
            foreach (var (name, value) in names)
            {
                if (name == text)
                    return value;
            }
            problem?.Invoke($"{key}: \"{text}\" is not one of {string.Join(", ", names.Select(n => $"\"{n.Name}\""))}");
            return fallback;
        }
        var thickness = s.Get<long>("panel.thickness");
        if (thickness is < 32 or > 64)
        {
            problem?.Invoke($"panel.thickness: {thickness} is not from 32 to 64");
            thickness = 44;
        }
        var buttons = s.Get<string>("titlebar.buttons");
        if (!ValidTitleButtons(buttons))
        {
            problem?.Invoke($"titlebar.buttons: \"{buttons}\" is not minimize, maximize, and close, each at most once, with commas");
            buttons = DefaultTitleButtons;
        }
        var visibility = new Dictionary<string, TrayVisibility>(StringComparer.Ordinal);
        if (s.TryGet<TomlTable>("tray.visibility", out var table))
        {
            foreach (var (id, value) in table)
            {
                TrayVisibility? v = value switch
                {
                    "auto" => Settings.TrayVisibility.Auto,
                    "shown" => Settings.TrayVisibility.Shown,
                    "hidden" => Settings.TrayVisibility.Hidden,
                    "disabled" => Settings.TrayVisibility.Disabled,
                    _ => null,
                };
                if (v is { } ok)
                    visibility[id] = ok;
                else
                    problem?.Invoke($"tray.visibility.{id}: \"{value}\" is not \"auto\", \"shown\", \"hidden\", or \"disabled\"");
            }
        }
        return new ShellSettings
        {
            Edge = Choice("panel.edge", PanelEdge.Bottom, ("bottom", PanelEdge.Bottom), ("top", PanelEdge.Top), ("left", PanelEdge.Left), ("right", PanelEdge.Right)),
            Thickness = (int)thickness,
            OtherScreens = Choice("panel.other-screens", OtherScreens.Tasks, ("none", OtherScreens.None), ("tasks", OtherScreens.Tasks), ("full", OtherScreens.Full)),
            PrimaryTasks = Choice("panel.primary-tasks", PrimaryTasks.All, ("all", PrimaryTasks.All), ("screen", PrimaryTasks.Screen)),
            Grouping = Choice("panel.grouping", Grouping.WhenFull, ("always", Grouping.Always), ("when-full", Grouping.WhenFull), ("never", Grouping.Never)),
            Labels = s.Get<bool>("panel.labels"),
            AutoHide = s.Get<bool>("panel.auto-hide"),
            Switcher = Choice("switcher.layout", SwitcherLayout.Thumbnails, ("thumbnails", SwitcherLayout.Thumbnails), ("icons", SwitcherLayout.Icons), ("list", SwitcherLayout.List)),
            Clock24 = s.Get<bool>("clock.24-hour"),
            WorldClocks = s.Get<TomlArray>("clock.world-clocks").OfType<string>().ToList(),
            FirstDay = Choice<DayOfWeek?>("clock.first-day", null, ("auto", null), ("monday", DayOfWeek.Monday), ("sunday", DayOfWeek.Sunday), ("saturday", DayOfWeek.Saturday)),
            Favorites = s.Get<TomlArray>("launcher.favorites").OfType<string>().ToList(),
            ClipboardHistory = s.Get<bool>("clipboard.history"),
            Wallpaper = s.Get<string>("desktop.wallpaper"),
            DesktopIcons = s.Get<bool>("desktop.icons"),
            IconTheme = s.Get<string>("icons.theme"),
            TitleButtons = buttons,
            PowerKey = Choice("power.key", PowerKey.Prompt, ("prompt", PowerKey.Prompt), ("sleep", PowerKey.Sleep), ("shutdown", PowerKey.Shutdown), ("nothing", PowerKey.Nothing)),
            TrayVisibility = visibility,
        };
    }

    /// <summary>Whether title buttons are some of minimize, maximize, and close, each at most once, with commas.</summary>
    public static bool ValidTitleButtons(string buttons)
    {
        var names = buttons.Split(',');
        return names.All(n => n is "minimize" or "maximize" or "close") && names.Distinct().Count() == names.Length;
    }

    /// <inheritdoc />
    public bool Equals(ShellSettings? other)
        => other is not null && Edge == other.Edge && Thickness == other.Thickness && OtherScreens == other.OtherScreens
            && PrimaryTasks == other.PrimaryTasks && Grouping == other.Grouping && Labels == other.Labels
            && AutoHide == other.AutoHide && Switcher == other.Switcher && Clock24 == other.Clock24 && WorldClocks.SequenceEqual(other.WorldClocks) && FirstDay == other.FirstDay
            && Favorites.SequenceEqual(other.Favorites) && ClipboardHistory == other.ClipboardHistory && Wallpaper == other.Wallpaper && DesktopIcons == other.DesktopIcons
            && IconTheme == other.IconTheme && TitleButtons == other.TitleButtons && PowerKey == other.PowerKey && TrayVisibility.Count == other.TrayVisibility.Count
            && TrayVisibility.All(p => other.TrayVisibility.TryGetValue(p.Key, out var v) && v == p.Value);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Edge, Thickness, OtherScreens, Grouping, AutoHide);
}
